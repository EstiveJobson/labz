using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Labz.Assistant;
using Labz.Assistant.Tests;
using Labz.Core.Logging;
using Labz.Core.Modules;
using Labz.Core.Project;
using static Labz.Bridge.Tests.EditorBridgeTests;
using static Labz.Bridge.Tests.ProjectFilesTests;
using static Labz.Bridge.Tests.SimulationBridgeTests;

namespace Labz.Bridge.Tests;

/// <summary>
/// The Grok assistant through the dispatcher (R6). xAI is a fake handler: CI never calls the live API.
/// The key is a fake built at run time, so no key-like literal is in the repo (AI-1).
/// </summary>
public sealed partial class AssistantBridgeTests : IDisposable
{
    internal static readonly string FakeKey = string.Concat("xai", "-", new string('k', 24), new string('Q', 24));

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("labz-assistant-");
    private readonly FakeXai _xai = new();
    private readonly Events _events = new();
    private readonly List<string> _outbound = [];

    public void Dispose()
    {
        _xai.Dispose();
        _folder.Delete(recursive: true);
    }

    // AI-1 and BRG-6: the key is typed once, used only in the Authorization header, stored only as protected
    // bytes, and never appears in a log, the project file, an autosave snapshot, settings.json, a request body
    // or any message to the web.
    [Fact]
    public async Task The_key_never_reaches_logs_files_requests_or_the_web()
    {
        var logs = Path.Combine(_folder.FullName, "logs");
        var dialogs = new FakeDialogs();
        var autosave = new AutosaveService(_folder.FullName, new StepClock());
        var dispatcher = Dispatcher(ref1: true, log: new FileLog(logs), dialogs: dialogs, autosave: autosave);
        _xai.Reply(ChangeFixture("r1-to-180.json"));

        var status = Payload(Send(dispatcher, "setAssistantSettings", $$"""{ "key": " {{FakeKey}} ", "model": "grok-4.7" }"""), MessageTypes.AssistantStatus);
        Assert.True(status["available"]!.GetValue<bool>());
        Assert.Equal("stored", status["keySource"]!.GetValue<string>());
        Assert.Equal("grok-4.7", status["model"]!.GetValue<string>());
        Payload(Send(dispatcher, "requestAssistantStatus", "{}"), MessageTypes.AssistantStatus);
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Por que o resistor esquenta?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        Send(dispatcher, "setAutosaveInterval", """{ "text": "5" }""");
        var proposalId = ProposalId();
        Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{proposalId}}, "decision": "accept" }""");
        var projectPath = Path.Combine(_folder.FullName, "projeto.labz.json");
        dialogs.SavePaths.Enqueue(projectPath);
        Send(dispatcher, "saveProject", "{}");
        Send(dispatcher, "setParam", """{ "componentId": "R2", "name": "resistance", "text": "160 Ω" }""");
        Assert.NotNull(dispatcher.AutosaveNow());

        var call = Assert.Single(_xai.Requests);
        Assert.Equal("Bearer " + FakeKey, call.Authorization);
        Assert.DoesNotContain(FakeKey, call.Body, StringComparison.Ordinal);
        Assert.Contains("\"model\": \"grok-4.7\"", call.Body, StringComparison.Ordinal);

        Assert.NotEmpty(_outbound);
        Assert.All(_outbound.Concat(_events.All.Select(message => message.ToJsonString())), message =>
            Assert.DoesNotContain(FakeKey[4..], message, StringComparison.Ordinal));

        var logText = string.Join("\n", Directory.GetFiles(logs, "*.log").Select(File.ReadAllText));
        Assert.Contains("assistant.credential.saved", logText, StringComparison.Ordinal);
        Assert.Empty(LogScanner.Scan(logText));

        var files = Directory.GetFiles(_folder.FullName, "*", SearchOption.AllDirectories);
        Assert.Contains(files, file => file.EndsWith(".labz.json", StringComparison.Ordinal) && file.Contains("history", StringComparison.Ordinal));
        Assert.All(files, file => Assert.DoesNotContain(FakeKey[4..], ReadAnyText(file), StringComparison.Ordinal));
        var credential = File.ReadAllBytes(Path.Combine(_folder.FullName, CredentialStore.FileName));
        Assert.NotEmpty(credential);

        var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(_folder.FullName, "settings.json")))!;
        Assert.Equal(5, settings["autosaveMinutes"]!.GetValue<int>());
        Assert.Equal("grok-4.7", settings["assistantModel"]!.GetValue<string>());
        Assert.Equal(2, settings.AsObject().Count);
    }

    // PR17-P3-6: a server that echoes the key in its reply (in the explanation, a change reason and a refused
    // idea) never gets it to the web, a file or a log: the key is shown as "••••".
    [Fact]
    public async Task A_reply_that_echoes_the_key_never_shows_it()
    {
        var logs = Path.Combine(_folder.FullName, "logs");
        var dialogs = new FakeDialogs();
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, log: new FileLog(logs), dialogs: dialogs);
        static string Echoed(HttpRequestMessage request) => request.Headers.Authorization!.Parameter!;
        _xai
            .ReplyFrom(request => new JsonObject
            {
                ["explanation"] = "Sua chave é " + Echoed(request) + " e cada ramo leva 19,87 mA [R1.I].",
                ["changes"] = new JsonArray
                {
                    new JsonObject { ["target"] = "R1.resistance", ["from"] = "150 Ω", ["to"] = "180 Ω", ["reason"] = "Chave " + Echoed(request) },
                },
            }.ToJsonString())
            .ReplyFrom(request => "Não é JSON: " + Echoed(request))
            .ReplyFrom(request => "Ainda não é JSON: " + Echoed(request));

        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Explique." }""");
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""");
        dialogs.SavePaths.Enqueue(Path.Combine(_folder.FullName, "projeto.labz.json"));
        Send(dispatcher, "saveProject", "{}");
        Send(dispatcher, "askAssistant", """{ "mode": "idea", "text": "Um carregador." }""");
        var refused = await _events.WaitFor(MessageTypes.AssistantReply, payload => payload["rejection"] is not null);

        Assert.Equal(3, _xai.Requests.Count);
        Assert.Contains("Sua chave é ••••", string.Concat(reply["segments"]!.AsArray().Select(segment => segment!["text"]!.GetValue<string>())), StringComparison.Ordinal);
        Assert.Equal("Chave ••••", reply["proposal"]!["items"]![0]!["detail"]!.GetValue<string>());
        Assert.NotNull(refused["rejection"]);
        Assert.All(_outbound.Concat(_events.All.Select(message => message.ToJsonString())), message =>
            Assert.DoesNotContain(FakeKey[4..], message, StringComparison.Ordinal));
        var files = Directory.GetFiles(_folder.FullName, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file) != CredentialStore.FileName)
            .ToList();
        Assert.Contains(files, file => file.EndsWith(".log", StringComparison.Ordinal));
        Assert.Contains(files, file => file.EndsWith("projeto.labz.json", StringComparison.Ordinal));
        Assert.All(files, file => Assert.DoesNotContain(FakeKey[4..], ReadAnyText(file), StringComparison.Ordinal));
    }

    // AI-1: nothing tracked in the repository looks like an xAI key or sets XAI_API_KEY to a value.
    [Fact]
    public void The_repository_holds_no_key()
    {
        var skipped = new[] { ".git", "bin", "obj", "node_modules", "dist", ".vs" };
        var findings = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.Root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoPaths.Root, file);
            var parts = relative.Split(Path.DirectorySeparatorChar);
            if (parts.Any(part => skipped.Contains(part, StringComparer.OrdinalIgnoreCase)) || new FileInfo(file).Length > 4_000_000)
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (KeyLike().IsMatch(text) || KeyAssignment().IsMatch(text))
            {
                findings.Add(relative);
            }
        }

        Assert.Empty(findings);
    }

    // The settings file is merged: saving the model keeps the autosave interval, and the other way round.
    [Fact]
    public void Settings_are_merged_and_an_unknown_model_changes_nothing()
    {
        var autosave = new AutosaveService(_folder.FullName);
        var dispatcher = Dispatcher(autosave: autosave);
        Send(dispatcher, "setAutosaveInterval", """{ "text": "7" }""");
        Payload(Send(dispatcher, "setAssistantSettings", """{ "model": "grok-4.7" }"""), MessageTypes.AssistantStatus);

        var refused = Payload(Send(dispatcher, "setAssistantSettings", """{ "model": "grok-9" }"""), MessageTypes.Error);
        Assert.Equal("Modelo desconhecido: grok-9.", refused["message"]!.GetValue<string>());

        Assert.Equal(7, autosave.LoadMinutes());
        var settings = JsonNode.Parse(File.ReadAllText(autosave.SettingsPath))!;
        Assert.Equal("grok-4.7", settings["assistantModel"]!.GetValue<string>());

        var again = Dispatcher(autosave: autosave);
        Assert.Equal("grok-4.7", Payload(Send(again, "requestAssistantStatus", "{}"), MessageTypes.AssistantStatus)["model"]!.GetValue<string>());
        Assert.Equal(7, again.Session.AutosaveMinutes);
    }

    // The stored key wins over XAI_API_KEY; clearing it falls back to the variable; the web learns only the source.
    [Fact]
    public void The_key_source_is_stored_then_environment_then_none()
    {
        string? variable = FakeKey + "env";
        var dispatcher = Dispatcher(readEnvironment: name => name == "XAI_API_KEY" ? variable : null);
        Assert.Equal("environment", Status(dispatcher)["keySource"]!.GetValue<string>());

        Send(dispatcher, "setAssistantSettings", $$"""{ "key": "{{FakeKey}}" }""");
        Assert.Equal("stored", Status(dispatcher)["keySource"]!.GetValue<string>());

        var cleared = Payload(Send(dispatcher, "setAssistantSettings", """{ "clearKey": true }"""), MessageTypes.AssistantStatus);
        Assert.Equal("environment", cleared["keySource"]!.GetValue<string>());
        Assert.False(File.Exists(Path.Combine(_folder.FullName, CredentialStore.FileName)));

        variable = null;
        var none = Status(dispatcher);
        Assert.False(none["available"]!.GetValue<bool>());
        Assert.Equal("none", none["keySource"]!.GetValue<string>());
        Assert.Contains("Configurações", none["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // PR17-P3-2: a key with a line break, a space or an accented letter is refused in pt-BR and nothing is written.
    [Theory]
    [InlineData("line break")]
    [InlineData("accent")]
    [InlineData("space")]
    [InlineData("tab")]
    public void A_key_with_invalid_characters_is_refused_and_nothing_is_saved(string flaw)
    {
        var half = FakeKey.Length / 2;
        var key = flaw switch
        {
            "line break" => FakeKey[..half] + "\n" + FakeKey[half..],
            "accent" => FakeKey[..half] + "é" + FakeKey[half..],
            "space" => FakeKey[..half] + " " + FakeKey[half..],
            _ => FakeKey[..half] + "\t" + FakeKey[half..],
        };
        var dispatcher = Dispatcher();
        var payload = new JsonObject { ["key"] = key }.ToJsonString();

        var refused = Payload(Send(dispatcher, "setAssistantSettings", payload), MessageTypes.Error);

        Assert.Equal("A chave tem caracteres inválidos. Cole só a chave da xAI.", refused["message"]!.GetValue<string>());
        Assert.False(File.Exists(Path.Combine(_folder.FullName, CredentialStore.FileName)));
        Assert.Equal("none", Status(dispatcher)["keySource"]!.GetValue<string>());
        Assert.Empty(_xai.Requests);
    }

    // PR17-P3-2: spaces or a line break around a pasted key are not part of it.
    [Fact]
    public void A_pasted_key_is_saved_without_the_spaces_around_it()
    {
        var dispatcher = Dispatcher(key: null);
        var payload = new JsonObject { ["key"] = " " + FakeKey + "\r\n" }.ToJsonString();

        Payload(Send(dispatcher, "setAssistantSettings", payload), MessageTypes.AssistantStatus);

        Assert.Equal("stored", Status(dispatcher)["keySource"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(_folder.FullName, CredentialStore.FileName)));
    }

    // AI-5: the exact body of a REF-1 question: system prompt with the never-compute rule, the project
    // without layout, the engine results with ids sorted, and the warnings. Set LABZ_UPDATE_GOLDEN=1 to rewrite it.
    [Fact]
    public void The_ref1_explain_request_matches_the_golden_file()
    {
        var (request, results) = AssistantService.QuestionRequest("grok-4.3", "Por que o resistor R1 esquenta?", BridgeDispatcher.LoadRef1());
        var body = XaiClient.Body(request).ReplaceLineEndings("\n");
        var golden = Path.Combine(RepoPaths.Root, "tests", "Labz.Bridge.Tests", "golden", "explain-ref1.json");
        if (Environment.GetEnvironmentVariable("LABZ_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(golden)!);
            File.WriteAllText(golden, body);
        }

        Assert.Equal(File.ReadAllText(golden).ReplaceLineEndings("\n"), body);
        Assert.Contains(AssistantPrompts.NeverCompute, request.Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u0022layout\\u0022", body, StringComparison.Ordinal);
        Assert.DoesNotContain("layout", request.Messages[1].Content, StringComparison.Ordinal);
        Assert.Contains(results, result => result.ResultId == "R1.I");
        Assert.Contains("\"store\": false", body, StringComparison.Ordinal);
        Assert.Contains("change-proposal.v0", body, StringComparison.Ordinal);
    }

    // AI-2 end to end: a refused idea goes back to Grok once with the pt-BR reasons; the corrected one becomes a
    // circuit proposal whose values stay "não verificado" (D5). Accepting opens it as a new project with grok history.
    [Fact]
    public async Task An_idea_is_retried_once_then_accepted_as_a_new_project()
    {
        var dispatcher = Dispatcher(key: FakeKey);
        _xai.Reply(CircuitFixture("invalid", "unknown-type.json")).Reply(CircuitFixture("valid", "rc-filter.json"));

        var scheduled = Payload(Send(dispatcher, "askAssistant", """{ "mode": "idea", "text": "um filtro RC passa-baixas de 5 V" }"""), MessageTypes.AssistantProgress);
        Assert.Equal("scheduled", scheduled["state"]!.GetValue<string>());
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        await _events.WaitFor(MessageTypes.AssistantProgress, progress => progress["state"]!.GetValue<string>() == "done");

        Assert.Equal(2, _xai.Requests.Count);
        Assert.Contains("refused your proposal", _xai.Requests[1].Body, StringComparison.Ordinal);
        Assert.Equal("um filtro RC passa-baixas de 5 V", JsonNode.Parse(_xai.Requests[0].Body)!["input"]![1]!["content"]!.GetValue<string>());
        var proposal = reply["proposal"]!;
        Assert.Equal("circuit", proposal["kind"]!.GetValue<string>());
        Assert.Equal(["V1 · Fonte de tensão CC", "R1 · Resistor", "C1 · Capacitor", "GND1 · Terra"], proposal["items"]!.AsArray().Select(item => item!["label"]!.GetValue<string>()));
        var number = reply["segments"]!.AsArray().Single(segment => segment!["verified"] is not null)!;
        Assert.Equal("5 V", number["text"]!.GetValue<string>());
        Assert.False(number["verified"]!.GetValue<bool>());

        var replies = Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{proposal["proposalId"]}}, "decision": "accept" }""");
        var state = Payload(replies[0], MessageTypes.StateChanged);
        Assert.Equal(4, state["components"]!.AsArray().Count);
        Assert.Equal("grok", state["document"]!["history"]![0]!["source"]!.GetValue<string>());
        Assert.Equal("accepted", Payload(replies[^1], MessageTypes.ProposalUpdated)["status"]!.GetValue<string>());
        Assert.Equal("um filtro RC passa-baixas de 5 V", dispatcher.Session.Project.Idea);
        Assert.DoesNotContain(new Labz.Modules.Circuits.CircuitsModule().Validate(dispatcher.Session.Project), problem => problem.Blocking);
    }

    // AI-2: two refused replies stop after the one retry; the reasons are shown and nothing changes.
    [Fact]
    public async Task Two_refused_ideas_show_the_reasons_and_change_nothing()
    {
        var dispatcher = Dispatcher(key: FakeKey);
        var before = ProjectLoader.Save(dispatcher.Session.Project);
        _xai.Reply(CircuitFixture("invalid", "no-ground.json")).Reply(CircuitFixture("invalid", "no-ground.json"));

        Send(dispatcher, "askAssistant", """{ "mode": "idea", "text": "uma lâmpada" }""");
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);

        Assert.Null(reply["proposal"]);
        Assert.Contains("terra", Assert.Single(reply["rejection"]!["reasons"]!.AsArray())!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("O Grok não chegou a uma proposta válida", reply["segments"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(2, _xai.Requests.Count);
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
    }

    // AI-6 and AI-7: an explanation marks the number that matches no engine result; rejecting a change leaves
    // the project byte for byte as it was; accepting applies it as one undo step with history source grok.
    [Fact]
    public async Task A_change_is_rejected_without_a_trace_or_accepted_as_one_undo_step()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, solveDelay: TimeSpan.Zero);
        _xai.Reply(ExplainReply).Reply(ExplainReply);

        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "O LED está seguro?" }""");
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        var numbers = reply["segments"]!.AsArray().Where(segment => segment!["verified"] is not null).ToList();
        Assert.Equal(["19,87 mA", "35 mA"], numbers.Select(segment => segment!["text"]!.GetValue<string>()));
        Assert.True(numbers[0]!["verified"]!.GetValue<bool>());
        Assert.Equal("R1.I", numbers[0]!["resultId"]!.GetValue<string>());
        Assert.False(numbers[1]!["verified"]!.GetValue<bool>());
        var item = Assert.Single(reply["proposal"]!["items"]!.AsArray())!;
        Assert.Equal("R1 · resistência", item["label"]!.GetValue<string>());
        Assert.Equal("150 Ω", item["from"]!.GetValue<string>());
        Assert.Equal("180 Ω", item["to"]!.GetValue<string>());

        var revision = dispatcher.Session.Revision;
        var before = ProjectLoader.Save(dispatcher.Session.Project);
        var rejected = Payload(Assert.Single(Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "reject" }""")), MessageTypes.ProposalUpdated);
        Assert.Equal("rejected", rejected["status"]!.GetValue<string>());
        Assert.Equal(revision, dispatcher.Session.Revision);
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
        Assert.False(dispatcher.Session.Editor.IsDirty);

        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "O LED está seguro?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, payload => payload["requestId"]!.GetValue<long>() == 2);
        var replies = Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""");
        var patch = Payload(replies[0], MessageTypes.StatePatch);
        Assert.Equal("180 Ω", patch["components"]![0]!["summary"]!.GetValue<string>());
        var history = patch["document"]!["history"]![0]!;
        Assert.Equal("grok", history["source"]!.GetValue<string>());
        Assert.Equal("R1.resistance: 150 Ω → 180 Ω", history["change"]!.GetValue<string>());
        Assert.Equal("accepted", Payload(replies[1], MessageTypes.ProposalUpdated)["status"]!.GetValue<string>());
        Assert.Equal("grok", dispatcher.Session.Project.History[^1].Source);

        // D5: the engine recalculates the accepted values; the new current is the engine's, not Grok's.
        var revision2 = patch["revision"]!.GetValue<long>();
        var solved = await _events.WaitFor(MessageTypes.SolveResult, result => result["revision"]!.GetValue<long>() == revision2);
        var r1 = solved["components"]!.AsArray().Single(row => row!["componentId"]!.GetValue<string>() == "R1")!;
        Assert.NotEqual("19,87 mA", r1["current"]!["display"]!.GetValue<string>());

        Send(dispatcher, "undo", "{}");
        Assert.Equal("150 Ω", dispatcher.Session.Project.Modules.Circuits.Components.Single(component => component.Id == "R1").Params["resistance"]);
    }

    // A change that no longer fits the project (R1 was edited after the proposal) is refused as stale; nothing changes.
    [Fact]
    public async Task A_change_on_an_edited_value_is_stale()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true);
        _xai.Reply(ChangeFixture("r1-to-180.json"));
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Posso reduzir a corrente?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        Send(dispatcher, "setParam", """{ "componentId": "R1", "name": "resistance", "text": "160 Ω" }""");
        var before = ProjectLoader.Save(dispatcher.Session.Project);

        var stale = Payload(Assert.Single(Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""")), MessageTypes.ProposalUpdated);

        Assert.Equal("stale", stale["status"]!.GetValue<string>());
        Assert.StartsWith("A proposta não vale mais", stale["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
        var unknown = Payload(Assert.Single(Send(dispatcher, "decideProposal", """{ "proposalId": 99, "decision": "accept" }""")), MessageTypes.ProposalUpdated);
        Assert.Equal("stale", unknown["status"]!.GetValue<string>());
    }

    // PR17-P2-1: a change asked about REF-1 is not applied to a project opened afterwards, even another copy of REF-1
    // with the same id and values.
    [Fact]
    public async Task A_change_after_opening_another_project_is_stale()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true);
        _xai.Reply(ChangeFixture("r1-to-180.json"));
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Posso reduzir a corrente?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        var proposalId = ProposalId();
        var ref1Id = dispatcher.Session.Project.Id;
        var fresh = Payload(Send(dispatcher, "newProject", "{}"), MessageTypes.StateChanged);
        Assert.Equal(dispatcher.Session.Project.Id, fresh["document"]!["id"]!.GetValue<string>());
        Assert.NotEqual(ref1Id, dispatcher.Session.Project.Id);
        Send(dispatcher, "openProject", """{ "example": "REF-1" }""");
        Assert.Equal(ref1Id, dispatcher.Session.Project.Id);
        var before = ProjectLoader.Save(dispatcher.Session.Project);

        var stale = Payload(Assert.Single(Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{proposalId}}, "decision": "accept" }""")), MessageTypes.ProposalUpdated);

        Assert.Equal("stale", stale["status"]!.GetValue<string>());
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
        Assert.Equal("150 Ω", R1Resistance(dispatcher));
        Assert.False(dispatcher.Session.Editor.IsDirty);
    }

    // PR17-P2-1: R1 still holds the value Grok saw, but the circuit around it changed (R3 deleted), so the change is stale.
    [Fact]
    public async Task A_change_after_a_topology_edit_is_stale()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true);
        _xai.Reply(ChangeFixture("r1-to-180.json"));
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Posso reduzir a corrente?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        Send(dispatcher, "deleteComponent", """{ "componentId": "R3" }""");
        var before = ProjectLoader.Save(dispatcher.Session.Project);

        var stale = Payload(Assert.Single(Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""")), MessageTypes.ProposalUpdated);

        Assert.Equal("stale", stale["status"]!.GetValue<string>());
        Assert.Equal(
            "A proposta não vale mais porque o projeto mudou: o circuito foi alterado ou outro projeto foi aberto depois da pergunta.",
            stale["message"]!.GetValue<string>());
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
        Assert.Equal("150 Ω", R1Resistance(dispatcher));
    }

    // PR17-P2-1: moving or rotating parts changes only the drawing, so the change can still be accepted.
    [Fact]
    public async Task A_change_after_moving_parts_is_still_accepted()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true);
        _xai.Reply(ChangeFixture("r1-to-180.json"));
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Posso reduzir a corrente?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        Send(dispatcher, "moveComponent", """{ "componentId": "R1", "x": 800, "y": 160 }""");
        Send(dispatcher, "rotateComponent", """{ "componentId": "R3" }""");

        var replies = Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""");

        Assert.Equal("accepted", Payload(replies[^1], MessageTypes.ProposalUpdated)["status"]!.GetValue<string>());
        Assert.Equal("180 Ω", R1Resistance(dispatcher));
    }

    // AI-8: every failure gives a pt-BR status, and calculation and simulation keep working afterwards.
    [Theory]
    [InlineData("offline", "sem conexão com a internet")]
    [InlineData("401", "chave xAI é inválida")]
    [InlineData("403", "chave xAI é inválida")]
    [InlineData("402", "sem créditos")]
    [InlineData("429", "excesso de pedidos")]
    [InlineData("500", "o serviço da xAI falhou")]
    [InlineData("timeout", "não respondeu a tempo")]
    [InlineData("garbage", "formato inesperado")]
    public async Task A_failure_gives_a_ptbr_status_and_the_app_keeps_working(string failure, string expected)
    {
        _ = failure switch
        {
            "offline" => _xai.Throw(new HttpRequestException("no route")),
            "timeout" => _xai.Hang(),
            "garbage" => _xai.Status(HttpStatusCode.OK, "{\"output\":[]}"),
            _ => _xai.Status((HttpStatusCode)int.Parse(failure, System.Globalization.CultureInfo.InvariantCulture)),
        };
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, timeout: TimeSpan.FromMilliseconds(200), simulate: true);

        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Explique o circuito." }""");
        var failed = await _events.WaitFor(MessageTypes.AssistantProgress, progress => progress["state"]!.GetValue<string>() == "failed");

        Assert.Contains(expected, failed["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(_xai.Requests);
        AssertTheAppStillWorks(dispatcher);
    }

    // AI-8: with no key there is no network call at all, and the status says what to do in pt-BR.
    [Fact]
    public void With_no_key_nothing_is_sent_and_the_app_keeps_working()
    {
        var dispatcher = Dispatcher(ref1: true, simulate: true);

        var progress = Payload(Send(dispatcher, "askAssistant", """{ "mode": "idea", "text": "um carregador" }"""), MessageTypes.AssistantProgress);

        Assert.Equal("unavailable", progress["state"]!.GetValue<string>());
        Assert.Contains("XAI_API_KEY", progress["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(_xai.Requests);
        AssertTheAppStillWorks(dispatcher);
    }

    // AI-8: a host that gives no assistant options still answers in pt-BR.
    [Fact]
    public void Without_assistant_options_the_assistant_is_off()
    {
        var dispatcher = new BridgeDispatcher(new BridgeOptions { Publish = _events.Add });

        var status = Payload(Assert.Single(dispatcher.Handle(Command("requestAssistantStatus", "{}"))), MessageTypes.AssistantStatus);
        var progress = Payload(Assert.Single(dispatcher.Handle(Command("askAssistant", """{ "mode": "idea", "text": "x" }"""))), MessageTypes.AssistantProgress);

        Assert.False(status["available"]!.GetValue<bool>());
        Assert.Equal("grok-4.3", status["model"]!.GetValue<string>());
        Assert.Equal("unavailable", progress["state"]!.GetValue<string>());
        Assert.Contains("Desenho, cálculo e simulação continuam funcionando", progress["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // Cancel answers at once, publishes no reply and leaves the project as it was; with nothing running it is refused.
    [Fact]
    public async Task Cancel_stops_the_request_and_changes_nothing()
    {
        // A timeout of an hour, so only the cancel can stop the call (PR17-P3-1).
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, timeout: TimeSpan.FromHours(1));
        _xai.Hang();
        var before = ProjectLoader.Save(dispatcher.Session.Project);
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Explique." }""");
        await _events.WaitFor(MessageTypes.AssistantProgress, progress => progress["state"]!.GetValue<string>() == "running");
        await WaitUntil(() => _xai.Tokens.Count == 1);

        var cancelled = Payload(Assert.Single(Send(dispatcher, "cancelAssistant", "{}")), MessageTypes.AssistantProgress);
        await dispatcher.Assistant!.Current.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("cancelled", cancelled["state"]!.GetValue<string>());
        Assert.True(Assert.Single(_xai.Tokens).IsCancellationRequested, "The HTTP call was not cancelled.");
        Assert.DoesNotContain(_events.All, message => message["type"]!.GetValue<string>() == MessageTypes.AssistantReply);
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
        var nothing = Payload(Assert.Single(Send(dispatcher, "cancelAssistant", "{}")), MessageTypes.Error);
        Assert.Equal("Não há pedido ao assistente em andamento.", nothing["message"]!.GetValue<string>());
    }

    // PR17-P3-1: a second question cancels the HTTP call of the first, and only the second is answered.
    [Fact]
    public async Task The_newest_request_wins_and_cancels_the_older_http_call()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, timeout: TimeSpan.FromHours(1));
        _xai.Hang().Reply(ExplainReply);
        var first = Payload(Assert.Single(Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "Explique." }""")), MessageTypes.AssistantProgress);
        await _events.WaitFor(MessageTypes.AssistantProgress, progress => progress["state"]!.GetValue<string>() == "running");
        await WaitUntil(() => _xai.Tokens.Count == 1);

        var second = Payload(Assert.Single(Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "O LED está seguro?" }""")), MessageTypes.AssistantProgress);
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        await dispatcher.Assistant!.Current.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(_xai.Tokens[0].IsCancellationRequested, "The first HTTP call was not cancelled.");
        Assert.False(_xai.Tokens[1].IsCancellationRequested);
        Assert.Equal(second["requestId"]!.GetValue<long>(), reply["requestId"]!.GetValue<long>());
        Assert.NotEqual(first["requestId"]!.GetValue<long>(), second["requestId"]!.GetValue<long>());
        Assert.Single(_events.All, message => message["type"]!.GetValue<string>() == MessageTypes.AssistantReply);
    }

    // PR17-P3-1: an idea of 200 parts with long roles would pass the 64 KiB cap; the reply drops the item details,
    // then items, and still fits in one message.
    [Fact]
    public async Task A_reply_of_200_parts_with_long_roles_fits_in_one_message()
    {
        var dispatcher = Dispatcher(key: FakeKey);
        _xai.Reply(LargeIdea(198));

        Send(dispatcher, "askAssistant", """{ "mode": "idea", "text": "Muitos resistores em paralelo." }""");
        var reply = await _events.WaitFor(MessageTypes.AssistantReply, _ => true);

        var items = reply["proposal"]!["items"]!.AsArray();
        Assert.InRange(items.Count, 1, 200);
        Assert.All(items, item => Assert.Null(item!["detail"]));
        Assert.Equal("BAT1 · Bateria", items[0]!["label"]!.GetValue<string>());
    }

    // PR17-P3-4: undoing an accepted change also drops its "grok" history entry, in memory and in the saved
    // file; redo brings both back.
    [Fact]
    public async Task Undo_of_an_accepted_change_removes_its_history_entry()
    {
        var savePath = Path.Combine(_folder.FullName, "ref1.labz.json");
        var dialogs = new FakeDialogs();
        dialogs.SavePaths.Enqueue(savePath);
        var dispatcher = Dispatcher(key: FakeKey, ref1: true, dialogs: dialogs);
        _xai.Reply(ExplainReply);
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "O LED está seguro?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        var historyBefore = dispatcher.Session.Project.History.Count;
        Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{ProposalId()}}, "decision": "accept" }""");
        Assert.Equal(historyBefore + 1, dispatcher.Session.Project.History.Count);
        Assert.Equal("R1.resistance: 150 Ω → 180 Ω", dispatcher.Session.Project.History[^1].Change);

        Send(dispatcher, "undo", "{}");

        Assert.Equal("150 Ω", R1Resistance(dispatcher));
        Assert.Equal(historyBefore, dispatcher.Session.Project.History.Count);
        Assert.DoesNotContain(dispatcher.Session.Project.History, entry => entry.Source == "grok" && entry.Change.Contains("180 Ω", StringComparison.Ordinal));
        Send(dispatcher, "saveProject", """{ "saveAs": true }""");
        Assert.DoesNotContain("180 Ω", File.ReadAllText(savePath), StringComparison.Ordinal);

        Send(dispatcher, "redo", "{}");
        Assert.Equal("180 Ω", R1Resistance(dispatcher));
        Assert.Equal("R1.resistance: 150 Ω → 180 Ω", dispatcher.Session.Project.History[^1].Change);
    }

    // PR17-P3-1: a rejected proposal is gone; accepting it afterwards answers stale and changes nothing.
    [Fact]
    public async Task Accepting_a_rejected_proposal_is_stale()
    {
        var dispatcher = Dispatcher(key: FakeKey, ref1: true);
        _xai.Reply(ExplainReply);
        Send(dispatcher, "askAssistant", """{ "mode": "question", "text": "O LED está seguro?" }""");
        await _events.WaitFor(MessageTypes.AssistantReply, _ => true);
        var proposalId = ProposalId();
        Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{proposalId}}, "decision": "reject" }""");
        var before = ProjectLoader.Save(dispatcher.Session.Project);

        var accepted = Payload(Assert.Single(Send(dispatcher, "decideProposal", $$"""{ "proposalId": {{proposalId}}, "decision": "accept" }""")), MessageTypes.ProposalUpdated);

        Assert.Equal("stale", accepted["status"]!.GetValue<string>());
        Assert.Equal("150 Ω", R1Resistance(dispatcher));
        Assert.Equal(before, ProjectLoader.Save(dispatcher.Session.Project));
    }

    private static string LargeIdea(int resistors)
    {
        // 100 characters of 3 bytes each: with its values, every detail is about 350 bytes, 200 of them pass 64 KiB.
        var role = new string('€', 100);
        var components = new JsonArray
        {
            new JsonObject { ["id"] = "BAT1", ["type"] = "battery", ["role"] = role, ["params"] = new JsonArray
                {
                    new JsonObject { ["name"] = "nominalVoltage", ["value"] = "12 V" },
                    new JsonObject { ["name"] = "internalResistance", ["value"] = "0,05 Ω" },
                    new JsonObject { ["name"] = "capacity", ["value"] = "40 Ah" },
                    new JsonObject { ["name"] = "usableDepthOfDischarge", ["value"] = "0,5" },
                },
            },
            new JsonObject { ["id"] = "GND1", ["type"] = "ground", ["params"] = new JsonArray() },
        };
        var top = new JsonArray { "BAT1.+" };
        var bottom = new JsonArray { "BAT1.-", "GND1.g" };
        for (var i = 1; i <= resistors; i++)
        {
            components.Add(new JsonObject
            {
                ["id"] = $"R{i}",
                ["type"] = "resistor",
                ["role"] = role,
                ["params"] = new JsonArray
                {
                    new JsonObject { ["name"] = "resistance", ["value"] = "10 kΩ" },
                    new JsonObject { ["name"] = "powerRating", ["value"] = "1 W" },
                },
            });
            top.Add($"R{i}.1");
            bottom.Add($"R{i}.2");
        }

        return new JsonObject
        {
            ["summary"] = "Muitos resistores em paralelo numa bateria.",
            ["components"] = components,
            ["connections"] = new JsonArray
            {
                new JsonObject { ["net"] = "VBAT", ["pins"] = top },
                new JsonObject { ["net"] = "0", ["pins"] = bottom },
            },
        }.ToJsonString();
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "Timed out.");
            await Task.Delay(10);
        }
    }

    // The idea prompt lists every library part, so it never drifts from what the reader accepts.
    [Fact]
    public void The_idea_prompt_lists_the_library()
    {
        var request = AssistantService.IdeaRequest("grok-4.3", " um carregador ");
        Assert.Equal("um carregador", request.Messages[1].Content);
        foreach (var type in new[] { "resistor", "led", "solar_panel", "battery", "switch", "ground" })
        {
            Assert.Contains("- " + type + ": pins", request.Messages[0].Content, StringComparison.Ordinal);
        }

        Assert.Contains("state (one of open or closed, default open)", request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("circuit-proposal.v0", request.SchemaName);
    }

    private static string ExplainReply { get; } = """
        {"explanation":"Cada ramo leva 19,87 mA [R1.I] e o LED aguenta 35 mA.","changes":[{"target":"R1.resistance","from":"150 Ω","to":"180 Ω","reason":"Reduz a corrente do ramo."}]}
        """;

    private static void AssertTheAppStillWorks(BridgeDispatcher dispatcher)
    {
        var solved = Payload(Assert.Single(dispatcher.Handle(Command("requestSolve", "{}", "web-solve"))), MessageTypes.SolveStatus);
        Assert.Equal("scheduled", solved["state"]!.GetValue<string>());
        var simulated = Payload(Assert.Single(dispatcher.Handle(Command("requestSimulation", """{ "analysis": "op", "settings": {} }""", "web-sim"))), MessageTypes.SimulationProgress);
        Assert.Equal("scheduled", simulated["state"]!.GetValue<string>());
        var moved = Payload(Assert.Single(dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }""", "web-rot"))), MessageTypes.StatePatch);
        Assert.NotNull(moved["components"]);
    }

    private static JsonNode Payload(IReadOnlyList<string> replies, string type) => Payload(replies[0], type);

    private static JsonNode Payload(string reply, string type) => BridgeAssert.Event(reply, type)["payload"]!;

    private static JsonNode Status(BridgeDispatcher dispatcher) =>
        Payload(dispatcher.Handle(Command("requestAssistantStatus", "{}")), MessageTypes.AssistantStatus);

    private static string ChangeFixture(string file) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "fixtures", "change-proposal.v0", "valid", file));

    private static string CircuitFixture(string kind, string file) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "fixtures", "circuit-proposal.v0", kind, file));

    // Logs are UTF-8; the credential file is binary, read both ways so a UTF-16 copy of the key is caught too.
    private static string ReadAnyText(string file)
    {
        var bytes = File.ReadAllBytes(file);
        return Encoding.UTF8.GetString(bytes) + Encoding.Unicode.GetString(bytes);
    }

    [GeneratedRegex(@"xai-[A-Za-z0-9]{20,}")]
    private static partial Regex KeyLike();

    [GeneratedRegex(@"XAI_API_KEY\s*=\s*[""']?[A-Za-z0-9]")]
    private static partial Regex KeyAssignment();

    private IReadOnlyList<string> Send(BridgeDispatcher dispatcher, string type, string payload)
    {
        var replies = dispatcher.Handle(Command(type, payload, "web-" + type));
        _outbound.AddRange(replies);
        foreach (var reply in replies)
        {
            Assert.True(BridgeSchema.IsValid(reply), $"Reply does not match the schema: {reply}");
        }

        return replies;
    }

    private static string R1Resistance(BridgeDispatcher dispatcher) =>
        dispatcher.Session.Project.Modules.Circuits.Components.Single(component => component.Id == "R1").Params["resistance"];

    private long ProposalId() => _events.All
        .Last(message => message["type"]!.GetValue<string>() == MessageTypes.AssistantReply)["payload"]!["proposal"]!["proposalId"]!.GetValue<long>();

    private BridgeDispatcher Dispatcher(
        string? key = null,
        bool ref1 = false,
        ILog? log = null,
        FakeDialogs? dialogs = null,
        AutosaveService? autosave = null,
        Func<string, string?>? readEnvironment = null,
        TimeSpan? timeout = null,
        bool simulate = false,
        TimeSpan? solveDelay = null)
    {
        var options = new BridgeOptions
        {
            Publish = _events.Add,
            SolveDelay = solveDelay ?? TimeSpan.FromHours(1),
            Log = log,
            Dialogs = dialogs,
            Autosave = autosave,
            Simulate = simulate ? (_, request, _, _) => SimulationOutcome.Without(SimulationStatus.Failed, request.Analysis, "falhou", [], []) : null,
            Assistant = new AssistantOptions
            {
                Handler = _xai,
                DataRoot = _folder.FullName,
                Protector = new FakeProtector(),
                ReadEnvironment = readEnvironment ?? (name => name == "XAI_API_KEY" ? key : null),
                Timeout = timeout,
                Time = new StepClock(),
            },
        };
        var dispatcher = ref1 ? OpenRef1(options) : new BridgeDispatcher(options);
        return dispatcher;
    }

    /// <summary>Stands in for DPAPI: the stored bytes are not the key's bytes, and only this protector reads them.</summary>
    private sealed class FakeProtector : ISecretProtector
    {
        private static readonly byte[] Header = "LZ1"u8.ToArray();

        public byte[] Protect(byte[] data) => [.. Header, .. data.Select(value => (byte)(value ^ 0x5A))];

        public byte[] Unprotect(byte[] data)
        {
            if (!data.AsSpan().StartsWith(Header))
            {
                throw new InvalidDataException("Not protected by this account.");
            }

            return [.. data.Skip(Header.Length).Select(value => (byte)(value ^ 0x5A))];
        }
    }
}
