using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits.Energy;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Validation;
using Labz.Spice;

namespace Labz.Modules.Circuits.Spice;

/// <summary>
/// The Circuits simulator (plan R5): checks the request and the circuit, writes the netlist, runs it in
/// ngspice and maps the vectors back to LABZ result ids, so ngspice numbers line up with the engine's.
/// <list type="bullet">
/// <item><c>.op</c>: <c>node.{net}.V</c>, <c>{component}.V</c> and <c>{component}.I</c>, formula <c>ngspice.op</c>.</item>
/// <item><c>.dc</c> and <c>.tran</c>: one curve per net voltage and per component current over the swept value or time.</item>
/// <item><c>.ac</c>: gain (dB) and phase (°) of the output net, plus the cut-off frequency at −3 dB and the gain
/// and phase there, interpolated on a logarithmic frequency axis. A source cut off from the output, or a gain
/// below <see cref="SilentGainDecibels"/> everywhere, gives no plot but a pt-BR message; a circuit with no
/// capacitor or inductor keeps its flat plot with a message saying why (UX-AC).</item>
/// </list>
/// The simulator never changes the circuit it is given.
/// </summary>
public sealed class CircuitSimulator : IModuleSimulator
{
    public const string OpFormula = "ngspice.op";
    public const string DcFormula = "ngspice.dc";
    public const string AcFormula = "ngspice.ac";
    public const string TranFormula = "ngspice.tran";
    public const string CutoffFormula = "ngspice.ac.fc";
    public const string AtCutoffFormula = "ngspice.ac.at_fc";

    /// <summary>A gain 3 dB down: 20·log10(1/√2).</summary>
    public const double MinusThreeDecibels = -3.0102999566398121;

    /// <summary>A gain this low everywhere means nothing reaches the output (UX-AC).</summary>
    public const double SilentGainDecibels = -200;

    private readonly NgspiceSession _session;

    public CircuitSimulator(NgspiceSession? session = null, FormulaRegistry? formulas = null)
    {
        _session = session ?? new NgspiceSession();
        Formulas = formulas ?? CircuitFormulas.Create();
    }

    public FormulaRegistry Formulas { get; }

    public string LibraryPath => _session.LibraryPath;

    /// <summary>
    /// Changes the netlist lines just before ngspice reads them, for tests only: no circuit the editor
    /// accepts makes ngspice 47 warn, so the warning path is tested with an extra line (PR16-P3-2).
    /// </summary>
    internal Func<IReadOnlyList<string>, IReadOnlyList<string>>? NetlistForTests { get; init; }

    /// <summary>The formulas every ngspice number names (CORE-6).</summary>
    public static void Register(FormulaRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        foreach (var id in new[] { OpFormula, DcFormula, AcFormula, TranFormula, CutoffFormula, AtCutoffFormula })
        {
            registry.Register(Formula.Solver(id));
        }
    }

    public SimulationOutcome Simulate(ProjectDocument project, SimulationRequest request, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(request);
        var mapped = CircuitProjectMapper.Map(project);
        return mapped.Model is null
            ? SimulationOutcome.Without(SimulationStatus.Blocked, request.Analysis, Strings.SimBlocked(), mapped.Problems, [])
            : Simulate(mapped.Model, request, progress, cancellationToken);
    }

    public SimulationOutcome Simulate(CircuitModel model, SimulationRequest request, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(request);
        var (settings, settingProblems) = SimulationSettings.Parse(request, model);
        if (settings is null)
        {
            var problems = settingProblems.Select(message => new ModuleProblem(ProblemCodes.SimulationSetting, message, [])).ToList();
            return SimulationOutcome.Without(SimulationStatus.Blocked, request.Analysis, problems[0].Message, problems, []);
        }

        var circuitProblems = CircuitValidator.Validate(model);
        if (circuitProblems.Any(problem => problem.Blocking))
        {
            return SimulationOutcome.Without(SimulationStatus.Blocked, request.Analysis, Strings.SimBlocked(), circuitProblems, []);
        }

        return Run(model, settings, NetlistWriter.Write(model, settings), progress, cancellationToken);
    }

