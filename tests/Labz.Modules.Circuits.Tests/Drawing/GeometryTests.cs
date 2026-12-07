using Labz.Core.Project;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Tests.Drawing;

public sealed class GeometryTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(9.99, 0)]
    [InlineData(10, 20)]
    [InlineData(-10, -20)]
    [InlineData(31, 40)]
    [InlineData(-29, -20)]
    public void Snap_rounds_to_the_20_px_grid(double value, double expected) =>
        Assert.Equal(expected, Geometry.Snap(value));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 90)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    [InlineData(44, 0)]
    [InlineData(46, 90)]
    [InlineData(double.NaN, 0)]
    public void Rotation_normalizes_to_quarter_turns(double degrees, int expected) =>
        Assert.Equal(expected, Geometry.NormalizeRotation(degrees));

    [Theory]
    [InlineData(0, 180, 40, 1, 0)]
    [InlineData(90, 100, 120, 0, 1)]
    [InlineData(180, 20, 40, -1, 0)]
    [InlineData(270, 100, -40, 0, -1)]
    public void A_two_pin_body_turns_clockwise_about_pin_1(int rotation, double x2, double y2, double exitX, double exitY)
    {
        var pins = Geometry.Pins(Component("R1", ComponentLibrary.Resistor, 100, 40, rotation));

        Assert.Equal(2, pins.Count);
        Assert.Equal(new DrawPoint(100, 40), pins[0].At);
        Assert.Equal(new DrawPoint(-exitX, -exitY), pins[0].Exit);
        Assert.Equal(new DrawPoint(x2, y2), pins[1].At);
        Assert.Equal(new DrawPoint(exitX, exitY), pins[1].Exit);
        Assert.Equal(["1", "2"], pins.Select(pin => pin.Pin));
    }

    [Fact]
    public void Ground_has_one_pin_that_leaves_upwards()
    {
        var pin = Assert.Single(Geometry.Pins(Component("GND1", ComponentLibrary.Ground, 40, 60, 0)));

        Assert.Equal("g", pin.Pin);
        Assert.Equal(new DrawPoint(40, 60), pin.At);
        Assert.Equal(new DrawPoint(0, -1), pin.Exit);
    }

    [Fact]
    public void Pins_use_the_library_names()
    {
        Assert.Equal(["A", "K"], Geometry.Pins(Component("D1", ComponentLibrary.Diode, 0, 0, 0)).Select(pin => pin.Pin));
        Assert.Equal(["+", "-"], Geometry.Pins(Component("V1", ComponentLibrary.DcVoltageSource, 0, 0, 0)).Select(pin => pin.Pin));
        Assert.Null(Geometry.Pin(Component("D1", ComponentLibrary.Diode, 0, 0, 0), "1"));
    }

    [Fact]
    public void Every_pin_of_every_type_lands_on_the_grid_at_every_rotation()
    {
        foreach (var definition in ComponentLibrary.All)
        {
            foreach (var rotation in new[] { 0, 90, 180, 270 })
            {
                var component = Component("X1", definition.Type, Geometry.Snap(133), Geometry.Snap(-71), rotation);
                Assert.All(Geometry.Pins(component), pin =>
                {
                    Assert.Equal(0, pin.At.X % Geometry.GridSize);
                    Assert.Equal(0, pin.At.Y % Geometry.GridSize);
                });
            }
        }
    }

    internal static ComponentDocument Component(string id, string type, double x, double y, double rotation) => new()
    {
        Id = id,
        Type = type,
        Pins = [.. ComponentLibrary.Get(type).Pins],
        Layout = new LayoutDocument { X = x, Y = y, Rotation = rotation },
    };
}
