using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Labz.Assistant;
using Labz.Core.Engine;
using Labz.Core.Logging;
using Labz.Core.Project;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;

namespace Labz.Bridge;

/// <summary>
/// A proposal shown to the person and not yet decided. A change keeps Grok's reply, read again on accept, and the
/// id and circuit fingerprint of the project it was asked about (PR17-P2-1).
/// </summary>
public sealed record PendingProposal(
    long ProposalId, string Idea, CircuitProposal? Circuit, string? ChangeReply, string? ProjectId = null, string? CircuitHash = null);

/// <summary>
/// Runs assistant requests in the background (R6), like <see cref="SimulationService"/>: the dispatcher replies
/// with <c>scheduled</c> at once, and the reply is published later. A newer request or <see cref="Cancel"/> stops
/// the one in flight; only the newest publishes. Design, calculation and simulation never wait for it (AI-8).
/// Grok never computes (G4): a question carries the engine's results, and every number in the answer is checked
/// against them (AI-6). The key stays in this class and the HTTP header; it is never logged or published (AI-1, BRG-6).
/// </summary>
public sealed class AssistantService : IDisposable
{
    public const string IdeaMode = "idea";
    public const string QuestionMode = "question";
    public const string ModelSetting = "assistantModel";
    public const int MaxPending = 10;

    private readonly XaiClient _client;
    private readonly CredentialStore _credentials;
    private readonly string _settingsPath;
    private readonly Action<string> _publish;
    private readonly ILog _log;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly SortedDictionary<long, PendingProposal> _pending = [];
    private Running? _current;
    private long _nextRequest;
    private long _nextProposal;
    private long _nextId;
    private string _model;

    public AssistantService(AssistantOptions options, Action<string> publish, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        _log = log ?? NullLog.Instance;
        _time = options.Time ?? TimeProvider.System;
        _client = new XaiClient(options.Handler, options.Endpoint, options.Timeout);
        _credentials = new CredentialStore(options.DataRoot, options.Protector, options.ReadEnvironment, _log);
        _settingsPath = Path.Combine(options.DataRoot, SettingsFile.FileName);
        var saved = SettingsFile.Read(_settingsPath)[ModelSetting] is JsonValue value && value.TryGetValue<string>(out var id) ? id : null;
        _model = ModelCatalog.IsKnown(saved) ? saved! : ModelCatalog.Default;
    }

    /// <summary>The task of the newest request, for tests and shutdown.</summary>
    public Task Current { get; private set; } = Task.CompletedTask;

    public string Model => _model;

    public CredentialStore Credentials => _credentials;

    public DateTimeOffset Now => _time.GetLocalNow();

    /// <summary>An xAI key is visible ASCII only (0x21 to 0x7E), with no space, line break or accented letter.</summary>
    internal static bool IsKeyText(string key) => key.Length > 0 && key.All(c => c is >= '!' and <= '~');

    /// <summary>The status when the host gave no assistant options.</summary>
    public static AssistantStatusPayload Off() => new(false, "none", ModelCatalog.Default, Models(), Strings.AssistantOff);

    /// <summary>Whether a key is set (never the key), the model and the models offered.</summary>
    public AssistantStatusPayload Status()
    {
        var (_, source) = _credentials.Resolve();
        var (name, message) = source switch
        {
            KeySource.Stored => ("stored", Strings.AssistantReadyStored),
            KeySource.Environment => ("environment", Strings.AssistantReadyEnvironment),
            _ => ("none", Strings.AssistantNoKey),
        };
        return new AssistantStatusPayload(source != KeySource.None, name, _model, Models(), message);
    }

    /// <summary>Saves or removes the key and picks the model. A refused setting changes nothing and throws.</summary>
    public AssistantStatusPayload ApplySettings(string? key, bool clearKey, string? model)
    {
        if (model is not null && !ModelCatalog.IsKnown(model))
        {
            throw new EditException(Strings.AssistantUnknownModel(model));
        }

        // A pasted line break or accented letter would be saved and then break every request (PR17-P3-2).
        if (key is not null && !IsKeyText(key.Trim()))
        {
            throw new EditException(Strings.AssistantKeyInvalid);
        }

        if (key is not null && !_credentials.Save(key.Trim()))
        {
            throw new EditException(Strings.AssistantKeyNotSaved);
        }

        if (key is null && clearKey && !_credentials.Clear())
        {
            throw new EditException(Strings.AssistantKeyNotCleared);
        }

        if (model is not null && model != _model)
        {
            if (!SettingsFile.Set(_settingsPath, ModelSetting, model))
            {
                throw new EditException(Strings.AssistantModelNotSaved);
            }

            _model = model;
            _log.Event("assistant.model.saved");
        }

        return Status();
    }

