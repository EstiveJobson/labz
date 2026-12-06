using Labz.Core.Modules;
using Labz.Core.Units;

namespace Labz.Modules.Circuits.Library;

/// <summary>How a parameter is written in the project file.</summary>
public enum ParameterKind
{
    /// <summary>A number with a unit, parsed with <see cref="QuantityParser"/> ("150 Ω").</summary>
    Quantity,

    /// <summary>Free text, such as an LED colour.</summary>
    Text,

    /// <summary>One of a fixed set of words, such as a switch state.</summary>
    Choice,
}

/// <summary>One parameter of a component type.</summary>
public sealed record ParameterDefinition(
    string Name,
    ParameterKind Kind,
    Unit? Unit = null,
    string? Default = null,
    bool Required = false,
    IReadOnlyList<string>? Choices = null);

/// <summary>One of the ten v0 component types (old SPEC §6.2).</summary>
public sealed record ComponentDefinition(
    string Type,
    string DisplayName,
    IReadOnlyList<string> Pins,
    IReadOnlyList<ParameterDefinition> Parameters)
{
    public ParameterDefinition? Parameter(string name) =>
        Parameters.FirstOrDefault(parameter => parameter.Name == name);

    public ComponentTypeInfo ToInfo() => new(
        Type,
        DisplayName,
        Pins,
        Parameters.Select(parameter => new ParameterInfo(
            parameter.Name, parameter.Unit?.Display ?? string.Empty, parameter.Default, parameter.Required)).ToList());
}

/// <summary>The v0 component library: types, pins, parameters, units and defaults (old SPEC §6.2).</summary>
public static class ComponentLibrary
{
    public const string Resistor = "resistor";
    public const string Capacitor = "capacitor";
    public const string Inductor = "inductor";
    public const string Diode = "diode";
    public const string Led = "led";
    public const string DcVoltageSource = "dc_voltage_source";
    public const string SolarPanel = "solar_panel";
    public const string Battery = "battery";
    public const string Switch = "switch";
    public const string Ground = "ground";

    public const string SwitchOpen = "open";
    public const string SwitchClosed = "closed";

    private static ParameterDefinition Q(string name, Unit unit, string? defaultValue = null, bool required = false) =>
        new(name, ParameterKind.Quantity, unit, defaultValue, required);

    public static IReadOnlyList<ComponentDefinition> All { get; } =
    [
        new(Resistor, "Resistor", ["1", "2"],
        [
            Q("resistance", KnownUnits.Ohm, required: true),
            Q("powerRating", KnownUnits.Watt, "0,25 W"),
        ]),
        new(Capacitor, "Capacitor", ["1", "2"],
        [
            Q("capacitance", KnownUnits.Farad, required: true),
            Q("initialVoltage", KnownUnits.Volt),
        ]),
        new(Inductor, "Indutor", ["1", "2"],
        [
            Q("inductance", KnownUnits.Henry, required: true),
            Q("initialCurrent", KnownUnits.Ampere),
        ]),
        // Defaults are a 1N4148-like small-signal diode.
        new(Diode, "Diodo", ["A", "K"],
        [
            Q("IS", KnownUnits.Ampere, "2,682 nA"),
            Q("N", KnownUnits.Dimensionless, "1,836"),
            Q("RS", KnownUnits.Ohm, "0,5664 Ω"),
            Q("BV", KnownUnits.Volt, "100 V"),
        ]),
        new(Led, "LED", ["A", "K"],
        [
            Q("forwardVoltage", KnownUnits.Volt, required: true),
            Q("forwardCurrent", KnownUnits.Ampere),
            new("color", ParameterKind.Text),
        ]),
        new(DcVoltageSource, "Fonte de tensão CC", ["+", "-"],
        [
            Q("voltage", KnownUnits.Volt, required: true),
        ]),
        new(SolarPanel, "Painel solar", ["+", "-"],
        [
            Q("openCircuitVoltage", KnownUnits.Volt, required: true),
            Q("seriesResistance", KnownUnits.Ohm, required: true),
            Q("ratedPower", KnownUnits.Watt),
        ]),
        new(Battery, "Bateria", ["+", "-"],
        [
            Q("nominalVoltage", KnownUnits.Volt, required: true),
            Q("internalResistance", KnownUnits.Ohm, required: true),
            Q("capacity", KnownUnits.AmpereHour, required: true),
            Q("usableDepthOfDischarge", KnownUnits.Dimensionless, required: true),
        ]),
        new(Switch, "Chave", ["1", "2"],
        [
            new("state", ParameterKind.Choice, Default: SwitchOpen, Choices: [SwitchOpen, SwitchClosed]),
            Q("Ron", KnownUnits.Ohm, "1 mΩ"),
            Q("Roff", KnownUnits.Ohm, "1 GΩ"),
        ]),
        new(Ground, "Terra", ["g"], []),
    ];

    private static readonly Dictionary<string, ComponentDefinition> ByType =
        All.ToDictionary(definition => definition.Type, StringComparer.Ordinal);

    public static bool TryGet(string type, out ComponentDefinition definition) =>
        ByType.TryGetValue(type, out definition!);

    public static ComponentDefinition Get(string type) =>
        TryGet(type, out var definition) ? definition : throw new KeyNotFoundException($"Unknown component type '{type}'.");

    /// <summary>The pt-BR label of a library parameter, such as "resistência" for <c>resistance</c>.</summary>
    public static string ParameterLabel(string name) => Strings.ParameterLabel(name);

    /// <summary>The pt-BR label of a choice value, such as "aberta" for <c>open</c>.</summary>
    public static string ChoiceLabel(string value) => Strings.ChoiceLabel(value);
}