    private SimulationOutcome Run(CircuitModel model, SimulationSettings settings, Netlist netlist, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Action<bool>? waiting = progress is ISimulationProgress simulationProgress ? simulationProgress.Waiting : null;
        var lines = NetlistForTests is null ? netlist.Lines : NetlistForTests(netlist.Lines);
        var run = _session.Run(lines, progress, cancellationToken, waiting);
        var analysis = settings.Analysis;
        switch (run.Status)
        {
            case SpiceRunStatus.Unavailable:
                return SimulationOutcome.Without(SimulationStatus.Unavailable, analysis, Strings.SimUnavailable(), [], run.Log);
            case SpiceRunStatus.Cancelled:
                return SimulationOutcome.Without(SimulationStatus.Cancelled, analysis, null, [], run.Log);
            case SpiceRunStatus.Failed:
                var detail = run.FailureCode switch
                {
                    SpiceFailureCodes.NetlistRejected => Strings.SimNetlistRejected(),
                    SpiceFailureCodes.SimulatorExit or SpiceFailureCodes.HaltTimeout => Strings.SimSimulatorExit(),
                    _ => Strings.SimAnalysisError(),
                };
                return SimulationOutcome.Without(SimulationStatus.Failed, analysis, Strings.SimFailed(detail), [], run.Log);
        }

        var notes = new List<ModuleProblem>();
        if (run.Warnings.Count > 0)
        {
            notes.Add(new ModuleProblem(ProblemCodes.SimulationWarning, Strings.SimWarnings(run.Warnings.Count), [], Blocking: false));
        }

        var outcome = analysis switch
        {
            SimulationAnalysis.Op => Op(model, netlist, run, notes),
            SimulationAnalysis.Ac => Ac(model, settings, netlist, run, notes),
            _ => Sweep(model, settings, netlist, run, notes),
        };
        return outcome ?? SimulationOutcome.Without(SimulationStatus.Failed, analysis, Strings.SimFailed(Strings.SimNoData()), notes, run.Log);
    }

    private SimulationOutcome? Op(CircuitModel model, Netlist netlist, SpiceRun run, List<ModuleProblem> notes)
    {
        var store = new ResultStore();
        foreach (var net in model.Nets)
        {
            if (netlist.NetNodes.TryGetValue(net.Id, out var node) && node != NetlistWriter.GroundNode && Scalar(run, node) is { } voltage)
            {
                store.Add(new EngineResult(NodeId(net.Id), voltage, KnownUnits.Volt, OpFormula, []));
            }
        }

        foreach (var probe in netlist.Probes)
        {
            if (NodeVoltage(run, probe.FirstNode, 0) is { } first && NodeVoltage(run, probe.SecondNode, 0) is { } second)
            {
                store.Add(new EngineResult(probe.ComponentId + ".V", first - second, KnownUnits.Volt, OpFormula, []));
            }

            if (Scalar(run, probe.CurrentVector) is { } current)
            {
                store.Add(new EngineResult(probe.ComponentId + ".I", current, KnownUnits.Ampere, OpFormula, []));
            }
        }

        return store.All.Count == 0
            ? null
            : new SimulationOutcome(SimulationStatus.Done, SimulationAnalysis.Op, null, notes, null, [], store, run.Log);
    }

    private SimulationOutcome? Sweep(CircuitModel model, SimulationSettings settings, Netlist netlist, SpiceRun run, List<ModuleProblem> notes)
    {
        var tran = settings.Analysis == SimulationAnalysis.Tran;
        var scale = tran ? run.Vector("time") : run.Vector("v-sweep") ?? run.Vector(netlist.SourceElement ?? string.Empty);
        if (scale is null || scale.Length == 0)
        {
            return null;
        }

        var sweep = tran
            ? new SimulationSweep(Strings.SimTime(), KnownUnits.Second, false, scale.Real)
            : new SimulationSweep(Strings.SimSweptSource(settings.SourceId!), KnownUnits.Volt, false, scale.Real);
        var series = new List<SimulationSeries>();
        foreach (var net in model.Nets)
        {
            if (netlist.NetNodes.TryGetValue(net.Id, out var node) && node != NetlistWriter.GroundNode
                && run.Vector(node) is { } vector && vector.Length == scale.Length)
            {
                series.Add(new SimulationSeries(NodeId(net.Id), NodeId(net.Id), Strings.SimNodeVoltage(net.Id), KnownUnits.Volt, vector.Real));
            }
        }

        foreach (var probe in netlist.Probes)
        {
            if (run.Vector(probe.CurrentVector) is { } vector && vector.Length == scale.Length)
            {
                var id = probe.ComponentId + ".I";
                series.Add(new SimulationSeries(id, id, Strings.SimCurrent(probe.ComponentId), KnownUnits.Ampere, vector.Real));
            }
        }

        if (series.Count == 0)
        {
            return null;
        }

        if (!tran)
        {
            // UX-DC: a .dc sweep lists every curve but marks the main ones, which the plot shows first.
            var defaults = DcDefaults.Pick(model, settings.SourceId, series);
            series = [.. series.Select(item => defaults.Contains(item.Id) ? item with { Default = true } : item)];
        }

        return new SimulationOutcome(SimulationStatus.Done, settings.Analysis, null, notes, sweep, series, new ResultStore(), run.Log);
    }

