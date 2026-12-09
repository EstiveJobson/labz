using System.Globalization;

namespace Labz.Core.Units;

/// <summary>
/// Formats a quantity with an engineering prefix and a pt-BR decimal comma. Default is four significant digits.
/// Trailing zeros after the comma are stripped, so 1500 Ω is "1,5 kΩ".
/// Non-finite values and subnormals are written as words or scientific notation, never as "NaN".
/// </summary>
public static class QuantityFormatter
{
    public const int DefaultSignificantDigits = 4;

    // A bare (unitless) value switches to scientific notation outside the range the prefixes cover.
    private const double ScientificAbove = 1e15;
    private const double ScientificBelow = 1e-12;

    public static string Format(Quantity quantity, int significantDigits = DefaultSignificantDigits)
    {
        if (significantDigits < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(significantDigits), Strings.SignificantDigits());
        }

        if (!KnownUnits.TryGetCanonical(quantity.Dimension, out var unit))
        {
            return FormatBare(quantity.Value, significantDigits);
        }

        return FormatScaled(unit.FromSi(quantity.Value), unit.Display, significantDigits);
    }

    /// <summary>
    /// Formats <paramref name="quantity"/> in <paramref name="unit"/> instead of the canonical unit of the dimension.
    /// Energy results are stored in hours, days, or Wh/day, and those symbols must stay on screen.
    /// </summary>
    public static string Format(Quantity quantity, Unit unit, int significantDigits = DefaultSignificantDigits)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (significantDigits < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(significantDigits), Strings.SignificantDigits());
        }

        if (unit.Dimension != quantity.Dimension)
        {
            throw new DimensionMismatchException(quantity.Dimension, unit.Dimension);
        }

        if (unit.NoPrefix)
        {
            var number = FormatBare(unit.FromSi(quantity.Value), significantDigits);
            return unit.Display == "°" ? number + unit.Display : $"{number} {unit.Display}";
        }

        return FormatScaled(unit.FromSi(quantity.Value), unit.Display, significantDigits);
    }

    /// <summary>A plain number with a pt-BR comma and no prefix, such as 59.84 shown as "59,84".</summary>
    public static string FormatNumber(double value, int significantDigits = DefaultSignificantDigits)
    {
        if (significantDigits < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(significantDigits), Strings.SignificantDigits());
        }

        return FormatBare(value, significantDigits);
    }

    /// <summary>A ratio as a percentage with a pt-BR comma, such as 0,2368 shown as "23,68 %".</summary>
    public static string FormatPercent(double ratio, int significantDigits = DefaultSignificantDigits)
    {
        if (significantDigits < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(significantDigits), Strings.SignificantDigits());
        }

        return FormatBare(ratio * 100, significantDigits) + " %";
    }

    private static string FormatBare(double value, int significantDigits)
    {
        if (double.IsNaN(value))
        {
            return Strings.NotANumber();
        }

        if (double.IsPositiveInfinity(value))
        {
            return Strings.Infinity();
        }

        if (double.IsNegativeInfinity(value))
        {
            return "-" + Strings.Infinity();
        }

        if (value == 0)
        {
            return "0";
        }

        // Outside the T..p prefix range a bare value uses the same scientific notation as a quantity.
        // The range is judged on the rounded value, as Format does: 999,95e12 rounds to 1,000E+15.
        var sign = value < 0 ? "-" : string.Empty;
        var absolute = Math.Abs(value);
        var rounded = RoundSignificant(absolute, significantDigits);
        if (!double.IsFinite(rounded) || rounded >= ScientificAbove || rounded < ScientificBelow)
        {
            return sign + Scientific(absolute, significantDigits);
        }

        // PR15-P3-1: no exponent inside the range. The fraction keeps N significant digits and the
        // whole part keeps every digit, so 12345 reads "12345" and 0,0000012345 reads "0,000001235".
        var decimals = DecimalPlaces(rounded, significantDigits);
        return sign + TrimTrailingZeros(Math.Round(absolute, decimals, MidpointRounding.AwayFromZero)
            .ToString("F" + decimals, CultureInfo.InvariantCulture).Replace('.', ','));
    }

    private static string FormatScaled(double valueInUnit, string symbol, int significantDigits)
    {
        if (double.IsNaN(valueInUnit))
        {
            return Join(Strings.NotANumber(), string.Empty, symbol);
        }

        if (double.IsInfinity(valueInUnit))
        {
            var word = valueInUnit < 0 ? "-" + Strings.Infinity() : Strings.Infinity();
            return Join(word, string.Empty, symbol);
        }

        if (valueInUnit == 0)
        {
            return Join("0", string.Empty, symbol);
        }

        var sign = valueInUnit < 0 ? "-" : string.Empty;
        var absolute = Math.Abs(valueInUnit);
        if (absolute < 1e-280 || absolute > 1e280 || !TryExponent(absolute, out _))
        {
            return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
        }

        var exponent = ExponentOf(absolute);
        var engineering = (int)Math.Floor(exponent / 3.0) * 3;
        if (engineering > 12)
        {
            engineering = 12;
        }
        else if (engineering < -12)
        {
            engineering = -12;
        }

        double rounded = 0;
        for (var guard = 0; guard < 6; guard++)
        {
            var scaled = absolute / Math.Pow(10, engineering);
            if (!double.IsFinite(scaled) || scaled == 0)
            {
                return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
            }

            rounded = RoundSignificant(scaled, significantDigits);
            if (!double.IsFinite(rounded))
            {
                return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
            }

            if (rounded >= 1000)
            {
                if (engineering >= 12)
                {
                    // Above the T prefix (D1): scientific notation instead of a long mantissa.
                    return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
                }

                engineering += 3;
                continue;
            }

            if (rounded is > 0 and < 1)
            {
                if (engineering <= -12)
                {
                    // Below the p prefix: scientific notation instead of leading zeros.
                    return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
                }

                engineering -= 3;
                continue;
            }

            var decimals = DecimalPlaces(rounded, significantDigits);
            var digits = TrimTrailingZeros(rounded.ToString("F" + decimals, CultureInfo.InvariantCulture).Replace('.', ','));
            if (digits.Contains("NaN", StringComparison.OrdinalIgnoreCase))
            {
                return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
            }

            return Join(sign + digits, Prefix(engineering), symbol);
        }

        return Join(sign + Scientific(absolute, significantDigits), string.Empty, symbol);
    }

    /// <summary>
    /// Scientific notation with a pt-BR decimal comma and an unpadded exponent: 1e30 is "1,000E+30".
    /// </summary>
    private static string Scientific(double absolute, int significantDigits)
    {
        var text = absolute.ToString("E" + Math.Max(0, significantDigits - 1), CultureInfo.InvariantCulture);
        var mark = text.IndexOf('E', StringComparison.Ordinal);
        var mantissa = text[..mark].Replace('.', ',');
        var exponentSign = text[mark + 1];
        var exponentDigits = text[(mark + 2)..].TrimStart('0');
        return $"{mantissa}E{exponentSign}{(exponentDigits.Length == 0 ? "0" : exponentDigits)}";
    }

    private static string TrimTrailingZeros(string digits)
    {
        var comma = digits.IndexOf(',');
        if (comma < 0)
        {
            return digits;
        }

        var end = digits.Length;
        while (end > comma + 1 && digits[end - 1] == '0')
        {
            end--;
        }

        if (end == comma + 1)
        {
            end--;
        }

        return digits[..end];
    }

    private static string Join(string number, string prefix, string symbol)
    {
        if (prefix.Length == 0 && symbol.Length == 0)
        {
            return number;
        }

        return symbol.Length == 0 ? $"{number} {prefix}" : $"{number} {prefix}{symbol}";
    }

    private static int DecimalPlaces(double rounded, int significantDigits)
    {
        if (rounded <= 0 || !double.IsFinite(rounded))
        {
            return 0;
        }

        var places = significantDigits - 1 - ExponentOf(rounded);
        return places < 0 ? 0 : places;
    }

    private static double RoundSignificant(double value, int significantDigits)
    {
        if (value == 0 || !TryExponent(value, out var exponent))
        {
            return value;
        }

        var scale = Math.Pow(10, significantDigits - 1 - exponent);
        if (!double.IsFinite(scale) || scale == 0)
        {
            return value;
        }

        var scaled = value * scale;
        if (!double.IsFinite(scaled))
        {
            return value;
        }

        return Math.Round(scaled, MidpointRounding.AwayFromZero) / scale;
    }

    private static int ExponentOf(double value)
    {
        if (!TryExponent(value, out var exponent))
        {
            return 0;
        }

        var boundary = Math.Pow(10, exponent);
        if (!double.IsFinite(boundary) || boundary == 0)
        {
            return exponent;
        }

        if (value < boundary)
        {
            exponent--;
        }
        else if (value >= boundary * 10)
        {
            exponent++;
        }

        return exponent;
    }

    private static bool TryExponent(double value, out int exponent)
    {
        exponent = 0;
        if (!(value > 0) || double.IsInfinity(value))
        {
            return false;
        }

        var log = Math.Log10(value);
        if (!double.IsFinite(log))
        {
            return false;
        }

        exponent = (int)Math.Floor(log);
        return true;
    }

    private static string Prefix(int engineeringExponent) => engineeringExponent switch
    {
        -15 => "f",
        -12 => "p",
        -9 => "n",
        -6 => "\u00B5",
        -3 => "m",
        0 => string.Empty,
        3 => "k",
        6 => "M",
        9 => "G",
        12 => "T",
        _ => "e" + engineeringExponent.ToString(CultureInfo.InvariantCulture),
    };
}
