using System.Text.Json;
using FluentAssertions;
using Labz.Bridge;
using Labz.Core.Drawing;
using Labz.Modules.Circuits;

namespace Labz.Bridge.Tests;

internal sealed class FixedClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
}

internal static class RepoPaths
{
    public static string Root { get; } = Find();

    public static string Fixture(params string[] parts) =>
        Path.Combine(new[] { Root, "schemas", "fixtures", "bridge" }.Concat(parts).ToArray());

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Labz.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find Labz.sln.");
    }
}

internal static class BridgeAssert
{
    public static BridgeEnvelope<T> Read<T>(string json)
    {
        BridgeSchema.IsValid(json).Should().BeTrue(json);
        var envelope = JsonSerializer.Deserialize<BridgeEnvelope<T>>(json, BridgeJson.Options);
        envelope.Should().NotBeNull();
        envelope!.Payload.Should().NotBeNull();
        return envelope;
    }

    public static IReadOnlyList<string> Spk2Commands()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(RepoPaths.Fixture("sequences", "spk-2.json")));
        return document.RootElement.EnumerateArray().Select(item => item.GetRawText()).ToArray();
    }

    public static EditorSession PlaySpk2()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        foreach (var command in Spk2Commands())
        {
            var events = session.Handle(command);
            events.Should().ContainSingle();
            Read<StateChangedPayload>(events[0]);
        }

        return session;
    }

    public static void MatchesDrawing(EditorSession session, string stateJson)
    {
        var payload = Read<StateChangedPayload>(stateJson).Payload;
        var scene = SceneBuilder.Build(session.Schematic.State, null, null);
        payload.Components.Should().HaveCount(session.Schematic.State.Components.Count);
        payload.Components.Should().HaveCount(scene.Symbols.Count);

        foreach (var component in payload.Components)
        {
            var model = session.Schematic.State.Find(component.Id);
            model.Should().NotBeNull();
            component.Type.Should().Be(model!.Type);
            component.X.Should().Be(model.X);
            component.Y.Should().Be(model.Y);
            component.Rotation.Should().Be(model.Rotation);
            component.Label.Should().Be(model.Id);
            var symbol = scene.Symbols.Single(item => item.Id == component.Id);
            component.X.Should().Be(symbol.Center.X);
            component.Y.Should().Be(symbol.Center.Y);
            component.Pins.Select(pin => (pin.Name, pin.X, pin.Y))
                .Should()
                .Equal(symbol.Pins.Select(pin => (pin.Name, pin.Position.X, pin.Position.Y)));
            foreach (var parameter in component.Params)
            {
                model.Params[parameter.Name].Should().Be(parameter.Display);
            }
        }

        var wireIds = payload.Wires.Select(wire => wire.Id).ToArray();
        wireIds.Distinct(StringComparer.Ordinal).Should().HaveCount(wireIds.Length);
        scene.Wires.Should().HaveCount(payload.Wires.Count);
        foreach (var wire in payload.Wires)
        {
            var sceneWire = scene.Wires.Single(item => StateProjection.WireId(item) == wire.Id);
            wire.NetId.Should().Be(sceneWire.NetId);
            wire.Points.Select(point => (point.X, point.Y))
                .Should()
                .Equal(sceneWire.Points.Select(point => (point.X, point.Y)));
        }
    }
}
