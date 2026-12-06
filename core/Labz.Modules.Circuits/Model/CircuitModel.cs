using System.Globalization;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Model;

/// <summary>A pin of a component, as used in a net.</summary>
public sealed record PinRef(string ComponentId, string Pin)
{
    public override string ToString() => $"{ComponentId}.{Pin}";
}

/// <summary>A net: pins that are wired together.</summary>
public sealed record Net(string Id, IReadOnlyList<PinRef> Pins);

/// <summary>
/// One component with its parameters already parsed. Quantities are SI; text and choice parameters
/// are kept as written. Missing optional parameters take the library default.
/// </summary>
public sealed class Component
{
    public Component(
        string id,
        string type,
        IReadOnlyDictionary<string, Quantity> values,
        IReadOnlyDictionary<string, string> texts)
    {
        Id = id;
        Type = type;
        Definition = ComponentLibrary.Get(type);
        Values = values;
        Texts = texts;
    }

    public string Id { get; }

    public string Type { get; }

    public ComponentDefinition Definition { get; }

    public IReadOnlyList<string> Pins => Definition.Pins;

    public IReadOnlyDictionary<string, Quantity> Values { get; }

    public IReadOnlyDictionary<string, string> Texts { get; }

    /// <summary>The SI value of a quantity parameter.</summary>
    public double Value(string name) => Values[name].Value;

    public bool HasValue(string name) => Values.ContainsKey(name);

    public bool IsClosedSwitch =>
        Type == ComponentLibrary.Switch && Texts.TryGetValue("state", out var state) && state == ComponentLibrary.SwitchClosed;

    public Component WithValue(string name, Quantity value)
    {
        var values = new Dictionary<string, Quantity>(Values, StringComparer.Ordinal) { [name] = value };
        return new Component(Id, Type, values, Texts);
    }

    public Component WithText(string name, string value)
    {
        var texts = new Dictionary<string, string>(Texts, StringComparer.Ordinal) { [name] = value };
        return new Component(Id, Type, Values, texts);
    }

    /// <summary>A stable text form used to compare models (CORE-4).</summary>
    public string Canonical() =>
        $"{Id}:{Type}"
        + string.Concat(Values.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"|{pair.Key}={pair.Value.Value:R}")))
        + string.Concat(Texts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"|{pair.Key}='{pair.Value}'"));
}

/// <summary>Usage figures from the project's usage profiles (old SPEC §6.1, D9).</summary>
/// <param name="LoadHoursPerDay">Hours per day the load runs: the profile whose target is <c>LOAD</c>.</param>
/// <param name="PeakSunHours">Peak-sun hours per panel: profiles whose target is a solar panel id.</param>
public sealed record UsageSettings(double? LoadHoursPerDay, IReadOnlyDictionary<string, double> PeakSunHours)
{
    public const string LoadTarget = "LOAD";

    public static UsageSettings None { get; } = new(null, new Dictionary<string, double>());
}

/// <summary>An immutable circuit: components, nets and usage settings.</summary>
public sealed class CircuitModel
{
    public CircuitModel(IReadOnlyList<Component> components, IReadOnlyList<Net> nets, UsageSettings usage)
    {
        Components = components;
        Nets = nets;
        Usage = usage;
    }

    public IReadOnlyList<Component> Components { get; }

    public IReadOnlyList<Net> Nets { get; }

    public UsageSettings Usage { get; }

    public Component Component(string id) => Components.First(component => component.Id == id);

    public CircuitModel WithComponent(Component replacement) => new(
        Components.Select(component => component.Id == replacement.Id ? replacement : component).ToList(),
        Nets,
        Usage);

    public CircuitModel WithSwitch(string id, bool closed) =>
        WithComponent(Component(id).WithText("state", closed ? ComponentLibrary.SwitchClosed : ComponentLibrary.SwitchOpen));

    public CircuitModel WithValue(string id, string parameter, Quantity value) =>
        WithComponent(Component(id).WithValue(parameter, value));

    /// <summary>A stable text form of the whole model, used to prove two models are identical (CORE-4).</summary>
    public string Canonical()
    {
        var components = Components.Select(component => component.Canonical());
        var nets = Nets.Select(net => $"{net.Id}[{string.Join(",", net.Pins)}]");
        var usage = string.Create(CultureInfo.InvariantCulture, $"load={Usage.LoadHoursPerDay:R};")
            + string.Join(";", Usage.PeakSunHours.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value:R}")));
        return string.Join("\n", components.Concat(nets).Append(usage));
    }
}
