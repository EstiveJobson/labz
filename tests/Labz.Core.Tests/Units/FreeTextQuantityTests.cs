using Labz.Core.Units;

namespace Labz.Core.Tests.Units;

// Free-text quantities, as an assistant reply writes them. The number check of AI-6 relies on these.
public class FreeTextQuantityTests
{
    [Theory]
    [InlineData("19,87 mA", "Current", 0.01987)]
    [InlineData("0,198675 A", "Current", 0.198675)]
    [InlineData("0.198 A", "Current", 0.198)]
    [InlineData("12 V", "Voltage", 12)]
    [InlineData("12,097403V", "Voltage", 12.097403)]
    [InlineData("150 Ω", "Resistance", 150)]
    [InlineData("4,7 kΩ", "Resistance", 4700)]
    [InlineData("59,21 mW", "Power", 0.05921)]
    [InlineData("17,6 h", "Time", 17.6 * 3600)]
    [InlineData("2,936 dias", "Time", 2.936 * 86400)]
    [InlineData("30 min", "Time", 1800)]
    [InlineData("14,3 Wh/dia", "EnergyPerDay", 14.3 * 3600)]
    [InlineData("7 Ah", "Charge", 7 * 3600)]
    [InlineData("100 nF", "Capacitance", 1e-7)]
    [InlineData("1,59 kHz", "Frequency", 1590)]
    [InlineData("−3,01 dB", "None", -3.01)]
    [InlineData("-45°", "None", -45)]
    [InlineData("23,7 %", "None", 0.237)]
    public void Reads_the_dimension_from_the_unit(string text, string dimension, double si)
    {
        Assert.True(QuantityParser.TryParseWithUnit(text, out var quantity, out _));
        Assert.Equal(DimensionNamed(dimension), quantity.Dimension);
        Assert.Equal(si, quantity.Value, Math.Abs(si) * 1e-12);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("12 LEDs")]
    [InlineData("R1")]
    [InlineData("1.000 V")]
    [InlineData("1e400 V")]
    [InlineData("3 mh")]
    [InlineData("2 kh")]
    public void Gives_false_instead_of_throwing(string text)
    {
        Assert.False(QuantityParser.TryParseWithUnit(text, out _, out _));
    }

    [Fact]
    public void A_lone_h_is_the_hour_and_a_capital_h_the_henry()
    {
        Assert.True(QuantityParser.TryParseWithUnit("2 h", out var hours, out _));
        Assert.Equal(Dimension.Time, hours.Dimension);
        Assert.True(QuantityParser.TryParseWithUnit("10 mH", out var henry, out _));
        Assert.Equal(Dimension.Inductance, henry.Dimension);
        Assert.Equal(0.01, henry.Value, 1e-15);
    }

    private static Dimension DimensionNamed(string name) => name switch
    {
        "Current" => Dimension.Current,
        "Voltage" => Dimension.Voltage,
        "Resistance" => Dimension.Resistance,
        "Power" => Dimension.Power,
        "Time" => Dimension.Time,
        "EnergyPerDay" => Dimension.EnergyPerDay,
        "Charge" => Dimension.Charge,
        "Capacitance" => Dimension.Capacitance,
        "Frequency" => Dimension.Frequency,
        "None" => Dimension.None,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
