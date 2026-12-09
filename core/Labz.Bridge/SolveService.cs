using Labz.Core.Logging;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Validation;

namespace Labz.Bridge;

/// <summary>
/// Recalculates in the background after edits (CIR-3, CORE-8). Each request waits a short debounce,
/// then solves a snapshot of the circuit on the thread pool. A newer request or <see cref="Cancel"/>
/// cancels the one in flight; only the newest request publishes. Events go out through the
/// publisher, which may be called from any thread, one message at a time.
/// </summary>
public sealed class SolveService
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(150);

    private readonly Action<string> _publish;
    private readonly Func<CircuitModel, CancellationToken, ModuleCalculation> _calculate;
    private readonly TimeSpan _delay;
    private readonly ILog _log;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _current;
    private long _currentRevision;
    private long _nextId;

    public SolveService(
        Action<string> publish,
        TimeSpan? delay = null,
        Func<CircuitModel, CancellationToken, ModuleCalculation>? calculate = null,
        ILog? log = null)
    {
        _log = log ?? NullLog.Instance;
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        _delay = delay ?? DefaultDelay;
        var module = new CircuitsModule();
        _calculate = calculate ?? ((model, token) => module.Calculate(model, token));
    }

    /// <summary>The task of the newest request, for tests and shutdown.</summary>
    public Task Current { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Runs after a solve returns and before its result is published, for tests: a newer request that
    /// arrives in that gap must still win (PR15-P3-5).
    /// </summary>
    internal Action<long>? AfterSolve { get; set; }

    /// <summary>Solves <paramref name="snapshot"/>, which must not change afterwards, for <paramref name="revision"/>.</summary>
    public void Schedule(ProjectDocument snapshot, long revision, bool immediate = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CancellationTokenSource source;
        lock (_gate)
        {
            _current?.Cancel();
            source = new CancellationTokenSource();
            _current = source;
            _currentRevision = revision;
            PublishLocked(MessageTypes.SolveStatus, new SolveStatusPayload(revision, "scheduled"));
        }

        var delay = immediate ? TimeSpan.Zero : _delay;
        Current = Task.Run(() => RunAsync(snapshot, revision, delay, source));
    }

    /// <summary>Cancels the request in flight, if any, and reports it. Returns its revision, or null.</summary>
    public long? Cancel()
    {
        lock (_gate)
        {
            if (_current is null)
            {
                return null;
            }

            _current.Cancel();
            _current = null;
            PublishLocked(MessageTypes.SolveStatus, new SolveStatusPayload(_currentRevision, "cancelled"));
            return _currentRevision;
        }
    }

    /// <summary>Solves synchronously on the calling thread, for callers with no publisher.</summary>
    public static SolveResultPayload Solve(ProjectDocument project, long revision, Func<CircuitModel, CancellationToken, ModuleCalculation> calculate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(calculate);
        var mapped = CircuitProjectMapper.Map(project);
        if (mapped.Model is null || CircuitValidator.Validate(mapped.Model).Any(problem => problem.Blocking))
        {
            return SolveProjector.Blocked(revision);
        }

        var calculation = calculate(mapped.Model, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return SolveProjector.Project(revision, mapped.Model, calculation);
    }

    private async Task RunAsync(ProjectDocument snapshot, long revision, TimeSpan delay, CancellationTokenSource source)
    {
        var token = source.Token;
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, token).ConfigureAwait(false);
            }

            Publish(source, MessageTypes.SolveStatus, new SolveStatusPayload(revision, "running"));
            var result = Solve(snapshot, revision, _calculate, token);
            AfterSolve?.Invoke(revision);
            lock (_gate)
            {
                if (_current != source)
                {
                    return;
                }

                foreach (var message in Split(result))
                {
                    _publish(message);
                }

                PublishLocked(MessageTypes.SolveStatus, new SolveStatusPayload(revision, result.Status switch
                {
                    SolveProjector.StatusOk => "done",
                    SolveProjector.StatusBlocked => "blocked",
                    _ => "failed",
                }));
                _current = null;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer request, or cancelled; whoever cancelled has reported it.
        }
        catch (Exception exception)
        {
            _log.Error("solve.failed", exception);
            Publish(source, MessageTypes.SolveStatus, new SolveStatusPayload(revision, "failed"));
        }
    }

    private IReadOnlyList<string> Split(SolveResultPayload result) => MessageSplitter.Write(
        MessageTypes.SolveResult,
        NextId,
        null,
        [result.Components, result.Nodes, result.Cards, result.Notes, result.LedsOff],
        (part, arrays) => part is null ? result : result with
        {
            Part = part,
            Components = [.. arrays[0].Cast<ResultRowView>()],
            Nodes = [.. arrays[1].Cast<NodeResultView>()],
            Cards = [.. arrays[2].Cast<EnergyCardView>()],
            Notes = [.. arrays[3].Cast<NoteView>()],
            LedsOff = [.. arrays[4].Cast<string>()],
        });

    private void Publish<T>(CancellationTokenSource source, string type, T payload)
    {
        lock (_gate)
        {
            if (_current == source)
            {
                PublishLocked(type, payload);
            }
        }
    }

    private void PublishLocked<T>(string type, T payload) => _publish(BridgeJson.Write(type, NextId(), null, payload));

    private string NextId() => $"core-s{Interlocked.Increment(ref _nextId)}";
}