    private SimulationOutcome? Ac(CircuitModel model, SimulationSettings settings, Netlist netlist, SpiceRun run, List<ModuleProblem> notes)
    {
        var frequency = run.Vector("frequency");
        var net = settings.OutputNet!;
        if (frequency is null || !netlist.NetNodes.TryGetValue(net, out var node))
        {
            return null;
        }

        var count = frequency.Length;
        var gain = new double[count];
        var phase = new double[count];
        if (node == NetlistWriter.GroundNode)
        {
            Array.Fill(gain, double.NegativeInfinity);
        }
        else
        {
            var vector = run.Vector(node);
            if (vector is null || vector.Length != count)
            {
                return null;
            }

            var imaginary = vector.Imaginary ?? new double[count];
            double previous = 0;
            for (var i = 0; i < count; i++)
            {
                gain[i] = 20 * Math.Log10(Math.Sqrt((vector.Real[i] * vector.Real[i]) + (imaginary[i] * imaginary[i])));
                var degrees = Math.Atan2(imaginary[i], vector.Real[i]) * 180 / Math.PI;

                // Unwrap, so a phase that keeps falling does not jump by 360°.
                while (i > 0 && degrees - previous > 180)
                {
                    degrees -= 360;
                }

                while (i > 0 && degrees - previous < -180)
                {
                    degrees += 360;
                }

                phase[i] = degrees;
                previous = degrees;
            }
        }

        // UX-AC: a source cut off from the output, or a gain that is numerical noise, has nothing to plot.
        var source = settings.SourceId!;
        var verdict = AcVerdictOf(
            SourceReaches(model, source, net),
            gain,
            model.Components.Any(component => component.Type is ComponentLibrary.Capacitor or ComponentLibrary.Inductor));
        if (verdict == AcVerdict.NothingReaches)
        {
            return new SimulationOutcome(
                SimulationStatus.Done, SimulationAnalysis.Ac, Strings.SimAcDisconnected(source), notes, null, [], new ResultStore(), run.Log);
        }

        var flat = verdict == AcVerdict.Flat;
        var frequencies = frequency.Real;
        var nodeId = NodeId(net);
        var series = new List<SimulationSeries>
        {
            new(nodeId + ".dB", nodeId, Strings.SimGain(net), KnownUnits.Decibel, gain),
            new(nodeId + ".phase", nodeId, Strings.SimPhase(net), KnownUnits.Degree, phase),
        };
        var store = new ResultStore();
        if (Cutoff(frequencies, gain) is { } cutoff)
        {
            var cutoffId = $"ac.{net}.fc";
            store.Add(new EngineResult(cutoffId, cutoff, KnownUnits.Hertz, CutoffFormula, []));
            store.Add(new EngineResult($"ac.{net}.gainAtFc", LogInterpolate(frequencies, gain, cutoff), KnownUnits.Decibel, AtCutoffFormula, [cutoffId]));
            store.Add(new EngineResult($"ac.{net}.phaseAtFc", LogInterpolate(frequencies, phase, cutoff), KnownUnits.Degree, AtCutoffFormula, [cutoffId]));
        }
        else if (!flat)
        {
            notes.Add(new ModuleProblem(ProblemCodes.SimulationNoCutoff, Strings.SimNoCutoff(net), [], Blocking: false));
        }

        var sweep = new SimulationSweep(Strings.SimFrequency(), KnownUnits.Hertz, true, frequencies);
        return new SimulationOutcome(SimulationStatus.Done, SimulationAnalysis.Ac, flat ? Strings.SimAcFlat() : null, notes, sweep, series, store, run.Log);
    }

