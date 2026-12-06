using Labz.Core.Units;

namespace Labz.Core.Tests.Units;

public class QuantityTests
{
    // CORE-1: the five parse cases of old SPEC §11, with their SI values.
    [Theory]
    [InlineData("4,7 kΩ", "Resistance", 4700)]
    [InlineData("4.7k", "Resistance", 4700)]
    [InlineData("100 nF", "Capacitance", 1e-7)]
    [InlineData("20 mA", "Current", 0.02)]
    [InlineData("1 MΩ", "Resistance", 1e6)]
    public void Core1_parses_the_spec_examples(string text, string dimension, double si)
    {
        var expected = DimensionNamed(dimension);
        var quantity = QuantityParser.Parse(text, expected);
        Assert.Equal(expected, quantity.Dimension);
        Assert.Equal(si, quantity.Value, si * 1e-12);
    }

    [Theory]
    [InlineData("1 TΩ", 1e12)]
    [InlineData("1 mΩ", 0.001)]
    [InlineData("10 Ohm", 10)]
    [InlineData("10 ohm", 10)]
    [InlineData("2,2 kOhm", 2200)]
    [InlineData("4K7", 4700)]
    [InlineData("2R5", 2.5)]
    [InlineData("−5 Ω", -5)]
    public void Parses_other_resistance_forms(string text, double ohms)
    {
        Assert.Equal(ohms, QuantityParser.Parse(text, Dimension.Resistance).Value, Math.Abs(ohms) * 1e-12);
    }

    [Theory]
    [InlineData("1 uF", 1e-6)]
    [InlineData("1 µF", 1e-6)]
    [InlineData("1 μF", 1e-6)]
    [InlineData("4n7", 4.7e-9)]
    [InlineData("3,3 pF", 3.3e-12)]
    public void Parses_capacitance_prefixes(string text, double farads)
    {
        Assert.Equal(farads, QuantityParser.Parse(text, Dimension.Capacitance).Value, farads * 1e-12);
    }

    [Fact]
    public void Prefixes_go_up_to_tera()
    {
        Assert.Equal(1e9, QuantityParser.Parse("1 GW", Dimension.Power).Value, 1e-3);
        Assert.Equal(2e12, QuantityParser.Parse("2 TΩ", Dimension.Resistance).Value, 1);
    }

    // CORE-2: different dimensions do not add; V/Ω is A and V×A is W.
    [Fact]
    public void Core2_adding_different_dimensions_throws_a_typed_pt_BR_error()
    {
        var volts = Quantity.Of(12, KnownUnits.Volt);
        var amperes = Quantity.Of(1, KnownUnits.Ampere);

        var add = Assert.Throws<DimensionMismatchException>(() => volts + amperes);
        var subtract = Assert.Throws<DimensionMismatchException>(() => volts - amperes);

        Assert.Equal("Não é possível somar ou subtrair V e A: as dimensões são diferentes.", add.Message);
        Assert.Equal(Dimension.Voltage, subtract.Left);
        Assert.Equal(Dimension.Current, subtract.Right);
    }

    [Fact]
    public void Core2_division_and_multiplication_combine_dimensions()
    {
        var current = Quantity.Of(10, KnownUnits.Volt) / Quantity.Of(5, KnownUnits.Ohm);
        Assert.Equal(Dimension.Current, current.Dimension);
        Assert.Equal(2, current.Value, 1e-12);

        var power = Quantity.Of(10, KnownUnits.Volt) * Quantity.Of(0.5, KnownUnits.Ampere);
        Assert.Equal(Dimension.Power, power.Dimension);
        Assert.Equal(5, power.Value, 1e-12);
    }

    [Fact]
    public void Dividing_by_zero_throws_in_pt_BR()
    {
        var error = Assert.Throws<DivideByZeroException>(() => Quantity.Of(1, KnownUnits.Volt) / Quantity.Of(0, KnownUnits.Ohm));
        Assert.Equal("Não é possível dividir uma grandeza por zero.", error.Message);
    }

    [Fact]
    public void Daily_energy_does_not_add_to_plain_energy()
    {
        Assert.Throws<DimensionMismatchException>(() =>
            Quantity.Of(1, KnownUnits.WattHour) + Quantity.Of(1, KnownUnits.WattHourPerDay));
    }

    // CORE-3: a sensible prefix and a pt-BR decimal comma.
    [Fact]
    public void Core3_formats_current_with_prefix_and_decimal_comma()
    {
        Assert.Equal("19,87 mA", QuantityFormatter.Format(new Quantity(0.0198675, Dimension.Current)));
    }

