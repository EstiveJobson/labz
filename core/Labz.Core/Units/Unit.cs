namespace Labz.Core.Units;

/// <summary>
/// A named unit. <see cref="SiPerUnit"/> converts a number in this unit into the SI quantity stored on <see cref="Quantity"/>.
/// </summary>
/// <param name="Symbol">Stable symbol used in result data and accepted by the parser (for example "Wh/day").</param>
/// <param name="DisplaySymbol">pt-BR symbol shown to the user (for example "Wh/dia"); defaults to <paramref name="Symbol"/>.</param>
public sealed record Unit(string Symbol, Dimension Dimension, double SiPerUnit, string? DisplaySymbol = null)
{
    public string Display => DisplaySymbol ?? Symbol;

    public double ToSi(double valueInUnit) => valueInUnit * SiPerUnit;

    public double FromSi(double siValue) => siValue / SiPerUnit;
}