    /// <summary>
    /// Starts a request on <paramref name="snapshot"/>, which must not change afterwards, and stops the one
    /// before it. With no key it makes no call and answers <c>unavailable</c> with a pt-BR status.
    /// </summary>
    public AssistantProgressPayload Ask(string mode, string text, ProjectDocument snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var requestId = Interlocked.Increment(ref _nextRequest);
        var (key, _) = _credentials.Resolve();
        if (key is null)
        {
            _log.Event("assistant.unavailable.nokey");
            return new AssistantProgressPayload(requestId, mode, "unavailable", Strings.AssistantNoKey);
        }

        var next = new Running(requestId, mode, new CancellationTokenSource());
        lock (_gate)
        {
            _current?.Source.Cancel();
            _current = next;
        }

        _log.Event("assistant.request." + mode);
        var model = _model;
        Current = Task.Run(() => RunAsync(next, key, model, text, snapshot));
        return new AssistantProgressPayload(requestId, mode, "scheduled");
    }

    /// <summary>Stops the request in flight without publishing; returns its cancelled progress, or null when none runs.</summary>
    public AssistantProgressPayload? Cancel()
    {
        lock (_gate)
        {
            if (_current is null)
            {
                return null;
            }

            var cancelled = _current;
            cancelled.Source.Cancel();
            _current = null;
            _log.Event("assistant.cancelled");
            return new AssistantProgressPayload(cancelled.RequestId, cancelled.Mode, "cancelled", Strings.AssistantCancelled);
        }
    }

    /// <summary>The proposal with this id, if it is still waiting for a decision.</summary>
    public PendingProposal? Find(long proposalId)
    {
        lock (_gate)
        {
            return _pending.GetValueOrDefault(proposalId);
        }
    }

    /// <summary>Forgets every proposal, when another project is loaded (PR17-P2-1).</summary>
    public void ClearPending()
    {
        lock (_gate)
        {
            _pending.Clear();
        }
    }

    /// <summary>Forgets a proposal after it was decided.</summary>
    public void Remove(long proposalId)
    {
        lock (_gate)
        {
            _pending.Remove(proposalId);
        }
    }

    /// <summary>
    /// The request of a question about <paramref name="snapshot"/> and the engine results it carries: the engine
    /// calculates first, then Grok gets those results (old SPEC §7.3). AI-5 compares its body with a golden file.
    /// </summary>
    public static (AssistantRequest Request, IReadOnlyList<EngineResult> Results) QuestionRequest(
        string model, string question, ProjectDocument snapshot, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var calculation = new CircuitsModule().Calculate(snapshot, cancellation);
        IReadOnlyList<EngineResult> results = calculation.Succeeded ? calculation.Results.All : [];
        var warnings = calculation.Problems.Select(problem => problem.Message).Distinct(StringComparer.Ordinal);
        var project = JsonNode.Parse(ProjectLoader.Save(snapshot))!;
        var message = ExplainRequestBuilder.UserMessage(question, project, results, warnings);
        var request = ExplainRequestBuilder.Request(model, message, ProposalSchemas.ChangeName, ProposalSchemas.ForStructuredOutput(ProposalSchemas.ChangeText));
        return (request, results);
    }

    /// <summary>The request of an idea: the parts list, then the idea as typed.</summary>
    public static AssistantRequest IdeaRequest(string model, string idea) => new(
        model,
        [new AssistantMessage("system", AssistantPrompts.Idea(ProposalLibrary.Describe())), new AssistantMessage("user", idea.Trim())],
        ProposalSchemas.CircuitName,
        ProposalSchemas.ForStructuredOutput(ProposalSchemas.CircuitText));

    public void Dispose() => _client.Dispose();

    private static IReadOnlyList<AssistantModelView> Models() =>
    [
        new(ModelCatalog.Default, Strings.AssistantModelDefault),
        new(ModelCatalog.Complex, Strings.AssistantModelComplex),
    ];