    [Theory]
    [InlineData(1500, "1,5 kΩ")]
    [InlineData(4700, "4,7 kΩ")]
    [InlineData(150, "150 Ω")]
    [InlineData(0.1, "100 mΩ")]
    [InlineData(1e12, "1 TΩ")]
    [InlineData(999.96, "1 kΩ")]
    public void Formats_resistance(double ohms, string text)
    {
        Assert.Equal(text, QuantityFormatter.Format(Quantity.Of(ohms, KnownUnits.Ohm)));
    }

    [Fact]
    public void Formats_in_a_chosen_unit_with_pt_BR_symbols()
    {
        Assert.Equal("14,3 Wh/dia", QuantityFormatter.Format(Quantity.Of(14.3046, KnownUnits.WattHourPerDay)));
        Assert.Equal("2,936 dias", QuantityFormatter.Format(Quantity.Of(2.936, KnownUnits.Day), KnownUnits.Day));
        Assert.Equal("17,62 h", QuantityFormatter.Format(Quantity.Of(17.617, KnownUnits.Hour), KnownUnits.Hour));
        Assert.Equal("20 mA", QuantityFormatter.Format(Quantity.Of(0.02, KnownUnits.Ampere), 2));
    }

    [Fact]
    public void Formatting_never_prints_NaN()
    {
        Assert.Equal("infinito Ω", QuantityFormatter.Format(new Quantity(double.PositiveInfinity, Dimension.Resistance)));
        Assert.Equal("indefinido Ω", QuantityFormatter.Format(new Quantity(double.NaN, Dimension.Resistance)));
        Assert.DoesNotContain("NaN", QuantityFormatter.Format(new Quantity(5e-324, Dimension.Resistance)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1500)]
    [InlineData(4700)]
    [InlineData(0.0198675)]
    [InlineData(1e-7)]
    [InlineData(12.345)]
    [InlineData(0.125)]
    public void Format_then_parse_round_trips_within_four_significant_digits(double value)
    {
        var quantity = new Quantity(value, Dimension.Resistance);
        var parsed = QuantityParser.Parse(QuantityFormatter.Format(quantity), Dimension.Resistance);
        Assert.True(Math.Abs(parsed.Value - value) / value < 5e-4);
    }

    [Theory]
    [InlineData("0,125 A", "Current", 0.125)]
    [InlineData("0.125 A", "Current", 0.125)]
    [InlineData("1,250 V", "Voltage", 1.25)]
    [InlineData("1,000 Ω", "Resistance", 1)]
    [InlineData("1.000e3", "Resistance", 1000)]
    public void Comma_is_decimal_and_plain_dots_are_decimal(string text, string dimension, double expected)
    {
        Assert.Equal(expected, QuantityParser.Parse(text, DimensionNamed(dimension)).Value, expected * 1e-12);
    }

    [Theory]
    [InlineData("1.000 Ω")]
    [InlineData("12.500")]
    [InlineData("1,000,000")]
    [InlineData("1,000.5")]
    public void Ambiguous_separators_are_rejected_in_pt_BR(string text)
    {
        var error = Assert.Throws<QuantityFormatException>(() => QuantityParser.Parse(text, Dimension.Resistance));
        Assert.Contains("Use vírgula para decimais", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("10 volts")]
    [InlineData("kΩ")]
    public void Invalid_text_is_rejected_in_pt_BR(string text)
    {
        var error = Assert.Throws<QuantityFormatException>(() => QuantityParser.Parse(text, Dimension.Resistance));
        Assert.StartsWith("Não foi possível ler a quantidade", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_unit_from_another_dimension_is_rejected()
    {
        var error = Assert.Throws<UnitMismatchException>(() => QuantityParser.Parse("4,7 kΩ", Dimension.Current));
        Assert.Equal("A unidade \"Ω\" não corresponde à dimensão esperada (A).", error.Message);
    }

    [Theory]
    [InlineData("1e400 Ω")]
    [InlineData("1.8e308")]
    public void Non_finite_values_are_rejected(string text)
    {
        var error = Assert.Throws<QuantityFormatException>(() => QuantityParser.Parse(text, Dimension.Resistance));
        Assert.Contains("não é um número finito", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Time_units_take_no_prefix_and_h_is_hour_only_for_time()
    {
        Assert.Equal(7200, QuantityParser.Parse("2 h", Dimension.Time).Value, 1e-9);
        Assert.Equal(2, QuantityParser.Parse("2 h", Dimension.Inductance).Value, 1e-12);
        Assert.Equal(86400 * 2, QuantityParser.Parse("2 dias", Dimension.Time).Value, 1e-6);
        Assert.Throws<QuantityFormatException>(() => QuantityParser.Parse("2 kmin", Dimension.Time));
    }

    private static Dimension DimensionNamed(string name) => name switch
    {
        "Resistance" => Dimension.Resistance,
        "Capacitance" => Dimension.Capacitance,
        "Current" => Dimension.Current,
        "Voltage" => Dimension.Voltage,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
