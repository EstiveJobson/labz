using System.Text.Json;
using FluentAssertions;
using Labz.Bridge;
using Labz.Core.Project;
using Labz.Modules.Circuits;

namespace Labz.Bridge.Tests;

public class EditorSessionTests
{
    [Fact]
    public void Spk2_sequence_updates_the_model_and_reports_drawing_geometry()
    {
        var session = BridgeAssert.PlaySpk2();
        var components = session.Schematic.State.Components;
        components.Select(component => component.Id).Should().Equal("R1", "R2", "V1");
        components.Select(component => component.Type).Should().Equal("resistor", "resistor", "dc_voltage_source");
        components.Select(component => (component.X, component.Y)).Should().Equal((100d, 100d), (300d, 100d), (100d, 260d));
        session.Schematic.State.Nets.Should().HaveCount(3);

        var state = session.StateChangedEvent("check");
        var payload = BridgeAssert.Read<StateChangedPayload>(state).Payload;
        payload.Components.Should().HaveCount(3);
        payload.Wires.Should().HaveCount(3);
        payload.Problems.Should().NotBeEmpty();
        BridgeAssert.MatchesDrawing(session, state);
    }

    [Theory]
    [InlineData("moveComponent", """{"componentId":"R9","x":40,"y":40}""")]
    [InlineData("connectPins", """{"from":{"componentId":"R1","pin":"9"},"to":{"componentId":"R2","pin":"1"}}""")]
    [InlineData("deleteWire", """{"wireId":"missing"}""")]
    [InlineData("deleteComponent", """{"componentId":"R9"}""")]
    public void Invalid_action_is_refused_and_the_state_stays(string type, string payload)
    {
        var session = BridgeAssert.PlaySpk2();
        var before = session.Capture();
        var events = session.Handle(
            $$"""{"v":1,"type":"{{type}}","id":"bad-action","payload":{{payload}}}""");

        events.Should().ContainSingle();
        var error = BridgeAssert.Read<ErrorPayload>(events[0]);
        error.ReplyTo.Should().Be("bad-action");
        error.Payload.Code.Should().Be(BridgeKinds.InvalidAction);
        AssertPortuguese(error.Payload.Message);
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Inbound_event_is_refused()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var before = session.Capture();
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("valid", "state-changed.json")));
        var error = BridgeAssert.Read<ErrorPayload>(events.Single());
        error.Payload.Code.Should().Be(BridgeKinds.InvalidAction);
        error.ReplyTo.Should().Be("evt-state");
        error.Payload.Message.Should().Contain("comandos");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Solve_without_a_ground_is_refused_and_the_model_stays()
    {
        var session = BridgeAssert.PlaySpk2();
        var before = session.Capture();
        var events = session.Handle("""{"v":1,"type":"requestSolve","id":"solve-bad","payload":{}}""");

        events.Should().HaveCount(2);
        var state = BridgeAssert.Read<StateChangedPayload>(events[0]);
        state.ReplyTo.Should().Be("solve-bad");
        state.Payload.Problems.Should().NotBeEmpty();
        var error = BridgeAssert.Read<ErrorPayload>(events[1]);
        error.ReplyTo.Should().Be("solve-bad");
        error.Payload.Code.Should().Be(BridgeKinds.InvalidAction);
        error.Payload.Message.Should().Contain("não");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Spk2_circuit_and_ref1_solve_match_the_engine_bit_for_bit()
    {
        var built = BridgeAssert.PlaySpk2();
        built.Handle("""{"v":1,"type":"addComponent","id":"gnd","payload":{"componentType":"ground","x":100,"y":400}}""");
        built.Handle("""{"v":1,"type":"connectPins","id":"gnd-wire","payload":{"from":{"componentId":"GND1","pin":"g"},"to":{"componentId":"V1","pin":"-"}}}""");
        AssertSolveMatches(built, "solve-spk2");

        var ref1 = EditorSession.FromDocument(Ref1Sample.Load(), new FixedClock());
        AssertSolveMatches(ref1, "solve-ref1");
    }

    [Fact]
    public void Commands_round_trip_through_the_project_file()
    {
        var clock = new FixedClock();
        var session = BridgeAssert.PlaySpk2();
        session.Handle("""{"v":1,"type":"addComponent","id":"gnd","payload":{"componentType":"ground","x":100,"y":400}}""");
        var before = BridgeAssert.Read<StateChangedPayload>(session.StateChangedEvent()).Payload;
        var folder = Path.Combine(Path.GetTempPath(), "labz-bridge-" + Guid.NewGuid().ToString("N"));
        session.Save(folder);
        var opened = EditorSession.Open(folder, clock);
        var after = BridgeAssert.Read<StateChangedPayload>(opened.StateChangedEvent()).Payload;
        after.Should().BeEquivalentTo(before);
        var first = File.ReadAllBytes(ProjectStore.ProjectPath(folder));
        var secondFolder = folder + "-again";
        opened.Save(secondFolder);
        File.ReadAllBytes(ProjectStore.ProjectPath(secondFolder)).Should().Equal(first);
    }

    [Fact]
    public void Ref1_opens_with_the_same_geometry_the_xaml_editor_uses()
    {
        var clock = new FixedClock();
        var session = EditorSession.FromDocument(Ref1Sample.Load(), clock);
        var state = session.StateChangedEvent();
        BridgeAssert.MatchesDrawing(session, state);

        var folder = Path.Combine(Path.GetTempPath(), "labz-ref1-" + Guid.NewGuid().ToString("N"));
        session.Save(folder);
        var opened = EditorSession.Open(folder, clock);
        var reloaded = opened.StateChangedEvent();
        BridgeAssert.Read<StateChangedPayload>(reloaded).Payload
            .Should()
            .BeEquivalentTo(BridgeAssert.Read<StateChangedPayload>(state).Payload);

        var saved = File.ReadAllBytes(ProjectStore.ProjectPath(folder));
        var again = folder + "-again";
        opened.Save(again);
        File.ReadAllBytes(ProjectStore.ProjectPath(again)).Should().Equal(saved);

        var samplePath = Path.Combine(RepoPaths.Root, "samples", "REF-1-solar-led", "project.labz.json");
        var sample = NormalizeNewlines(File.ReadAllText(samplePath));
        var written = NormalizeNewlines(File.ReadAllText(ProjectStore.ProjectPath(folder)));
        if (sample != written)
        {
            SameCircuit(Ref1Sample.Load(), opened.Schematic.ToDocument());
        }
    }

    private static void AssertSolveMatches(EditorSession session, string commandId)
    {
        var circuit = CircuitMapper.ToCircuit(session.Schematic.State);
        var direct = new DcSolver().Solve(circuit, CircuitMapper.ToEnergy(session.Schematic.State));
        var events = session.Handle(
            "{\"v\":1,\"type\":\"requestSolve\",\"id\":\"" + commandId + "\",\"payload\":{}}");
        events.Should().HaveCount(2);
        var state = BridgeAssert.Read<StateChangedPayload>(events[0]);
        state.ReplyTo.Should().Be(commandId);
        state.Payload.Problems.Should().BeEmpty();
        var solve = BridgeAssert.Read<SolveResultPayload>(events[1]);
        solve.ReplyTo.Should().Be(commandId);
        solve.Payload.Nodes.Should().NotBeEmpty();
        solve.Payload.Components.Should().NotBeEmpty();

        var scales = SolveProjection.Scales(direct);
        using var document = JsonDocument.Parse(events[1]);
        var seen = new List<string>();
        foreach (var group in new[] { "nodes", "components" })
        {
            foreach (var item in document.RootElement.GetProperty("payload").GetProperty(group).EnumerateArray())
            {
                var resultId = item.GetProperty("resultId").GetString();
                resultId.Should().NotBeNullOrWhiteSpace();
                seen.Add(resultId!);
                var engine = direct.Results.Get(resultId!);
                var raw = item.GetProperty("value").GetDouble();
                BitConverter.DoubleToInt64Bits(raw).Should().Be(BitConverter.DoubleToInt64Bits(engine.Value));
                item.GetProperty("unit").GetString().Should().Be(engine.Unit);
                var scale = scales.TryGetValue(engine.Unit, out var found) ? found : 0d;
                item.GetProperty("display").GetString()
                    .Should()
                    .Be(ResultText.Format(engine, session.SignificantDigits, scale));
            }
        }

        seen.Should().OnlyHaveUniqueItems();
        if (commandId == "solve-spk2")
        {
            var current = solve.Payload.Components.Single(item => item.ResultId == "R1.I");
            Math.Abs(current.Value).Should().BeApproximately(0.0025, 1e-9);
        }
    }

    private static void SameCircuit(ProjectDocument left, ProjectDocument right)
    {
        var leftCircuit = left.Modules.Circuits;
        var rightCircuit = right.Modules.Circuits;
        leftCircuit.Components.Should().HaveCount(rightCircuit.Components.Count);
        for (var index = 0; index < leftCircuit.Components.Count; index++)
        {
            var before = leftCircuit.Components[index];
            var after = rightCircuit.Components[index];
            after.Id.Should().Be(before.Id);
            after.Type.Should().Be(before.Type);
            after.Pins.Should().Equal(before.Pins);
            after.Params.Should().BeEquivalentTo(before.Params);
            after.Layout.X.Should().Be(before.Layout.X);
            after.Layout.Y.Should().Be(before.Layout.Y);
            after.Layout.Rotation.Should().Be(before.Layout.Rotation);
        }

        leftCircuit.Nets.Should().HaveCount(rightCircuit.Nets.Count);
        for (var index = 0; index < leftCircuit.Nets.Count; index++)
        {
            rightCircuit.Nets[index].Id.Should().Be(leftCircuit.Nets[index].Id);
            rightCircuit.Nets[index].Connections.Select(pin => (pin.ComponentId, pin.Pin))
                .Should()
                .Equal(leftCircuit.Nets[index].Connections.Select(pin => (pin.ComponentId, pin.Pin)));
        }
    }

    private static void AssertPortuguese(string message)
    {
        var portuguese = message.Contains('ã')
            || message.Contains('õ')
            || message.Contains("não", StringComparison.Ordinal)
            || message.Contains("componente", StringComparison.Ordinal)
            || message.Contains("fio", StringComparison.Ordinal);
        portuguese.Should().BeTrue("expected a pt-BR message but got '{0}'", message);
    }

    private static string NormalizeNewlines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
