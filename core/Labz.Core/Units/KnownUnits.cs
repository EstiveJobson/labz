namespace Labz.Core.Units;

/// <summary>
/// Named units for the v0 set: V, A, Ω, W, F, H, s, Hz, Wh, Ah, and dimensionless.
/// Hour and day exist so energy formulas can take a time span; they are not display units.
/// </summary>
public static class KnownUnits
{
    public static Unit Volt { get; } = new("V", Dimension.Voltage, 1);

    public static Unit Ampere { get; } = new("A", Dimension.Current, 1);

    public static Unit Ohm { get; } = new("Ω", Dimension.Resistance, 1);

    public static Unit Watt { get; } = new("W", Dimension.Power, 1);

    public static Unit Farad { get; } = new("F", Dimension.Capacitance, 1);

    public static Unit Henry { get; } = new("H", Dimension.Inductance, 1);

    /// <summary>Siemens. The symbol is capital S; lowercase s remains the second.</summary>
    public static Unit Siemens { get; } = new("S", Dimension.Conductance, 1);

    public static Unit Second { get; } = new("s", Dimension.Time, 1);

    public static Unit Hertz { get; } = new("Hz", Dimension.Frequency, 1);

    /// <summary>1 Wh = 3600 J.</summary>
    public static Unit WattHour { get; } = new("Wh", Dimension.Energy, 3600);

    /// <summary>
    /// Watt-hours per day of a usage profile (P in watts times hours per day).
    /// The dimension is <see cref="Dimension.EnergyPerDay"/>, not <see cref="Dimension.Energy"/>.
    /// </summary>
    public static Unit WattHourPerDay { get; } = new("Wh/day", Dimension.EnergyPerDay, 3600, "Wh/dia");

    /// <summary>1 Ah = 3600 C.</summary>
    public static Unit AmpereHour { get; } = new("Ah", Dimension.Charge, 3600);

    public static Unit Hour { get; } = new("h", Dimension.Time, 3600);

    public static Unit Minute { get; } = new("min", Dimension.Time, 60);

    public static Unit Day { get; } = new("d", Dimension.Time, 86400, "dias");

    public static Unit Dimensionless { get; } = new("", Dimension.None, 1);

    /// <summary>Decibels of a voltage ratio (20·log10), used for AC gain. Never prefixed: "-3,01 dB".</summary>
    public static Unit Decibel { get; } = new("dB", Dimension.None, 1, NoPrefix: true);

    /// <summary>Degrees of phase. Never prefixed and written without a space: "-45°".</summary>
    public static Unit Degree { get; } = new("°", Dimension.None, 1, NoPrefix: true);

    private static readonly Unit[] CanonicalUnits =
    [
        Volt,
        Ampere,
        Ohm,
        Watt,
        Farad,
        Henry,
        Siemens,
        Second,
        Hertz,
        WattHour,
        WattHourPerDay,
        AmpereHour,
        Dimensionless,
    ];

    private static readonly Dictionary<string, Unit> Symbols = BuildSymbols();

    public static bool TryGetCanonical(Dimension dimension, out Unit unit)
    {
        foreach (var candidate in CanonicalUnits)
        {
            if (candidate.Dimension == dimension)
            {
                unit = candidate;
                return true;
            }
        }

        unit = Dimensionless;
        return false;
    }

    public static Unit Canonical(Dimension dimension)
    {
        if (TryGetCanonical(dimension, out var unit))
        {
            return unit;
        }

        throw new ArgumentException(Strings.NoNamedUnit(), nameof(dimension));
    }

    public static bool TryParseSymbol(string token, out Unit unit)
    {
        return Symbols.TryGetValue(token, out unit!);
    }

    public static string Describe(Dimension dimension)
    {
        return TryGetCanonical(dimension, out var unit) && unit.Symbol.Length > 0
            ? unit.Display
            : dimension.IsDimensionless ? Strings.Dimensionless() : dimension.ToString();
    }

    private static Dictionary<string, Unit> BuildSymbols()
    {
        var symbols = new Dictionary<string, Unit>(StringComparer.Ordinal);
        void Add(string symbol, Unit unit) => symbols[symbol] = unit;

        Add("V", Volt);
        Add("v", Volt);
        Add("A", Ampere);
        Add("a", Ampere);
        Add("Ω", Ohm);
        Add("ω", Ohm);
        Add("Ohm", Ohm);
        Add("ohm", Ohm);
        Add("OHM", Ohm);
        Add("W", Watt);
        Add("w", Watt);
        Add("F", Farad);
        Add("H", Henry);
        Add("h", Henry);
        Add("s", Second);
        Add("S", Siemens);
        Add("Hz", Hertz);
        Add("HZ", Hertz);
        Add("hz", Hertz);
        Add("Wh", WattHour);
        Add("WH", WattHour);
        Add("wh", WattHour);
        Add("Wh/day", WattHourPerDay);
        Add("wh/day", WattHourPerDay);
        Add("Wh/dia", WattHourPerDay);
        Add("wh/dia", WattHourPerDay);
        Add("min", Minute);
        Add("d", Day);
        Add("dia", Day);
        Add("dias", Day);
        Add("Ah", AmpereHour);
        Add("AH", AmpereHour);
        Add("ah", AmpereHour);
        return symbols;
    }
}
