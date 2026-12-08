using System.Diagnostics;
using Labz.Core.Engine;
using Labz.Core.Logging;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Model;

namespace Labz.Bridge;

/// <summary>
/// Runs ngspice analyses in the background (R5). Each request simulates a snapshot of the circuit on
/// the thread pool, so the project and the editor never wait for it and never change (SIM-7). A newer
/// request or <see cref="Cancel"/> stops the one in flight; only the newest request publishes.
/// Progress goes out at most every <see cref="ProgressInterval"/> and only when the whole percentage
/// changes, so a long transient does not flood the web.
/// </summary>
public sealed class SimulationService
{
    public static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    private readonly Action<string> _publish;
    private readonly Simulate _simulate;
    private readonly Func<CircuitModel, CancellationToken, ModuleCalculation> _calculate;
    private readonly ILog _log;
    private readonly Lock _gate = new();
    private Request? _current;
    private long _nextId;

    /// <summary>One simulation: the module's simulator, or a stand-in in tests.</summary>
    public delegate SimulationOutcome Simulate(CircuitModel model, SimulationRequest request, IProgress<double>? progress, CancellationToken cancellationToken);

    public SimulationService(
        Action<string> publish,
        Simulate simulate,
        Func<CircuitModel, CancellationToken, ModuleCalculation> calculate,
        ILog? log = null)
    {
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        _simulate = simulate ?? throw new ArgumentNullException(nameof(simulate));
        _calculate = calculate ?? throw new ArgumentNullException(nameof(calculate));
        _log = log ?? NullLog.Instance;
    }

    /// <summary>The task of the newest request, for tests and shutdown.</summary>
    public Task Current { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts simulating <paramref name="snapshot"/>, which must not change afterwards, and stops the
    /// request before it. The caller replies with <c>scheduled</c>.
    /// </summary>
    public void Schedule(long simulationId, long revision, CircuitModel snapshot, SimulationRequest request)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(request);
        var next = new Request(simulationId, revision, request.Analysis, new CancellationTokenSource());
        lock (_gate)
        {
            _current?.Source.Cancel();
            _current = next;
        }

        Current = Task.Run(() => Run(next, snapshot, request));
    }

    /// <summary>
    /// Stops the request in flight, if any, without publishing: the caller replies with <c>cancelled</c>.
    /// Returns the cancelled request's progress, or null when nothing was running.
    /// </summary>
    public SimulationProgressPayload? Cancel()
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
            return Progress(cancelled, "cancelled");
        }
    }

    /// <summary>Simulates on the calling thread, for callers with no publisher; returns the result.</summary>
    public static SimulationResultPayload SimulateNow(
        long simulationId,
        long revision,
        CircuitModel snapshot,
        SimulationRequest request,
        Simulate simulate,
        Func<CircuitModel, CancellationToken, ModuleCalculation> calculate,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(simulate);
        ArgumentNullException.ThrowIfNull(calculate);
        var outcome = simulate(snapshot, request, progress, cancellationToken);
        ResultStore? engine = null;
        if (outcome.Status == SimulationStatus.Done && outcome.Analysis == SimulationAnalysis.Op)
        {
            // The engine's own values for the same snapshot, shown next to ngspice's.
            var calculation = calculate(snapshot, cancellationToken);
            engine = calculation.Succeeded ? calculation.Results : null;
        }

        return SimulationProjector.Project(simulationId, revision, outcome, engine);
    }

    /// <summary>Writes a result as one message, or as parts when it is larger than one message.</summary>
    public static IReadOnlyList<string> Split(SimulationResultPayload result, Func<string> nextId, string? replyTo) => MessageSplitter.Write(
        MessageTypes.SimulationResult,
        nextId,
        replyTo,
        [result.Problems, result.Axes, result.Series, result.Rows, result.Values, result.Log],
        (part, arrays) => part is null ? result : result with
        {
            Part = part,
            Problems = [.. arrays[0].Cast<NoteView>()],
            Axes = [.. arrays[1].Cast<SimulationAxisView>()],
            Series = [.. arrays[2].Cast<SimulationSeriesView>()],
            Rows = [.. arrays[3].Cast<double?[]>()],
            Values = [.. arrays[4].Cast<SimulationValueView>()],
            Log = [.. arrays[5].Cast<string>()],
        });

    private void Run(Request request, CircuitModel snapshot, SimulationRequest simulation)
    {
        var token = request.Source.Token;
        try
        {
            Publish(request, () => Progress(request, "running", 0));
            var progress = new ThrottledProgress(this, request);
            var result = SimulateNow(request.SimulationId, request.Revision, snapshot, simulation, _simulate, _calculate, progress, token);
            if (result.Status != "done")
            {
                _log.Event("simulation." + result.Status);
            }

            lock (_gate)
            {
                if (_current != request)
                {
                    return;
                }

                foreach (var message in Split(result, NextId, null))
                {
                    _publish(message);
                }

                _publish(BridgeJson.Write(MessageTypes.SimulationProgress, NextId(), null, Progress(request, result.Status)));
                _current = null;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer request, or cancelled; whoever cancelled has replied.
        }
        catch (Exception exception)
        {
            _log.Error("simulation.failed", exception);
            Publish(request, () => Progress(request, "failed"));
            lock (_gate)
            {
                if (_current == request)
                {
                    _current = null;
                }
            }
        }
    }

    private void Publish(Request request, Func<SimulationProgressPayload> payload)
    {
        lock (_gate)
        {
            if (_current == request)
            {
                _publish(BridgeJson.Write(MessageTypes.SimulationProgress, NextId(), null, payload()));
            }
        }
    }

    private static SimulationProgressPayload Progress(Request request, string state, double? fraction = null) => new(
        request.SimulationId,
        request.Revision,
        SimulationProjector.AnalysisName(request.Analysis),
        state,
        fraction,
        fraction is { } value ? QuantityFormatter.FormatPercent(value) : null);

    private string NextId() => $"core-m{Interlocked.Increment(ref _nextId)}";

    private sealed record Request(long SimulationId, long Revision, SimulationAnalysis Analysis, CancellationTokenSource Source);

    /// <summary>
    /// Called on ngspice's thread; forwards whole-percent changes, at most every <see cref="ProgressInterval"/>.
    /// While the previous run is still finishing, the status says so in pt-BR (PR16-P2-crash).
    /// </summary>
    private sealed class ThrottledProgress(SimulationService service, Request request) : ISimulationProgress
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private int _percent;
        private TimeSpan _last = TimeSpan.MinValue;

        public void Waiting(bool waiting)
        {
            _percent = 0;
            _last = TimeSpan.MinValue;
            service.Publish(request, () => waiting
                ? Progress(request, "running") with { Display = Strings.SimWaitingPrevious }
                : Progress(request, "running", 0));
        }

        public void Report(double value)
        {
            if (!double.IsFinite(value))
            {
                return;
            }

            var percent = (int)Math.Floor(Math.Clamp(value, 0, 1) * 100);
            var now = _clock.Elapsed;
            if (percent == _percent || (_last != TimeSpan.MinValue && now - _last < ProgressInterval))
            {
                return;
            }

            _percent = percent;
            _last = now;
            service.Publish(request, () => Progress(request, "running", percent / 100.0));
        }
    }
}
