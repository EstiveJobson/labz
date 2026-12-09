using System.Text;
using System.Text.Json.Nodes;
using Labz.Core.Project;

namespace Labz.Bridge.Tests;

public sealed class EditorBridgeTests
{
    [Fact]
    public void A_new_project_is_answered_with_the_whole_empty_picture()
    {
        var dispatcher = new BridgeDispatcher();

        var state = Single(dispatcher, Command("newProject", "{}"), MessageTypes.StateChanged);

        var payload = state["payload"]!;
        Assert.Equal("web-1", state["replyTo"]!.GetValue<string>());
        Assert.Equal(1, payload["revision"]!.GetValue<long>());
        Assert.Null(payload["part"]);
        Assert.Empty(payload["components"]!.AsArray());
        Assert.Equal("Projeto sem nome", payload["document"]!["name"]!.GetValue<string>());
        Assert.Equal("Ainda não salvo", payload["document"]!["status"]!.GetValue<string>());
        Assert.Equal("2 min", payload["document"]!["autosave"]!.GetValue<string>());
        Assert.False(payload["history"]!["canUndo"]!.GetValue<bool>());
        Assert.Equal("Horas de uso por dia", payload["usage"]!["load"]!["label"]!.GetValue<string>());
    }

    [Fact]
    public void Ref1_opens_with_every_component_wire_and_display_string()
    {
        var dispatcher = new BridgeDispatcher();

        var payload = Single(dispatcher, Command("openProject", """{ "example": "REF-1" }"""), MessageTypes.StateChanged)["payload"]!;

        var components = payload["components"]!.AsArray();
        Assert.Equal(45, components.Count);
        var r1 = components.Single(component => component!["id"]!.GetValue<string>() == "R1")!;
        Assert.Equal("150 Ω", r1["summary"]!.GetValue<string>());
        Assert.Equal(90, r1["rotation"]!.GetValue<int>());
        Assert.Equal("Resistência", r1["params"]![0]!["label"]!.GetValue<string>());
        Assert.Equal("250 mW", r1["params"]![1]!["display"]!.GetValue<string>());
        Assert.Equal(240, r1["pins"]![1]!["y"]!.GetValue<double>());
        var s1 = components.Single(component => component!["id"]!.GetValue<string>() == "S1")!;
        Assert.Equal("aberta", s1["summary"]!.GetValue<string>());
        Assert.Equal("Fechada", s1["params"]![0]!["choices"]![1]!["label"]!.GetValue<string>());
        var ledger = Samples();
        Assert.Equal(ledger.Modules.Circuits.Nets.Sum(net => net.Connections.Count - 1), payload["wires"]!.AsArray().Count);
        Assert.Equal("REF-1 painel solar, bateria e LEDs", payload["document"]!["name"]!.GetValue<string>());
        Assert.Equal("6 h", payload["usage"]!["load"]!["display"]!.GetValue<string>());
        Assert.Equal("5 h", payload["usage"]!["panels"]![0]!["display"]!.GetValue<string>());
    }

    // PR15-P2-2: a dimensionless value shows as a plain number, never with an SI prefix ("500 m").
    [Fact]
    public void A_dimensionless_value_shows_as_a_plain_number_also_after_an_edit()
    {
        var dispatcher = Open();
        Assert.Equal("0,5", DepthOfDischarge(dispatcher.Session.FullState()));

        foreach (var (typed, shown) in new[] { ("0,5", "0,5"), ("0.8", "0,8"), ("1", "1"), ("0,25", "0,25") })
        {
            dispatcher.Handle(Command("setParam", $$"""{ "componentId": "BAT1", "name": "usableDepthOfDischarge", "text": "{{typed}}" }"""));
            Assert.Equal(shown, DepthOfDischarge(dispatcher.Session.FullState()));
        }

        var r1 = dispatcher.Session.FullState().Components.Single(component => component.Id == "R1");
        Assert.Equal("250 mW", r1.Params.Single(param => param.Name == "powerRating").Display);

        static string DepthOfDischarge(StateChangedPayload state) =>
            state.Components.Single(component => component.Id == "BAT1").Params.Single(param => param.Name == "usableDepthOfDischarge").Display;
    }

    [Fact]
    public void An_edit_is_answered_with_a_patch_of_what_changed()
    {
        var dispatcher = new BridgeDispatcher();

        var patch = Single(dispatcher, Command("addComponent", """{ "componentType": "resistor", "x": 101, "y": 59 }"""), MessageTypes.StatePatch)["payload"]!;

        var component = Assert.Single(patch["components"]!.AsArray())!;
        Assert.Equal("R1", component["id"]!.GetValue<string>());
        Assert.Equal(100, component["x"]!.GetValue<double>());
        Assert.Equal(60, component["y"]!.GetValue<double>());
        Assert.True(patch["history"]!["canUndo"]!.GetValue<bool>());
        Assert.Equal("Alterações não salvas", patch["document"]!["status"]!.GetValue<string>());
        Assert.Null(patch["wires"]);
        Assert.Null(patch["removedComponentIds"]);
        Assert.Equal(1, dispatcher.Session.Revision);
    }

