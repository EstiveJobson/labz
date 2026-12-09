using System.Text.Json.Nodes;
using Labz.Core.Project;
using Labz.Modules.Circuits;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

// PR15-P3-13 (UI-2): REF-1 built by hand through the bridge, part by part and wire by wire as the editor
// would send it, gives the sample's results in scenarios A, B and C.
public sealed class Ref1ByHandTests
{
    private int _next = 10;

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    public void Ref1_built_by_hand_gives_the_sample_results(string scenario)
    {
        var sample = BridgeDispatcher.LoadRef1();
        var dispatcher = new BridgeDispatcher();
        var ids = Build(dispatcher, sample.Modules.Circuits);
        var (s1, s2) = Ref1Scenarios.StatesOf(scenario)!.Value;
        SetState(sample, "S1", s1);
        SetState(sample, "S2", s2);
        Send(dispatcher, "setParam", new JsonObject { ["componentId"] = ids["S1"], ["name"] = "state", ["text"] = s1 });
        Send(dispatcher, "setParam", new JsonObject { ["componentId"] = ids["S2"], ["name"] = "state", ["text"] = s2 });

        var expected = new CircuitsModule().Calculate(sample);
        var actual = new CircuitsModule().Calculate(dispatcher.Session.Project);

        Assert.True(expected.Succeeded);
        Assert.True(actual.Succeeded);
        var compared = 0;
        foreach (var result in expected.Results.All)
        {
            var dot = result.ResultId.IndexOf('.', StringComparison.Ordinal);
            if (dot < 0 || !ids.TryGetValue(result.ResultId[..dot], out var id))
            {
                continue;
            }

            var mine = actual.Results.Get(id + result.ResultId[dot..]);
            Assert.Equal(result.Value, mine.Value, 9);
            compared++;
        }

        Assert.True(compared > 50, $"Only {compared} results were compared.");
    }

    /// <summary>Adds every part with its parameters, then joins each net pin by pin; returns sample id → new id.</summary>
    private Dictionary<string, string> Build(BridgeDispatcher dispatcher, CircuitDocument circuit)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in circuit.Components)
        {
            var patch = Send(dispatcher, "addComponent", new JsonObject { ["componentType"] = part.Type, ["x"] = part.Layout.X, ["y"] = part.Layout.Y });
            ids[part.Id] = patch!["payload"]!["components"]![0]!["id"]!.GetValue<string>();
            foreach (var (name, value) in part.Params)
            {
                Send(dispatcher, "setParam", new JsonObject { ["componentId"] = ids[part.Id], ["name"] = name, ["text"] = value });
            }
        }

        foreach (var net in circuit.Nets)
        {
            var first = net.Connections[0];
            foreach (var other in net.Connections.Skip(1))
            {
                Send(dispatcher, "connectPins", new JsonObject
                {
                    ["from"] = new JsonObject { ["componentId"] = ids[first.ComponentId], ["pin"] = first.Pin },
                    ["to"] = new JsonObject { ["componentId"] = ids[other.ComponentId], ["pin"] = other.Pin },
                });
            }
        }

        foreach (var profile in circuit.UsageProfiles)
        {
            var target = ids.GetValueOrDefault(profile.Target, profile.Target);
            Send(dispatcher, "setUsage", new JsonObject { ["target"] = target, ["text"] = profile.HoursPerDay.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }

        Assert.Equal(circuit.Components.Count, dispatcher.Session.Editor.Circuit.Components.Count);
        Assert.Equal(circuit.Nets.Count, dispatcher.Session.Editor.Circuit.Nets.Count);
        return ids;
    }

    private JsonNode? Send(BridgeDispatcher dispatcher, string type, JsonObject payload)
    {
        var replies = dispatcher.Handle(Command(type, payload.ToJsonString(), $"web-{_next++}")).Select(reply => JsonNode.Parse(reply)!).ToList();
        Assert.DoesNotContain(replies, reply => reply["type"]!.GetValue<string>() == MessageTypes.Error);
        return replies.FirstOrDefault(reply => reply["type"]!.GetValue<string>() == MessageTypes.StatePatch);
    }

    private static void SetState(ProjectDocument project, string switchId, string state) =>
        project.Modules.Circuits.Components.Single(component => component.Id == switchId).Params["state"] = state;
}