    private async Task RunAsync(Running running, string key, string model, string text, ProjectDocument snapshot)
    {
        var token = running.Source.Token;
        try
        {
            Publish(running, () => new AssistantProgressPayload(running.RequestId, running.Mode, "running"));
            var (reply, failure, pending) = running.Mode == IdeaMode
                ? await IdeaAsync(running, key, model, text, token).ConfigureAwait(false)
                : await QuestionAsync(running, key, model, text, snapshot, token).ConfigureAwait(false);

            lock (_gate)
            {
                if (_current != running)
                {
                    return;
                }

                _current = null;
                if (failure is { } failed)
                {
                    _log.Event("assistant.failed." + failed.ToString().ToLowerInvariant());
                    _publish(Write(MessageTypes.AssistantProgress, new AssistantProgressPayload(running.RequestId, running.Mode, "failed", FailureMessage(failed))));
                    return;
                }

                if (pending is not null)
                {
                    _pending[pending.ProposalId] = pending;
                    while (_pending.Count > MaxPending)
                    {
                        _pending.Remove(_pending.Keys.First());
                    }
                }

                _log.Event(reply!.Rejection is null ? "assistant.replied" : "assistant.refused");
                _publish(Write(MessageTypes.AssistantReply, Fit(reply)));
                _publish(Write(MessageTypes.AssistantProgress, new AssistantProgressPayload(running.RequestId, running.Mode, "done")));
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer request, or cancelled; whoever cancelled has replied.
        }
        catch (Exception exception)
        {
            _log.Error("assistant.failed", exception);
            lock (_gate)
            {
                if (_current == running)
                {
                    _current = null;
                    _publish(Write(MessageTypes.AssistantProgress, new AssistantProgressPayload(running.RequestId, running.Mode, "failed", Strings.AssistantFailed)));
                }
            }
        }
    }

    private async Task<(AssistantReplyPayload? Reply, AssistantFailure? Failure, PendingProposal? Pending)> IdeaAsync(
        Running running, string key, string model, string idea, CancellationToken token)
    {
        var result = await ProposalLoop.RunAsync(_client, key, IdeaRequest(model, idea), text => ReadCircuit(Mask(text, key)), token).ConfigureAwait(false);
        if (result.Failure is { } failure)
        {
            return (null, failure, null);
        }

        if (result.Value is not { } proposal)
        {
            return (Refused(running, result.Reasons), null, null);
        }

        var proposalId = Interlocked.Increment(ref _nextProposal);
        var view = new ProposalView(
            proposalId,
            "circuit",
            StateProjector.Clip(proposal.Summary, 4000),
            Assumptions(proposal.Assumptions),
            [.. proposal.Components.Select(CircuitItem)]);

        // Values of a proposal are not verified until the engine calculates them (D5): no result matches yet.
        var reply = new AssistantReplyPayload(running.RequestId, running.Mode, Segments(proposal.Summary, []), view);
        return (reply, null, new PendingProposal(proposalId, idea.Trim(), proposal, null));
    }

    private async Task<(AssistantReplyPayload? Reply, AssistantFailure? Failure, PendingProposal? Pending)> QuestionAsync(
        Running running, string key, string model, string question, ProjectDocument snapshot, CancellationToken token)
    {
        var (request, results) = QuestionRequest(model, question, snapshot, token);
        var circuit = snapshot.Modules.Circuits;
        var result = await ProposalLoop.RunAsync(_client, key, request, text => ReadChange(Mask(text, key), circuit), token).ConfigureAwait(false);
        if (result.Failure is { } failure)
        {
            return (null, failure, null);
        }

        if (result.Value is not { } read)
        {
            return (Refused(running, result.Reasons), null, null);
        }

        var segments = Segments(read.Proposal.Explanation, [.. results]);
        if (read.Proposal.Changes.Count == 0)
        {
            return (new AssistantReplyPayload(running.RequestId, running.Mode, segments), null, null);
        }

        var proposalId = Interlocked.Increment(ref _nextProposal);
        var view = new ProposalView(proposalId, "change", string.Empty, [], [.. read.Proposal.Changes.Select(ChangeItem)]);
        var reply = new AssistantReplyPayload(running.RequestId, running.Mode, segments, view);
        return (reply, null, new PendingProposal(proposalId, string.Empty, null, read.Text, snapshot.Id, CircuitFingerprint.Of(circuit)));
    }

    /// <summary>
    /// The reply with the key in use replaced by "••••", as written and as escaped in JSON, before anything
    /// reads it: a reply that echoes the key never shows it in a segment, an item or a refusal (PR17-P3-6).
    /// </summary>
    internal static string Mask(string text, string key)
    {
        if (key.Length == 0)
        {
            return text;
        }

        var escaped = JsonSerializer.Serialize(key)[1..^1];
        return text.Replace(key, KeyMask, StringComparison.Ordinal).Replace(escaped, KeyMask, StringComparison.Ordinal);
    }

    private const string KeyMask = "••••";

    private static ReadOutcome<CircuitProposal> ReadCircuit(string text)
    {
        var result = CircuitProposalReader.Read(text);
        return new ReadOutcome<CircuitProposal>(result.Proposal, [.. result.Reasons.Select(reason => reason.Message)]);
    }

    private static ReadOutcome<ChangeRead> ReadChange(string text, CircuitDocument circuit)
    {
        var result = ChangeProposalReader.Read(text, circuit);
        return new ReadOutcome<ChangeRead>(
            result.Proposal is { } proposal ? new ChangeRead(proposal, text) : null,
            [.. result.Reasons.Select(reason => reason.Message)]);
    }

    private static AssistantReplyPayload Refused(Running running, IReadOnlyList<string> reasons) => new(
        running.RequestId,
        running.Mode,
        [new AssistantSegmentView(Strings.AssistantRefused)],
        Rejection: new RejectionView([.. reasons.Take(50).Select(reason => StateProjector.Clip(reason, 600))]));

    private static List<AssistantSegmentView> Segments(string text, IReadOnlyCollection<EngineResult> results) =>
        [.. NumberCheck.Check(text, results)
            .Where(segment => segment.Text.Length > 0)
            .Take(2000)
            .Select(segment => new AssistantSegmentView(StateProjector.Clip(segment.Text, 4000), segment.Verified, segment.ResultId))];

    private static List<string> Assumptions(IReadOnlyList<string> assumptions) =>
        [.. assumptions.Where(text => !string.IsNullOrWhiteSpace(text)).Take(10).Select(text => StateProjector.Clip(text.Trim(), 300))];

    private static ProposalItemView CircuitItem(ProposedComponent component)
    {
        var type = ComponentLibrary.TryGet(component.Type, out var definition) ? definition.DisplayName : component.Type;
        var values = string.Join("; ", component.Params.Select(param => ComponentLibrary.ParameterLabel(param.Key) + " " + param.Value.Trim()));
        var detail = string.Join(" — ", new[] { component.Role?.Trim(), values }.Where(part => !string.IsNullOrEmpty(part)));
        return new ProposalItemView(
            StateProjector.Clip(Strings.ProposalCircuitItem(component.Id, type), 200),
            detail.Length == 0 ? null : StateProjector.Clip(detail, 600));
    }

    private static ProposalItemView ChangeItem(ParamChange change) => new(
        StateProjector.Clip(Strings.ProposalChangeItem(change.ComponentId, ComponentLibrary.ParameterLabel(change.Parameter)), 200),
        string.IsNullOrWhiteSpace(change.Reason) ? null : StateProjector.Clip(change.Reason.Trim(), 600),
        StateProjector.Clip(change.From, 40),
        StateProjector.Clip(change.To.Trim(), 40));

    // A reply over the message cap first loses the item details, then items from the end.
    private AssistantReplyPayload Fit(AssistantReplyPayload reply)
    {
        if (reply.Proposal is null || Size(reply) <= BridgeContract.MaxMessageBytes)
        {
            return reply;
        }

        var proposal = reply.Proposal with { Items = [.. reply.Proposal.Items.Select(item => item with { Detail = null })] };
        while (Size(reply with { Proposal = proposal }) > BridgeContract.MaxMessageBytes && proposal.Items.Count > 1)
        {
            proposal = proposal with { Items = [.. proposal.Items.Take(proposal.Items.Count / 2)] };
        }

        return reply with { Proposal = proposal };
    }

    private int Size(AssistantReplyPayload reply) => Encoding.UTF8.GetByteCount(Write(MessageTypes.AssistantReply, reply, peek: true));

    private static string FailureMessage(AssistantFailure failure) => failure switch
    {
        AssistantFailure.NoKey => Strings.AssistantNoKey,
        AssistantFailure.Offline => Strings.AssistantOffline,
        AssistantFailure.Unauthorized => Strings.AssistantUnauthorized,
        AssistantFailure.NoCredits => Strings.AssistantNoCredits,
        AssistantFailure.RateLimited => Strings.AssistantRateLimited,
        AssistantFailure.Timeout => Strings.AssistantTimeout,
        AssistantFailure.ServiceError => Strings.AssistantServiceError,
        _ => Strings.AssistantBadResponse,
    };

    private void Publish(Running running, Func<AssistantProgressPayload> payload)
    {
        lock (_gate)
        {
            if (_current == running)
            {
                _publish(Write(MessageTypes.AssistantProgress, payload()));
            }
        }
    }

    private string Write<T>(string type, T payload, bool peek = false) =>
        BridgeJson.Write(type, peek ? "core-a0" : $"core-a{Interlocked.Increment(ref _nextId)}", null, payload);

    private sealed record Running(long RequestId, string Mode, CancellationTokenSource Source);

    private sealed record ChangeRead(ChangeProposal Proposal, string Text);
}