    [Fact]
    public void A_move_on_ref1_sends_the_component_and_the_wires_of_its_nets()
    {
        var dispatcher = Open();

        var patch = Single(dispatcher, Command("moveComponent", """{ "componentId": "R1", "x": 800, "y": 160, "dragging": true }"""), MessageTypes.StatePatch)["payload"]!;

        Assert.Equal(["R1"], patch["components"]!.AsArray().Select(component => component!["id"]!.GetValue<string>()));
        var nets = patch["wires"]!.AsArray().Select(wire => wire!["netId"]!.GetValue<string>()).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["NR1", "N_LOAD"], nets);
        Assert.Null(patch["problems"]);
    }

    // BRG-3 (core part): an invalid action is refused by C#, with a pt-BR message and no state change.
    [Fact]
    public void An_invalid_edit_is_refused_in_ptbr_and_the_state_stays()
    {
        var dispatcher = Open();
        var before = ProjectJson.Serialize(dispatcher.Session.Project);
        var revision = dispatcher.Session.Revision;

        var error = Single(dispatcher, Command("setParam", """{ "componentId": "R1", "name": "resistance", "text": "150 V" }"""), MessageTypes.Error);

        Assert.Equal(ErrorCodes.InvalidAction, error["payload"]!["code"]!.GetValue<string>());
        Assert.Equal("web-1", error["replyTo"]!.GetValue<string>());
        Assert.StartsWith("Valor inválido na resistência de R1: ", error["payload"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(revision, dispatcher.Session.Revision);
        Assert.Equal(before, ProjectJson.Serialize(dispatcher.Session.Project));
    }

    [Theory]
    [InlineData("moveComponent", """{ "componentId": "R99", "x": 0, "y": 0 }""", "O componente R99 não existe mais.")]
    [InlineData("deleteWire", """{ "wireId": "NR1:R1.2" }""", "Esse fio não existe mais.")]
    [InlineData("connectPins", """{ "from": { "componentId": "R1", "pin": "2" }, "to": { "componentId": "L1A", "pin": "A" } }""", "Esses pinos já estão ligados.")]
    [InlineData("redo", "{}", "Não há nada para refazer.")]
    public void Other_refused_edits_keep_the_state(string type, string payload, string message)
    {
        var dispatcher = Open();
        var before = ProjectJson.Serialize(dispatcher.Session.Project);

        var error = Single(dispatcher, Command(type, payload), MessageTypes.Error);

        Assert.Equal(message, error["payload"]!["message"]!.GetValue<string>());
        Assert.Equal(before, ProjectJson.Serialize(dispatcher.Session.Project));
    }

    [Fact]
    public void Deleting_a_component_lists_it_and_its_wires_as_removed()
    {
        var dispatcher = Open();

        var patch = Single(dispatcher, Command("deleteComponent", """{ "componentId": "L1A" }"""), MessageTypes.StatePatch)["payload"]!;

        Assert.Equal(["L1A"], patch["removedComponentIds"]!.AsArray().Select(id => id!.GetValue<string>()));
        Assert.Equal(["N1AB:L1B.A", "NR1:L1A.A"], patch["removedWireIds"]!.AsArray().Select(id => id!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.NotNull(patch["problems"]);
    }

    [Fact]
    public void Connecting_and_deleting_a_wire_patch_the_wires()
    {
        var dispatcher = new BridgeDispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 200, "y": 0 }"""));

        var connected = Single(dispatcher, Command("connectPins", """{ "from": { "componentId": "R1", "pin": "2" }, "to": { "componentId": "R2", "pin": "1" } }"""), MessageTypes.StatePatch)["payload"]!;
        var wire = Assert.Single(connected["wires"]!.AsArray())!;
        Assert.Equal("N1:R2.1", wire["id"]!.GetValue<string>());
        Assert.Equal(2, wire["points"]!.AsArray().Count);

        var deleted = Single(dispatcher, Command("deleteWire", """{ "wireId": "N1:R2.1" }"""), MessageTypes.StatePatch)["payload"]!;
        Assert.Equal(["N1:R2.1"], deleted["removedWireIds"]!.AsArray().Select(id => id!.GetValue<string>()));
    }

    [Fact]
    public void Undo_and_redo_answer_with_the_whole_picture()
    {
        var dispatcher = new BridgeDispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "led", "x": 0, "y": 0 }"""));

        var undone = Single(dispatcher, Command("undo", "{}"), MessageTypes.StateChanged)["payload"]!;
        Assert.Empty(undone["components"]!.AsArray());
        Assert.True(undone["history"]!["canRedo"]!.GetValue<bool>());

        var redone = Single(dispatcher, Command("redo", "{}"), MessageTypes.StateChanged)["payload"]!;
        Assert.Equal("L1", Assert.Single(redone["components"]!.AsArray())!["id"]!.GetValue<string>());
    }

    [Fact]
    public void Request_state_resends_the_picture_without_changing_it()
    {
        var dispatcher = Open();
        dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }"""));
        var before = ProjectJson.Serialize(dispatcher.Session.Project);

        var state = Single(dispatcher, Command("requestState", "{}"), MessageTypes.StateChanged)["payload"]!;

        Assert.Equal(45, state["components"]!.AsArray().Count);
        Assert.True(state["history"]!["canUndo"]!.GetValue<bool>());
        Assert.Equal(before, ProjectJson.Serialize(dispatcher.Session.Project));
    }

    [Fact]
    public void Usage_edits_patch_the_usage_view()
    {
        var dispatcher = Open();

        var patch = Single(dispatcher, Command("setUsage", """{ "target": "LOAD", "text": "4,5" }"""), MessageTypes.StatePatch)["payload"]!;

        Assert.Equal("4,5 h", patch["usage"]!["load"]!["display"]!.GetValue<string>());
    }

    // BRG-4: a move on a 500-component circuit is answered with a statePatch holding only the moved
    // component and its wires, never the full state.
    [Fact]
    public void A_move_on_500_components_is_a_small_patch_never_the_full_state()
    {
        var dispatcher = new BridgeDispatcher();
        var parts = Valid(dispatcher.Handle(Command("generateTestSchematic", """{ "count": 500 }""")));
        Assert.All(parts, part => Assert.Equal(MessageTypes.StateChanged, part["type"]!.GetValue<string>()));
        Assert.Equal(500, parts.Sum(part => part["payload"]!["components"]!.AsArray().Count));
        Assert.Empty(parts.SelectMany(part => part["payload"]!["problems"]!.AsArray()));

        var replies = dispatcher.Handle(Command("moveComponent", """{ "componentId": "R250", "x": 1320, "y": 1000 }"""));

        var reply = Assert.Single(replies);
        var patch = BridgeAssert.Event(reply, MessageTypes.StatePatch)["payload"]!;
        Assert.Equal(["R250"], patch["components"]!.AsArray().Select(component => component!["id"]!.GetValue<string>()));
        Assert.Equal(["N249", "N250"], patch["wires"]!.AsArray().Select(wire => wire!["netId"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.Null(patch["removedComponentIds"]);
        Assert.InRange(Encoding.UTF8.GetByteCount(reply), 1, 4096);
    }

    // PR15-P3-13 (PRF-1): a smoke test, not the fps gate. The 500-component test schematic is generated,
    // a part is moved and the move is undone, each well inside a very generous time budget, so a step
    // that suddenly takes seconds is caught in CI.
    [Fact]
    public void The_500_component_schematic_is_generated_moved_and_undone_quickly()
    {
        var dispatcher = new BridgeDispatcher();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Valid(dispatcher.Handle(Command("generateTestSchematic", """{ "count": 500 }""")));
        var generated = watch.Elapsed;
        watch.Restart();
        Valid(dispatcher.Handle(Command("moveComponent", """{ "componentId": "R250", "x": 1320, "y": 1000 }""", "web-2")));
        var moved = watch.Elapsed;
        watch.Restart();
        var undone = Valid(dispatcher.Handle(Command("undo", "{}", "web-3")));
        var undoTime = watch.Elapsed;

        Assert.Equal(500, undone.Sum(part => part["payload"]!["components"]!.AsArray().Count));
        TestContext.Current.TestOutputHelper?.WriteLine($"generate {generated.TotalMilliseconds:F0} ms, move {moved.TotalMilliseconds:F0} ms, undo {undoTime.TotalMilliseconds:F0} ms");
        Assert.InRange(generated, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        Assert.InRange(moved, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        Assert.InRange(undoTime, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_state_larger_than_one_message_is_split_into_parts_under_the_cap()
    {
        var dispatcher = new BridgeDispatcher();

        var parts = Valid(dispatcher.Handle(Command("generateTestSchematic", """{ "count": 1000 }""")));

        Assert.True(parts.Count > 1);
        Assert.Equal(Enumerable.Range(0, parts.Count), parts.Select(part => part["payload"]!["part"]!["index"]!.GetValue<int>()));
        Assert.All(parts, part =>
        {
            Assert.Equal(parts.Count, part["payload"]!["part"]!["count"]!.GetValue<int>());
            Assert.Equal(1, part["payload"]!["revision"]!.GetValue<long>());
            Assert.Equal("web-1", part["replyTo"]!.GetValue<string>());
        });
        Assert.Equal(1000, parts.Sum(part => part["payload"]!["components"]!.AsArray().Count));
        Assert.Equal(1000, parts.SelectMany(part => part["payload"]!["components"]!.AsArray()).Select(component => component!["id"]!.GetValue<string>()).Distinct().Count());
        Assert.Equal(parts.Count, parts.Select(part => part["id"]!.GetValue<string>()).Distinct().Count());
    }

    // PR15-P3-5 (a): a patch has no parts, so a merge of two large nets, whose patch would pass the cap,
    // is answered with the whole picture split into parts.
    [Fact]
    public void A_merge_of_two_large_nets_is_answered_as_a_split_state()
    {
        var dispatcher = new BridgeDispatcher();
        dispatcher.Session.Load(TwoLargeNets(600), null);
        var revision = dispatcher.Session.Revision;

        var parts = Valid(dispatcher.Handle(Command("connectPins", """{ "from": { "componentId": "R1", "pin": "1" }, "to": { "componentId": "R601", "pin": "1" } }""")));

        Assert.True(parts.Count > 1, "The merge should not fit in one message.");
        Assert.All(parts, part =>
        {
            Assert.Equal(MessageTypes.StateChanged, part["type"]!.GetValue<string>());
            Assert.Equal("web-1", part["replyTo"]!.GetValue<string>());
            Assert.Equal(parts.Count, part["payload"]!["part"]!["count"]!.GetValue<int>());
        });
        var revisions = parts.Select(part => part["payload"]!["revision"]!.GetValue<long>()).Distinct().ToList();
        Assert.True(Assert.Single(revisions) > revision);
        Assert.Equal(1200, parts.Sum(part => part["payload"]!["components"]!.AsArray().Count));
        var nets = parts.SelectMany(part => part["payload"]!["wires"]!.AsArray()).Select(wire => wire!["netId"]!.GetValue<string>()).Distinct().ToList();
        Assert.Single(nets);
    }

    private static ProjectDocument TwoLargeNets(int perNet)
    {
        var project = new ProjectDocument { Id = Guid.NewGuid().ToString(), Name = "Duas redes grandes" };
        var circuit = project.Modules.Circuits;
        for (var i = 1; i <= 2 * perNet; i++)
        {
            circuit.Components.Add(new ComponentDocument
            {
                Id = $"R{i}",
                Type = "resistor",
                Params = new(StringComparer.Ordinal) { ["resistance"] = "1 kΩ" },
                Pins = ["1", "2"],
                Layout = new LayoutDocument { X = 100 * ((i - 1) % 40), Y = 120 * ((i - 1) / 40) },
            });
        }

        circuit.Nets.Add(new NetDocument { Id = "NA", Connections = [.. Enumerable.Range(1, perNet).Select(i => new PinEndpoint { ComponentId = $"R{i}", Pin = "1" })] });
        circuit.Nets.Add(new NetDocument { Id = "NB", Connections = [.. Enumerable.Range(perNet + 1, perNet).Select(i => new PinEndpoint { ComponentId = $"R{i}", Pin = "1" })] });
        return project;
    }

    private static BridgeDispatcher Open()
    {
        var dispatcher = new BridgeDispatcher();
        Single(dispatcher, Command("openProject", """{ "example": "REF-1" }""", "web-0"), MessageTypes.StateChanged);
        return dispatcher;
    }

    private static ProjectDocument Samples() => BridgeDispatcher.LoadRef1();

    private static JsonNode Single(BridgeDispatcher dispatcher, string command, string type) =>
        BridgeAssert.Event(Assert.Single(dispatcher.Handle(command)), type);

    // Every reply matches the schema and fits in one message.
    private static List<JsonNode> Valid(IReadOnlyList<string> replies)
    {
        Assert.All(replies, reply =>
        {
            Assert.True(BridgeSchema.IsValid(reply), "Reply does not match the schema.");
            Assert.InRange(Encoding.UTF8.GetByteCount(reply), 1, BridgeContract.MaxMessageBytes);
        });
        return [.. replies.Select(reply => JsonNode.Parse(reply)!)];
    }

    internal static string Command(string type, string payload, string id = "web-1") =>
        $$"""{ "v": 1, "type": "{{type}}", "id": "{{id}}", "payload": {{payload}} }""";
}
