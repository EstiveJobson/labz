using System.Text.Json.Nodes;
using Labz.Core.Modules;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Spice;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

/// <summary>
/// PR15-P2-1: ground comes only from the Terra (GND) component. REF-1 used to name its ground net "0",
/// and that id was a hidden ground of its own: deleting the Terra, or the wire to it, changed nothing.
/// </summary>
public sealed class GroundTests
{
    [Fact]
    public void Deleting_the_terra_from_ref1_reports_the_missing_ground_and_suspends_the_calculation()
    {
        var dispatcher = OpenRef1();

        var patch = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("deleteComponent", """{ "componentId": "GND" }"""))), MessageTypes.StatePatch)["payload"]!;

        var missing = Assert.Single(patch["problems"]!.AsArray(), problem => problem!["code"]!.GetValue<string>() == "missing_ground")!;
        Assert.True(missing["blocking"]!.GetValue<bool>());
        Assert.Equal("O circuito não tem terra. Ligue um componente Terra ao circuito.", missing["message"]!.GetValue<string>());
        Assert.Equal("blocked", Solve(dispatcher)["status"]!.GetValue<string>());
    }

    [Fact]
    public void Deleting_the_wire_from_bat1_to_the_terra_leaves_the_circuit_with_no_ground_reference()
    {
        var dispatcher = OpenRef1();
        var wireId = GroundWire(dispatcher);

        var patch = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("deleteWire", $$"""{ "wireId": "{{wireId}}" }"""))), MessageTypes.StatePatch)["payload"]!;

        var floating = Assert.Single(patch["problems"]!.AsArray(), problem => problem!["code"]!.GetValue<string>() == "floating_node")!;
        Assert.True(floating["blocking"]!.GetValue<bool>());
        Assert.Contains("BAT1", floating["componentIds"]!.AsArray().Select(id => id!.GetValue<string>()));
        Assert.Contains("não têm ligação com o terra", floating["message"]!.GetValue<string>());
        Assert.Equal("blocked", Solve(dispatcher)["status"]!.GetValue<string>());
    }

    [Fact]
    public void An_older_file_with_a_net_named_0_opens_renamed_with_the_same_results()
    {
        var sample = File.ReadAllText(Path.Combine(RepoPaths.Root, "samples", "REF-1-solar-led", "project.labz.json"));
        Assert.Contains("\"id\": \"N_GND\"", sample, StringComparison.Ordinal);
        var folder = Directory.CreateTempSubdirectory("labz-ground-");
        try
        {
            var path = Path.Combine(folder.FullName, "antigo.labz.json");
            File.WriteAllText(path, sample.Replace("\"id\": \"N_GND\"", "\"id\": \"0\"", StringComparison.Ordinal));
            var dialogs = new ProjectFilesTests.FakeDialogs();
            dialogs.OpenPaths.Enqueue(path);
            var dispatcher = new BridgeDispatcher(new BridgeOptions { Dialogs = dialogs });

            BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("openProject", "{}"))), MessageTypes.StateChanged);

            var nets = dispatcher.Session.Project.Modules.Circuits.Nets.Select(net => net.Id).ToList();
            Assert.DoesNotContain("0", nets);
            Assert.Contains("N1", nets);
            var renamed = Solve(dispatcher);
            var reference = Solve(OpenRef1());
            Assert.Equal("ok", renamed["status"]!.GetValue<string>());
            Assert.Equal(reference["components"]!.ToJsonString(), renamed["components"]!.ToJsonString());
            Assert.Equal(reference["cards"]!.ToJsonString(), renamed["cards"]!.ToJsonString());
            Assert.Equal(reference["balance"]!.ToJsonString(), renamed["balance"]!.ToJsonString());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void An_older_file_with_a_net_named_0_and_no_terra_has_no_ground()
    {
        var document = BridgeDispatcher.LoadRef1();
        var circuit = document.Modules.Circuits;
        circuit.Nets.Single(net => net.Id == "N_GND").Id = "0";
        circuit.Components.RemoveAll(component => component.Id == "GND");
        circuit.Nets.ForEach(net => net.Connections.RemoveAll(pin => pin.ComponentId == "GND"));
        var dispatcher = new BridgeDispatcher();

        dispatcher.Session.Load(document, null);

        Assert.Contains(StateProblems(dispatcher), problem => problem.Code == ProblemCodes.MissingGround && problem.Blocking);
        Assert.Equal("blocked", Solve(dispatcher)["status"]!.GetValue<string>());
    }

    // PR15-P3-4: Novo used to open with the blocking "O circuito não tem terra" before anything was drawn.
    [Fact]
    public void A_new_blank_project_opens_without_a_ground_problem_until_a_part_is_added()
    {
        var dispatcher = new BridgeDispatcher();
        dispatcher.Handle(Command("newProject", "{}"));

        Assert.Empty(StateProblems(dispatcher));
        Assert.NotEqual("blocked", Solve(dispatcher)["status"]!.GetValue<string>());

        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 100, "y": 100 }"""));

        Assert.Contains(StateProblems(dispatcher), problem => problem.Code == ProblemCodes.MissingGround && problem.Blocking);
        Assert.Equal("blocked", Solve(dispatcher)["status"]!.GetValue<string>());
    }

    // PR16-P3-6: ngspice never runs a circuit without a ground; the simulation is blocked first.
    [Fact]
    [Trait("Category", "Spice")]
    public void Ref1_without_its_terra_or_its_ground_wire_is_blocked_and_ngspice_never_runs()
    {
        var noTerra = OpenRef1();
        noTerra.Handle(Command("deleteComponent", """{ "componentId": "GND" }"""));
        var noWire = OpenRef1();
        noWire.Handle(Command("deleteWire", $$"""{ "wireId": "{{GroundWire(noWire)}}" }"""));

        foreach (var dispatcher in new[] { noTerra, noWire })
        {
            var model = CircuitProjectMapper.Map(dispatcher.Session.Project).Model!;
            var outcome = new CircuitSimulator().Simulate(model, new SimulationRequest(SimulationAnalysis.Op, new Dictionary<string, string>()));

            Assert.Equal(SimulationStatus.Blocked, outcome.Status);
            Assert.Empty(outcome.Log);
            Assert.Contains(outcome.Problems, problem => problem.Blocking && problem.Code is ProblemCodes.MissingGround or ProblemCodes.FloatingNode);
        }
    }

    private static BridgeDispatcher OpenRef1()
    {
        var dispatcher = new BridgeDispatcher();
        BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }""", "web-0"))), MessageTypes.StateChanged);
        return dispatcher;
    }

    private static JsonNode Solve(BridgeDispatcher dispatcher) =>
        BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("requestSolve", "{}"))), MessageTypes.SolveResult)["payload"]!;

    private static IReadOnlyList<ProblemView> StateProblems(BridgeDispatcher dispatcher) => dispatcher.Session.FullState().Problems;

    /// <summary>The wire of REF-1's ground net that ends on the Terra's pin, next to BAT1.-.</summary>
    private static string GroundWire(BridgeDispatcher dispatcher)
    {
        var wires = dispatcher.Session.FullState().Wires.Where(wire => wire.NetId == "N_GND").ToList();
        var toTerra = wires.Where(wire => wire.From.ComponentId == "GND" || wire.To.ComponentId == "GND").ToList();
        var wire = toTerra.FirstOrDefault(wire => wire.From.ComponentId == "BAT1" || wire.To.ComponentId == "BAT1") ?? Assert.Single(toTerra);
        return wire.Id;
    }
}
