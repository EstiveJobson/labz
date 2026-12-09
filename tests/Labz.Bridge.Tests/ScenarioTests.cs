using System.Text.Json.Nodes;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

// PR15-P3-11: a scenario sets S1 and S2 in one undo step, and only REF-1 has scenarios.
public sealed class ScenarioTests
{
    [Fact]
    public void The_scenario_project_id_is_the_embedded_ref1_id()
    {
        Assert.Equal(Ref1Scenarios.ProjectId, BridgeDispatcher.LoadRef1().Id);
    }

    [Fact]
    public void One_undo_restores_both_switches_after_a_scenario()
    {
        var dispatcher = OpenRef1();
        Assert.True(dispatcher.Session.FullState().Document.Scenarios);
        Assert.Equal(("open", "closed"), Switches(dispatcher));

        var patch = Reply(dispatcher, Command("setScenario", """{ "scenario": "B" }""", "web-2"), MessageTypes.StatePatch);

        Assert.Equal(("closed", "open"), Switches(dispatcher));
        Assert.True(patch["payload"]!["history"]!["canUndo"]!.GetValue<bool>());
        Reply(dispatcher, Command("undo", "{}", "web-3"), MessageTypes.StateChanged);
        Assert.Equal(("open", "closed"), Switches(dispatcher));
        Assert.False(dispatcher.Session.FullState().History.CanUndo);
    }

    [Fact]
    public void Choosing_the_current_scenario_adds_no_undo_step()
    {
        var dispatcher = OpenRef1();

        Reply(dispatcher, Command("setScenario", """{ "scenario": "A" }""", "web-2"), MessageTypes.StatePatch);

        Assert.False(dispatcher.Session.FullState().History.CanUndo);
    }

    [Fact]
    public void Another_circuit_with_switches_s1_and_s2_has_no_scenarios()
    {
        var dispatcher = new BridgeDispatcher();
        Reply(dispatcher, Command("newProject", "{}", "web-0"), MessageTypes.StateChanged);
        Reply(dispatcher, Command("addComponent", """{ "componentType": "switch", "x": 100, "y": 100 }""", "web-1"), MessageTypes.StatePatch);
        Reply(dispatcher, Command("addComponent", """{ "componentType": "switch", "x": 200, "y": 100 }""", "web-2"), MessageTypes.StatePatch);
        Assert.Equal(["S1", "S2"], dispatcher.Session.Editor.Circuit.Components.Select(component => component.Id));

        Assert.Null(dispatcher.Session.FullState().Document.Scenarios);
        var before = Switches(dispatcher);
        var error = Reply(dispatcher, Command("setScenario", """{ "scenario": "B" }""", "web-3"), MessageTypes.Error);
        Assert.Equal(Strings.ScenarioUnavailable, error["payload"]!["message"]!.GetValue<string>());
        Assert.Equal(before, Switches(dispatcher));
    }

    [Fact]
    public void Ref1_without_s2_drops_its_scenarios()
    {
        var dispatcher = OpenRef1();

        var patch = Reply(dispatcher, Command("deleteComponent", """{ "componentId": "S2" }""", "web-2"), MessageTypes.StatePatch);

        Assert.Null(patch["payload"]!["document"]!["scenarios"]);
        Assert.Null(dispatcher.Session.FullState().Document.Scenarios);
    }

    private static BridgeDispatcher OpenRef1()
    {
        var dispatcher = new BridgeDispatcher();
        Reply(dispatcher, Command("openProject", """{ "example": "REF-1" }""", "web-0"), MessageTypes.StateChanged);
        return dispatcher;
    }

    private static (string?, string?) Switches(BridgeDispatcher dispatcher)
    {
        var components = dispatcher.Session.Editor.Circuit.Components;
        return (State("S1"), State("S2"));

        string? State(string id) => components.SingleOrDefault(component => component.Id == id)?.Params.GetValueOrDefault("state");
    }

    private static JsonNode Reply(BridgeDispatcher dispatcher, string command, string type) =>
        BridgeAssert.Event(Assert.Single(dispatcher.Handle(command)), type);
}