    /// <summary>
    /// What an <c>.ac</c> result can show (UX-AC): nothing when the source does not reach the output or the gain is
    /// below <see cref="SilentGainDecibels"/> (or not a number) at every frequency; a flat response, with a note, when
    /// the circuit has no capacitor or inductor; otherwise a curve. The first case wins over the second.
    /// </summary>
    public static AcVerdict AcVerdictOf(bool sourceReaches, IReadOnlyList<double> gain, bool hasCapacitorOrInductor)
    {
        ArgumentNullException.ThrowIfNull(gain);
        if (!sourceReaches || gain.All(value => !(value >= SilentGainDecibels)))
        {
            return AcVerdict.NothingReaches;
        }

        return hasCapacitorOrInductor ? AcVerdict.Curve : AcVerdict.Flat;
    }

    /// <summary>
    /// Whether the source's first (positive) terminal reaches the output net through the circuit: every component
    /// but the source conducts, except an open switch, and the walk never goes through a Terra net, so the
    /// ground return of the source does not count as a path (UX-AC).
    /// </summary>
    public static bool SourceReaches(CircuitModel model, string sourceId, string outputNet)
    {
        ArgumentNullException.ThrowIfNull(model);
        var source = model.Components.FirstOrDefault(component => component.Id == sourceId);
        if (source is null || source.Pins.Count == 0)
        {
            return false;
        }

        var grounds = model.Components.Where(component => component.Type == ComponentLibrary.Ground).Select(component => component.Id).ToHashSet(StringComparer.Ordinal);
        var netsOfPin = new Dictionary<(string Component, string Pin), List<Net>>();
        foreach (var net in model.Nets)
        {
            foreach (var pin in net.Pins)
            {
                if (!netsOfPin.TryGetValue((pin.ComponentId, pin.Pin), out var list))
                {
                    netsOfPin[(pin.ComponentId, pin.Pin)] = list = [];
                }

                list.Add(net);
            }
        }

        var conducting = model.Components
            .Where(component => component.Id != sourceId && !grounds.Contains(component.Id)
                && !(component.Type == ComponentLibrary.Switch && !component.IsClosedSwitch))
            .ToDictionary(component => component.Id, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<Net>(netsOfPin.GetValueOrDefault((sourceId, source.Pins[0])) ?? []);
        while (queue.TryDequeue(out var net))
        {
            if (!seen.Add(net.Id) || net.Pins.Any(pin => grounds.Contains(pin.ComponentId)))
            {
                continue;
            }

            if (net.Id == outputNet)
            {
                return true;
            }

            foreach (var pin in net.Pins)
            {
                if (conducting.TryGetValue(pin.ComponentId, out var component))
                {
                    foreach (var other in component.Pins)
                    {
                        foreach (var next in netsOfPin.GetValueOrDefault((component.Id, other)) ?? [])
                        {
                            queue.Enqueue(next);
                        }
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The frequency where the gain is 3 dB below its maximum, interpolated in log f: after the
    /// maximum for a low-pass response, before it for a high-pass one. Null when the gain never drops 3 dB.
    /// </summary>
    public static double? Cutoff(IReadOnlyList<double> frequencies, IReadOnlyList<double> gain)
    {
        ArgumentNullException.ThrowIfNull(frequencies);
        ArgumentNullException.ThrowIfNull(gain);
        if (gain.Count < 2 || gain.Count != frequencies.Count)
        {
            return null;
        }

        var peak = 0;
        for (var i = 1; i < gain.Count; i++)
        {
            if (gain[i] > gain[peak])
            {
                peak = i;
            }
        }

        if (!double.IsFinite(gain[peak]))
        {
            return null;
        }

        var level = gain[peak] + MinusThreeDecibels;
        for (var i = peak; i + 1 < gain.Count; i++)
        {
            if (gain[i] >= level && gain[i + 1] < level)
            {
                return Crossing(frequencies, gain, i, level);
            }
        }

        for (var i = peak; i > 0; i--)
        {
            if (gain[i] >= level && gain[i - 1] < level)
            {
                return Crossing(frequencies, gain, i - 1, level);
            }
        }

        return null;
    }

    /// <summary>Linear interpolation of <paramref name="values"/> at <paramref name="x"/> over increasing <paramref name="xs"/>.</summary>
    public static double Interpolate(IReadOnlyList<double> xs, IReadOnlyList<double> values, double x) =>
        InterpolateWith(xs, values, x, value => value);

    /// <summary>Interpolation of <paramref name="values"/> at <paramref name="x"/> on a logarithmic axis.</summary>
    public static double LogInterpolate(IReadOnlyList<double> xs, IReadOnlyList<double> values, double x) =>
        InterpolateWith(xs, values, x, Math.Log10);

    private static double InterpolateWith(IReadOnlyList<double> xs, IReadOnlyList<double> values, double x, Func<double, double> axis)
    {
        ArgumentNullException.ThrowIfNull(xs);
        ArgumentNullException.ThrowIfNull(values);
        if (xs.Count == 0 || xs.Count != values.Count)
        {
            throw new ArgumentException("The two lists must be non-empty and of equal length.", nameof(values));
        }

        if (x <= xs[0])
        {
            return values[0];
        }

        for (var i = 1; i < xs.Count; i++)
        {
            if (x <= xs[i])
            {
                var span = axis(xs[i]) - axis(xs[i - 1]);
                var t = span == 0 ? 0 : (axis(x) - axis(xs[i - 1])) / span;
                return values[i - 1] + (t * (values[i] - values[i - 1]));
            }
        }

        return values[^1];
    }

    private static double Crossing(IReadOnlyList<double> frequencies, IReadOnlyList<double> gain, int i, double level)
    {
        var t = (level - gain[i]) / (gain[i + 1] - gain[i]);
        var logF = Math.Log10(frequencies[i]) + (t * (Math.Log10(frequencies[i + 1]) - Math.Log10(frequencies[i])));
        return Math.Pow(10, logF);
    }

    /// <summary>
    /// The pt-BR label of a single simulation value, by its result id: a node voltage, a component's
    /// voltage or current, or one of the cutoff values of an AC sweep. Other ids are shown as they are.
    /// </summary>
    public static string ValueLabel(string resultId)
    {
        ArgumentNullException.ThrowIfNull(resultId);
        const string Node = "node.";
        const string Ac = "ac.";
        if (resultId.StartsWith(Node, StringComparison.Ordinal) && resultId.EndsWith(".V", StringComparison.Ordinal) && resultId.Length > Node.Length + 2)
        {
            return Strings.SimNodeVoltage(resultId[Node.Length..^2]);
        }

        if (resultId.StartsWith(Ac, StringComparison.Ordinal))
        {
            var dot = resultId.LastIndexOf('.');
            var net = dot > Ac.Length ? resultId[Ac.Length..dot] : string.Empty;
            switch (resultId[(dot + 1)..])
            {
                case "fc" when net.Length > 0:
                    return Strings.SimCutoff(net);
                case "gainAtFc" when net.Length > 0:
                    return Strings.SimGainAtCutoff(net);
                case "phaseAtFc" when net.Length > 0:
                    return Strings.SimPhaseAtCutoff(net);
            }
        }

        if (resultId.EndsWith(".V", StringComparison.Ordinal) && resultId.Length > 2)
        {
            return Strings.SimComponentVoltage(resultId[..^2]);
        }

        if (resultId.EndsWith(".I", StringComparison.Ordinal) && resultId.Length > 2)
        {
            return Strings.SimCurrent(resultId[..^2]);
        }

        return resultId;
    }

    private static string NodeId(string net) => Results.CircuitResults.NodeVoltageId(net);

    private static double? Scalar(SpiceRun run, string name) =>
        run.Vector(name) is { Length: > 0 } vector ? vector.Real[0] : null;

    private static double? NodeVoltage(SpiceRun run, string node, int index) =>
        node == NetlistWriter.GroundNode ? 0 : run.Vector(node) is { } vector && vector.Length > index ? vector.Real[index] : null;
}

/// <summary>What an <c>.ac</c> result can show (UX-AC).</summary>
public enum AcVerdict
{
    /// <summary>A curve with a cut-off frequency to look for.</summary>
    Curve,

    /// <summary>A flat response: the circuit has no capacitor or inductor.</summary>
    Flat,

    /// <summary>Nothing reaches the output: no plot, only the explanation.</summary>
    NothingReaches,
}
