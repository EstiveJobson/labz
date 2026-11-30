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
        error.Payload.Message.Should().NotContain("(Parameter");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Unknown_component_and_pin_use_bridge_text()
    {
        var session = BridgeAssert.PlaySpk2();
        var move = session.Handle(
            """{"v":1,"type":"moveComponent","id":"bad-move","payload":{"componentId":"R9","x":40,"y":40}}""");
        var moveError = BridgeAssert.Read<ErrorPayload>(move.Single());
        moveError.ReplyTo.Should().Be("bad-move");
        moveError.Payload.Message.Should().Be("O componente \"R9\" não existe.");
        moveError.Payload.Message.Should().NotContain("(Parameter").And.NotContain("?");

        var pin = session.Handle(
            """{"v":1,"type":"connectPins","id":"bad-pin","payload":{"from":{"componentId":"R1","pin":"9"},"to":{"componentId":"R2","pin":"1"}}}""");
        var pinError = BridgeAssert.Read<ErrorPayload>(pin.Single());
        pinError.ReplyTo.Should().Be("bad-pin");
        pinError.Payload.Message.Should().Be("O componente \"R1\" não tem o pino \"9\".");
        pinError.Payload.Message.Should().NotContain("(Parameter");
    }

    [Fact]
    public void Move_and_connect_replies_carry_replyTo()
    {
        var session = BridgeAssert.PlaySpk2();
        var moved = session.Handle(
            """{"v":1,"type":"moveComponent","id":"move-ok","payload":{"componentId":"R1","x":120,"y":100}}""");
        var patch = BridgeAssert.Read<StatePatchPayload>(moved.Single());
        patch.ReplyTo.Should().Be("move-ok");
        patch.Payload.Components.Should().ContainSingle(component => component.Id == "R1");

        var wired = session.Handle(
            """{"v":1,"type":"connectPins","id":"wire-ok","payload":{"from":{"componentId":"R1","pin":"1"},"to":{"componentId":"R2","pin":"2"}}}""");
        BridgeAssert.Read<StatePatchPayload>(wired.Single()).ReplyTo.Should().Be("wire-ok");
    }

    [Fact]
    public void Unexpected_failure_after_a_mutation_restores_the_snapshot()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        session.Handle("""{"v":1,"type":"addComponent","id":"a","payload":{"componentType":"resistor","x":0,"y":0}}""");
        session.Schematic.State.Components[0].X = double.NaN;
        var beforeCount = session.Schematic.State.Components.Count;
        var beforeHistory = session.Schematic.State.History.Count;

        var events = session.Handle(
            """{"v":1,"type":"addComponent","id":"again","payload":{"componentType":"resistor","x":40,"y":0}}""");
        var error = BridgeAssert.Read<ErrorPayload>(events.Single());
        error.ReplyTo.Should().Be("again");
        error.Payload.Code.Should().Be(BridgeKinds.InvalidAction);
        error.Payload.Message.Should().Be(EditorSession.ActionFailedMessage);
        error.Payload.Message.Should().NotContain("(Parameter");
        session.Schematic.State.Components.Should().HaveCount(beforeCount);
        session.Schematic.State.Components.Should().NotContain(component => component.Id == "R2");
        session.Schematic.State.History.Should().HaveCount(beforeHistory);
        session.Schematic.UndoDepth.Should().Be(1);
        session.Schematic.Undo().Should().BeTrue();
        session.Schematic.State.Components.Should().BeEmpty();
    }

    [Fact]
    public void Solver_exception_is_replied_without_changing_the_model()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        session.Handle("""{"v":1,"type":"addComponent","id":"r","payload":{"componentType":"resistor","x":0,"y":0}}""");
        session.Handle("""{"v":1,"type":"addComponent","id":"v","payload":{"componentType":"dc_voltage_source","x":40,"y":0}}""");
        session.Handle("""{"v":1,"type":"addComponent","id":"g","payload":{"componentType":"ground","x":80,"y":0}}""");
        session.Schematic.TrySetParam("R1", "resistance", "1e-300 Ω", out var paramError).Should().BeTrue(paramError);
        session.Handle("""{"v":1,"type":"connectPins","id":"w1","payload":{"from":{"componentId":"V1","pin":"-"},"to":{"componentId":"GND1","pin":"g"}}}""");
        session.Handle("""{"v":1,"type":"connectPins","id":"w2","payload":{"from":{"componentId":"V1","pin":"+"},"to":{"componentId":"R1","pin":"1"}}}""");
        session.Handle("""{"v":1,"type":"connectPins","id":"w3","payload":{"from":{"componentId":"R1","pin":"2"},"to":{"componentId":"GND1","pin":"g"}}}""");
        var before = session.Capture();

        var events = session.Handle("""{"v":1,"type":"requestSolve","id":"solve-singular","payload":{}}""");
        events.Should().HaveCount(2);
        BridgeAssert.Read<StateChangedPayload>(events[0]).ReplyTo.Should().Be("solve-singular");
        var error = BridgeAssert.Read<ErrorPayload>(events[1]);
        error.ReplyTo.Should().Be("solve-singular");
        error.Payload.Code.Should().Be(BridgeKinds.InvalidAction);
        error.Payload.Message.Should().Contain("singular");
        error.Payload.Message.Should().NotContain("(Parameter");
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
        error.Payload.Message.Should().Be(state.Payload.Problems[0].Message);
        error.Payload.Message.Should().NotContain("(Parameter");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Diagnostics_run_before_the_solver()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        session.Handle("""{"v":1,"type":"addComponent","id":"r","payload":{"componentType":"resistor","x":0,"y":0}}""");
        var before = session.Capture();
        var events = session.Handle("""{"v":1,"type":"requestSolve","id":"solve-open","payload":{}}""");

        events.Should().HaveCount(2);
        var state = BridgeAssert.Read<StateChangedPayload>(events[0]);
        state.ReplyTo.Should().Be("solve-open");
        var error = BridgeAssert.Read<ErrorPayload>(events[1]);
        error.ReplyTo.Should().Be("solve-open");
        error.Payload.Message.Should().Be(state.Payload.Problems[0].Message);
        error.Payload.Message.Should().Contain("pino");
        error.Payload.Message.Should().NotContain("(Parameter");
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
        sample.Should().Be(
            written,
            "a fresh save matches the committed REF-1 file once the final newline is trimmed");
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
