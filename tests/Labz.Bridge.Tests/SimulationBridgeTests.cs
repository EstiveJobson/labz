using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

/// <summary>
/// The simulation messages through the dispatcher (R5): settings refused up front, progress, cancel,
/// failures and a missing ngspice.dll. ngspice itself is stood in for, so these run without the DLL;
/// <see cref="SimulationNgspiceTests"/> runs the real one.
/// </summary>
public sealed class SimulationBridgeTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // G8: a bad setting is refused with invalid_action in pt-BR before anything runs; nothing changes.
    [Fact]
    public void A_bad_setting_is_refused_in_ptbr_and_nothing_changes()
    {
        var ran = false;
        var dispatcher = OpenRef1(new BridgeOptions { Simulate = (_, request, _, _) => { ran = true; return Done(request); } });
        var revision = dispatcher.Session.Revision;
        var before = Canonical(dispatcher);

        var reply = BridgeAssert.Event(
            Assert.Single(dispatcher.Handle(Command("requestSimulation", """{ "analysis": "dc", "settings": { "source": "BAT1", "start": "9 V", "stop": "13 V", "step": "abc" } }"""))),
            MessageTypes.Error)["payload"]!;

        Assert.Equal(ErrorCodes.InvalidAction, reply["code"]!.GetValue<string>());
        Assert.StartsWith("O campo \"Passo\" da simulação é inválido", reply["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(ran);
        Assert.Equal(revision, dispatcher.Session.Revision);
        Assert.Equal(before, Canonical(dispatcher));
    }

    // SIM-2 (bridge): with no ngspice.dll the result says so in pt-BR, and the engine still solves.
    [Fact]
    public void A_missing_dll_is_unavailable_and_request_solve_still_works()
    {
        var dispatcher = OpenRef1(new BridgeOptions { NgspicePath = Path.Combine(Path.GetTempPath(), "labz-no-ngspice", "ngspice.dll") });

        var replies = dispatcher.Handle(Command("requestSimulation", """{ "analysis": "op", "settings": {} }"""));

        var result = BridgeAssert.Event(replies[0], MessageTypes.SimulationResult)["payload"]!;
        Assert.Equal("unavailable", result["status"]!.GetValue<string>());
        Assert.Equal("ngspice", result["source"]!.GetValue<string>());
        Assert.Contains("ngspice.dll", result["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Os cálculos do motor continuam funcionando.", result["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("unavailable", BridgeAssert.Event(replies[^1], MessageTypes.SimulationProgress)["payload"]!["state"]!.GetValue<string>());

        var solved = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("requestSolve", "{}"))), MessageTypes.SolveResult)["payload"]!;
        Assert.Equal("ok", solved["status"]!.GetValue<string>());
        var r1 = solved["components"]!.AsArray().Single(row => row!["componentId"]!.GetValue<string>() == "R1")!;
        Assert.Equal("19,87 mA", r1["current"]!["display"]!.GetValue<string>());
    }

    // SIM-7 (core): progress while running; cancel answers at once, publishes no result, and leaves
    // the project and its revision as they were. The next request runs.
    [Fact]
    public async Task Cancel_stops_the_run_and_leaves_the_project_unchanged()
    {
        var events = new Events();
        var started = new ManualResetEventSlim();
        var calls = 0;
        var dispatcher = OpenRef1(new BridgeOptions
        {
            Publish = events.Add,
            SolveDelay = TimeSpan.FromHours(1),
            Simulate = (_, request, progress, token) =>
            {
                if (Interlocked.Increment(ref calls) > 1)
                {
                    return Done(request);
                }

                for (var step = 1; step <= 3; step++)
                {
                    progress?.Report(step * 0.1);
                    Thread.Sleep(SimulationService.ProgressInterval + TimeSpan.FromMilliseconds(20));
                }

                started.Set();
                return token.WaitHandle.WaitOne(Timeout)
                    ? SimulationOutcome.Without(SimulationStatus.Cancelled, request.Analysis, null, [], [])
                    : Done(request);
            },
        });
        var revision = dispatcher.Session.Revision;
        var before = Canonical(dispatcher);

        var scheduled = BridgeAssert.Event(
            Assert.Single(dispatcher.Handle(Command("requestSimulation", """{ "analysis": "tran", "settings": { "step": "1 ms", "stop": "5 s" } }"""))),
            MessageTypes.SimulationProgress)["payload"]!;
        Assert.Equal("scheduled", scheduled["state"]!.GetValue<string>());
        var simulationId = scheduled["simulationId"]!.GetValue<long>();
        Assert.True(started.Wait(Timeout));

        var clock = Stopwatch.StartNew();
        var cancelled = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("cancelSimulation", "{}"))), MessageTypes.SimulationProgress)["payload"]!;
        await dispatcher.Simulator!.Current.WaitAsync(Timeout);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"cancel took {clock.Elapsed}");
        Assert.Equal("cancelled", cancelled["state"]!.GetValue<string>());
        Assert.Equal(simulationId, cancelled["simulationId"]!.GetValue<long>());
        Assert.Equal(revision, dispatcher.Session.Revision);
        Assert.Equal(before, Canonical(dispatcher));
        Assert.DoesNotContain(events.All, message => message["type"]!.GetValue<string>() == MessageTypes.SimulationResult);
        var running = events.Progress(simulationId).Where(payload => payload["fraction"] is not null).ToList();
        Assert.Equal(["0 %", "10 %", "20 %", "30 %"], running.Select(payload => payload["display"]!.GetValue<string>()));
        Assert.Equal([0, 0.1, 0.2, 0.3], running.Select(payload => payload["fraction"]!.GetValue<double>()));

        dispatcher.Handle(Command("requestSimulation", """{ "analysis": "op", "settings": {} }"""));
        var next = await events.WaitFor(MessageTypes.SimulationProgress, payload => payload["state"]!.GetValue<string>() == "done");
        Assert.Equal(simulationId + 1, next["simulationId"]!.GetValue<long>());
    }

    [Fact]
    public void Cancel_with_nothing_running_is_refused_in_ptbr()
    {
        var dispatcher = OpenRef1(new BridgeOptions { Publish = _ => { } });

        var reply = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("cancelSimulation", "{}"))), MessageTypes.Error)["payload"]!;

        Assert.Equal("Nenhuma simulação em andamento para cancelar.", reply["message"]!.GetValue<string>());
    }

    // SIM-8 (bridge): a failed run carries its pt-BR message and the raw log.
    [Fact]
    public void A_failed_run_carries_the_message_and_the_raw_log()
    {
        const string Message = "Erro na simulação: o ngspice não encontrou uma solução. Veja o log da simulação.";
        var dispatcher = OpenRef1(new BridgeOptions
        {
            Simulate = (_, request, _, _) => SimulationOutcome.Without(SimulationStatus.Failed, request.Analysis, Message, [], ["stderr Error: singular matrix", "stdout ok"]),
        });

        var replies = dispatcher.Handle(Command("requestSimulation", """{ "analysis": "op", "settings": {} }"""));

        var result = BridgeAssert.Event(replies[0], MessageTypes.SimulationResult)["payload"]!;
        Assert.Equal("failed", result["status"]!.GetValue<string>());
        Assert.Equal(Message, result["message"]!.GetValue<string>());
        Assert.Equal(["stderr Error: singular matrix", "stdout ok"], result["log"]!.AsArray().Select(line => line!.GetValue<string>()));
        Assert.Empty(result["axes"]!.AsArray());
        Assert.Equal("failed", BridgeAssert.Event(replies[^1], MessageTypes.SimulationProgress)["payload"]!["state"]!.GetValue<string>());
    }

    // BRG-5: a long run is thinned to at most 2001 rows and split into parts of at most 64 KiB.
    [Fact]
    public void A_long_run_is_thinned_and_split_into_valid_parts()
    {
        var dispatcher = OpenRef1(new BridgeOptions { Simulate = (_, request, _, _) => Long(request, 50_001, 12) });

        var replies = dispatcher.Handle(Command("requestSimulation", """{ "analysis": "tran", "settings": { "step": "100 µs", "stop": "5 s" } }"""));

        var parts = replies.Take(replies.Count - 1).Select(reply => BridgeAssert.Event(reply, MessageTypes.SimulationResult)["payload"]!).ToList();
        Assert.True(parts.Count > 1);
        Assert.All(replies, reply => Assert.InRange(Encoding.UTF8.GetByteCount(reply), 1, BridgeContract.MaxMessageBytes));
        Assert.Equal(Enumerable.Range(0, parts.Count), parts.Select(part => part["part"]!["index"]!.GetValue<int>()));
        var rows = parts.SelectMany(part => part["rows"]!.AsArray()).ToList();
        Assert.Equal(SimulationProjector.MaxRows, rows.Count);
        Assert.Equal(0, rows[0]![0]!.GetValue<double>());
        Assert.Equal(5, rows[^1]![0]!.GetValue<double>());
        Assert.Equal(12, parts.SelectMany(part => part["series"]!.AsArray()).Count());
        Assert.All(rows, row => Assert.Equal(13, row!.AsArray().Count));
    }

    // A sweep of the 500-component test schematic has about 1000 curves: fewer rows keep it to a few MB.
    [Fact]
    public void A_wide_run_gets_fewer_rows_so_the_plot_stays_a_few_megabytes()
    {
        var dispatcher = OpenRef1(new BridgeOptions { Simulate = (_, request, _, _) => Long(request, 150_001, 999) });

        var replies = dispatcher.Handle(Command("requestSimulation", """{ "analysis": "tran", "settings": { "step": "1 ms", "stop": "150 s" } }"""));

        var rows = replies.Take(replies.Count - 1).SelectMany(reply => JsonNode.Parse(reply)!["payload"]!["rows"]!.AsArray()).ToList();
        Assert.Equal(SimulationProjector.MaxCells / 1000, rows.Count);
        Assert.InRange(replies.Sum(reply => (long)Encoding.UTF8.GetByteCount(reply)), 1, 6_000_000);
        Assert.Equal(SimulationProjector.MinRows, SimulationProjector.RowLimit(100_000));
        Assert.Equal(SimulationProjector.MaxRows, SimulationProjector.RowLimit(13));
    }

    [Fact]
    public void Non_finite_points_are_sent_as_null()
    {
        var outcome = new SimulationOutcome(
            SimulationStatus.Done,
            SimulationAnalysis.Ac,
            null,
            [],
            new SimulationSweep("Frequência", KnownUnits.Hertz, true, [10, 100, 1000]),
            [new SimulationSeries("node.OUT.V.dB", "node.OUT.V", "Ganho de V(OUT)", KnownUnits.Decibel, [0, double.NegativeInfinity, double.NaN])],
            new ResultStore(),
            []);

        var result = SimulationProjector.Project(1, 1, outcome);

        Assert.Equal([0.0, null, null], result.Rows.Select(row => row[1]));
    }

    // BRG-2: the core writes every tick label; a Bode sweep gets decade ticks on a log axis.
    [Fact]
    public void Axes_carry_core_tick_labels()
    {
        var log = SimulationProjector.LogAxis("x", "Frequência (Hz)", KnownUnits.Hertz, [10, 100_000]);
        Assert.Equal("log", log.Scale);
        Assert.Equal(["10 Hz", "100 Hz", "1 kHz", "10 kHz", "100 kHz"], log.Ticks.Select(tick => tick.Display));

        var gain = SimulationProjector.LinearAxis("dB", "Ganho (dB)", KnownUnits.Decibel, [-0.0004, -36.2], pad: true);
        Assert.Equal(-40, gain.Min);
        Assert.Equal(0, gain.Max);
        Assert.Equal(["-40 dB", "-30 dB", "-20 dB", "-10 dB", "0 dB"], gain.Ticks.Select(tick => tick.Display));

        var voltage = SimulationProjector.LinearAxis("V", "Tensão (V)", KnownUnits.Volt, [0, 0.3, 11.92], pad: true);
        Assert.Equal(["0 V", "2 V", "4 V", "6 V", "8 V", "10 V", "12 V"], voltage.Ticks.Select(tick => tick.Display));

        var close = SimulationProjector.LinearAxis("V", "Tensão (V)", KnownUnits.Volt, [12.0001, 12.0002], pad: true);
        Assert.Equal(close.Ticks.Count, close.Ticks.Select(tick => tick.Display).Distinct().Count());

        var flat = SimulationProjector.LinearAxis("A", "Corrente (A)", KnownUnits.Ampere, [0, 0], pad: true);
        Assert.True(flat.Min < 0 && flat.Max > 0);
        Assert.Contains("0 A", flat.Ticks.Select(tick => tick.Display));
    }

    // UX-AC: a flat gain and phase, with numerical noise, get an axis of at least 6 dB and 10°, never a zoom into the noise.
    [Fact]
    public void A_flat_ac_response_gets_a_sane_axis_span_and_its_message()
    {
        var outcome = new SimulationOutcome(
            SimulationStatus.Done,
            SimulationAnalysis.Ac,
            "O circuito não tem capacitor nem indutor, então a resposta é plana em todas as frequências. Adicione um C ou um L para ver uma curva.",
            [],
            new SimulationSweep("Frequência", KnownUnits.Hertz, true, [10, 100, 1000]),
            [
                new SimulationSeries("node.N_BAT.V.dB", "node.N_BAT.V", "Ganho de V(N_BAT)", KnownUnits.Decibel, [-34.151, -34.151 + 1e-9, -34.151 - 1e-9]),
                new SimulationSeries("node.N_BAT.V.phase", "node.N_BAT.V", "Fase de V(N_BAT)", KnownUnits.Degree, [1e-12, -1e-12, 0]),
            ],
            new ResultStore(),
            []);

        var result = SimulationProjector.Project(1, 1, outcome);

        var gain = result.Axes.Single(axis => axis.Id == "dB");
        var phase = result.Axes.Single(axis => axis.Id == "°");
        Assert.True(gain.Max - gain.Min >= 6, $"{gain.Min}..{gain.Max}");
        Assert.InRange(-34.151, gain.Min, gain.Max);
        Assert.True(phase.Max - phase.Min >= 10, $"{phase.Min}..{phase.Max}");
        Assert.Equal(outcome.Message, result.Message);
        Assert.Equal(2, result.Series.Count);

        // A real Bode curve keeps its own range.
        var curve = SimulationProjector.LinearAxis("dB", "Ganho (dB)", KnownUnits.Decibel, [-0.0004, -36.2], pad: true, SimulationProjector.MinSpan(KnownUnits.Decibel));
        Assert.Equal((-40.0, 0.0), (curve.Min, curve.Max));
    }

    // UX-DC: the main curves carry "default": true; the others leave the field out, so v1 readers see no change.
    [Fact]
    public void Main_dc_curves_are_marked_default_and_the_others_leave_the_field_out()
    {
        var outcome = new SimulationOutcome(
            SimulationStatus.Done,
            SimulationAnalysis.Dc,
            null,
            [],
            new SimulationSweep("Tensão de BAT1", KnownUnits.Volt, false, [9, 13]),
            [
                new SimulationSeries("node.N_BAT.V", "node.N_BAT.V", "V(N_BAT)", KnownUnits.Volt, [9, 13], Default: true),
                new SimulationSeries("node.N1AB.V", "node.N1AB.V", "V(N1AB)", KnownUnits.Volt, [3, 3.1]),
                new SimulationSeries("BAT1.I", "BAT1.I", "I(BAT1)", KnownUnits.Ampere, [0, 0.2], Default: true),
            ],
            new ResultStore(),
            []);

        var json = JsonNode.Parse(BridgeJson.Write(MessageTypes.SimulationResult, "core-m1", null, SimulationProjector.Project(1, 1, outcome)))!;
        Assert.True(BridgeSchema.IsValid(json.ToJsonString()));

        var series = json["payload"]!["series"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!.AsObject());
        Assert.True(series["node.N_BAT.V"]["default"]!.GetValue<bool>());
        Assert.True(series["BAT1.I"]["default"]!.GetValue<bool>());
        Assert.False(series["node.N1AB.V"].ContainsKey("default"));
    }

    [Fact]
    public void Op_values_show_ngspice_and_the_engine_side_by_side()
    {
        var values = new ResultStore();
        values.Add(new EngineResult("R1.I", 0.0199, KnownUnits.Ampere, "ngspice.op", []));
        values.Add(new EngineResult("node.N_BAT.V", 11.98, KnownUnits.Volt, "ngspice.op", []));
        var engine = new ResultStore();
        engine.Add(new EngineResult("R1.I", 0.019868, KnownUnits.Ampere, "mna.dc", []));
        var outcome = new SimulationOutcome(SimulationStatus.Done, SimulationAnalysis.Op, null, [], null, [], values, []);

        var result = SimulationProjector.Project(3, 7, outcome, engine);

        Assert.Equal(
            [("R1.I", "I(R1)", "ngspice", "19,9 mA"), ("R1.I", "I(R1)", "engine", "19,87 mA"), ("node.N_BAT.V", "V(N_BAT)", "ngspice", "11,98 V")],
            result.Values.Select(value => (value.ResultId, value.Label, value.Source, value.Display)));
        Assert.Empty(result.Axes);
        Assert.Empty(result.Rows);
    }

    internal static BridgeDispatcher OpenRef1(BridgeOptions options)
    {
        var dispatcher = new BridgeDispatcher(options);
        dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }""", "web-0"));
        return dispatcher;
    }

    private static string Canonical(BridgeDispatcher dispatcher) =>
        Labz.Core.Project.ProjectLoader.Save(dispatcher.Session.Project);

    private static SimulationOutcome Done(SimulationRequest request)
    {
        var values = new ResultStore();
        values.Add(new EngineResult("R1.I", 0.0199, KnownUnits.Ampere, "ngspice.op", []));
        return new SimulationOutcome(SimulationStatus.Done, request.Analysis, null, [], null, [], values, []);
    }

    private static SimulationOutcome Long(SimulationRequest request, int points, int seriesCount)
    {
        var time = Enumerable.Range(0, points).Select(i => 5.0 * i / (points - 1)).ToArray();
        var series = Enumerable.Range(1, seriesCount)
            .Select(n => new SimulationSeries($"node.N{n}.V", $"node.N{n}.V", $"V(N{n})", KnownUnits.Volt, [.. time.Select(t => n * (1 - Math.Exp(-t)))]))
            .ToList();
        return new SimulationOutcome(SimulationStatus.Done, request.Analysis, null, [], new SimulationSweep("Tempo", KnownUnits.Second, false, time), series, new ResultStore(), []);
    }

    /// <summary>Collects published events; each must match the schema and fit in one message.</summary>
    internal sealed class Events
    {
        private readonly ConcurrentQueue<JsonNode> _events = new();
        private readonly SemaphoreSlim _arrived = new(0);

        public IReadOnlyList<JsonNode> All => [.. _events];

        public void Add(string message)
        {
            Assert.True(BridgeSchema.IsValid(message), $"Published event does not match the schema: {message}");
            Assert.InRange(Encoding.UTF8.GetByteCount(message), 1, BridgeContract.MaxMessageBytes);
            _events.Enqueue(JsonNode.Parse(message)!);
            _arrived.Release();
        }

        public IEnumerable<JsonNode> Progress(long simulationId) => All
            .Where(message => message["type"]!.GetValue<string>() == MessageTypes.SimulationProgress)
            .Select(message => message["payload"]!)
            .Where(payload => payload["simulationId"]!.GetValue<long>() == simulationId);

        public async Task<JsonNode> WaitFor(string type, Func<JsonNode, bool> match)
        {
            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < Timeout)
            {
                var found = All.FirstOrDefault(message => message["type"]!.GetValue<string>() == type && match(message["payload"]!));
                if (found is not null)
                {
                    return found["payload"]!;
                }

                await _arrived.WaitAsync(TimeSpan.FromMilliseconds(50));
            }

            throw new TimeoutException($"No matching {type}.");
        }
    }
}
