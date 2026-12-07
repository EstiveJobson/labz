using Labz.Core.Modules;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Spice;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

/// <summary>ngspice keeps global state, so every test here that loads it runs serially.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NgspiceCollection
{
    public const string Name = "ngspice";
}

/// <summary>The real ngspice.dll through the bridge (R5). Needs native/ngspice next to the tests.</summary>
[Collection(NgspiceCollection.Name)]
[Trait("Category", "Spice")]
public sealed class SimulationNgspiceTests
{
    // The values table puts ngspice next to the engine under the same result id, so both must use the
    // same sign for currents and voltages. On REF-1 A they agree within the 3% the LED model allows,
    // or within 1 mV and 1 µA where the engine has an exact zero (a closed switch has Ron = 1 mΩ in ngspice).
    [Fact]
    public void Ngspice_and_the_engine_agree_on_ref1_scenario_a_with_the_same_signs()
    {
        var model = CircuitProjectMapper.Map(BridgeDispatcher.LoadRef1()).Model!;
        var outcome = new CircuitSimulator().Simulate(model, new SimulationRequest(SimulationAnalysis.Op, new Dictionary<string, string>()));
        var engine = new CircuitsModule().Calculate(model).Results;

        Assert.Equal(SimulationStatus.Done, outcome.Status);
        Assert.True(outcome.Values.All.Count > 20);
        foreach (var value in outcome.Values.All)
        {
            var computed = engine.Get(value.ResultId).Value;
            Assert.True(
                Math.Abs(value.Value - computed) <= Math.Max(value.ResultId.EndsWith(".V", StringComparison.Ordinal) ? 1e-3 : 1e-6, 0.03 * Math.Abs(computed)),
                $"{value.ResultId}: ngspice {value.Value}, engine {computed}");
        }
    }

    [Fact]
    public async Task A_dc_sweep_publishes_progress_and_a_valid_split_result()
    {
        var events = new SimulationBridgeTests.Events();
        var dispatcher = SimulationBridgeTests.OpenRef1(new BridgeOptions { Publish = events.Add, SolveDelay = TimeSpan.FromHours(1) });

        dispatcher.Handle(Command("requestSimulation", """{ "analysis": "dc", "settings": { "source": "BAT1", "start": "9 V", "stop": "13 V", "step": "10 mV" } }"""));
        var done = await events.WaitFor(MessageTypes.SimulationProgress, payload => payload["state"]!.GetValue<string>() is "done" or "failed" or "unavailable");

        Assert.Equal("done", done["state"]!.GetValue<string>());
        var parts = events.All.Where(message => message["type"]!.GetValue<string>() == MessageTypes.SimulationResult).Select(message => message["payload"]!).ToList();
        var rows = parts.SelectMany(part => part["rows"]!.AsArray()).ToList();
        Assert.Equal(401, rows.Count);
        var axes = parts.SelectMany(part => part["axes"]!.AsArray()).ToList();
        Assert.Equal("Tensão de BAT1 (V)", axes[0]!["label"]!.GetValue<string>());
        Assert.Equal(["x", "V", "A"], axes.Select(axis => axis!["id"]!.GetValue<string>()));
        Assert.Contains(parts.SelectMany(part => part["series"]!.AsArray()), series => series!["label"]!.GetValue<string>() == "I(R1)");
    }
}
