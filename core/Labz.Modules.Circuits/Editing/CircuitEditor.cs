using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Editing;

/// <summary>An edit the core refuses. The message is pt-BR and ready to show; the circuit is unchanged.</summary>
public sealed class EditException(string message) : Exception(message);

/// <summary>
/// What an edit touched, so the bridge can send a small patch instead of the whole picture.
/// <paramref name="Nets"/> holds net ids before and after the edit, including nets that no longer exist.
/// <paramref name="Full"/> means the whole circuit may have changed (undo, redo).
/// </summary>
public sealed record EditScope(
    IReadOnlyCollection<string> Components,
    IReadOnlyCollection<string> RemovedComponents,
    IReadOnlyCollection<string> Nets,
    bool Usage,
    bool Full)
{
    public static EditScope Everything { get; } = new([], [], [], true, true);

    public static EditScope Nothing { get; } = new([], [], [], false, false);
}

/// <summary>
/// The editing session of one project's circuit. Every edit either applies completely or throws an
/// <see cref="EditException"/> and leaves the circuit as it was. Each applied edit is one undo step;
/// moves sent while a drag is still going on join the step that the drag started. The history keeps
/// the last <see cref="HistoryLimit"/> steps as snapshots of the circuit.
/// </summary>
public sealed class CircuitEditor
{
    public const int HistoryLimit = 100;
    public const int MaxComponents = 2000;

    private static readonly Dictionary<string, string> IdPrefixes = new(StringComparer.Ordinal)
    {
        [ComponentLibrary.Resistor] = "R",
        [ComponentLibrary.Capacitor] = "C",
        [ComponentLibrary.Inductor] = "IND",
        [ComponentLibrary.Diode] = "D",
        [ComponentLibrary.Led] = "L",
        [ComponentLibrary.DcVoltageSource] = "V",
        [ComponentLibrary.SolarPanel] = "PV",
        [ComponentLibrary.Battery] = "BAT",
        [ComponentLibrary.Switch] = "S",
        [ComponentLibrary.Ground] = "GND",
    };

    // Starting values for required parameters, so a new component is complete until the user edits it.
    private static readonly Dictionary<string, Dictionary<string, string>> StarterValues = new(StringComparer.Ordinal)
    {
        [ComponentLibrary.Resistor] = new(StringComparer.Ordinal) { ["resistance"] = "1 kΩ" },
        [ComponentLibrary.Capacitor] = new(StringComparer.Ordinal) { ["capacitance"] = "10 µF" },
        [ComponentLibrary.Inductor] = new(StringComparer.Ordinal) { ["inductance"] = "10 mH" },
        [ComponentLibrary.Led] = new(StringComparer.Ordinal) { ["forwardVoltage"] = "2 V" },
        [ComponentLibrary.DcVoltageSource] = new(StringComparer.Ordinal) { ["voltage"] = "12 V" },
        [ComponentLibrary.SolarPanel] = new(StringComparer.Ordinal) { ["openCircuitVoltage"] = "18 V", ["seriesResistance"] = "5 Ω" },
        [ComponentLibrary.Battery] = new(StringComparer.Ordinal)
        {
            ["nominalVoltage"] = "12 V",
            ["internalResistance"] = "0,1 Ω",
            ["capacity"] = "7 Ah",
            ["usableDepthOfDischarge"] = "0,5",
        },
    };

    private readonly LinkedList<Snapshot> undo = new();
    private readonly Stack<Snapshot> redo = new();
    private long nextVersion;
    private long savedVersion;
    private string? dragging;

    public CircuitEditor(ProjectDocument project)
    {
        ArgumentNullException.ThrowIfNull(project);
        Project = project;
        Version = nextVersion++;
        savedVersion = Version;
    }

    /// <summary>The project being edited. Its circuit is replaced, not mutated, by undo and redo.</summary>
    public ProjectDocument Project { get; }

    public CircuitDocument Circuit => Project.Modules.Circuits;

    /// <summary>Identifies the current circuit state; equal versions mean equal circuits.</summary>
    public long Version { get; private set; }

    public bool CanUndo => undo.Count > 0;

    public bool CanRedo => redo.Count > 0;

    internal int UndoCount => undo.Count;

    /// <summary>True when the circuit differs from the last state marked as saved.</summary>
    public bool IsDirty => Version != savedVersion;

    public void MarkSaved() => savedVersion = Version;

    /// <summary>Places a component with its pin 1 at (x, y) snapped to the grid. The new id is the scope's only component.</summary>
    public EditScope AddComponent(string type, double x, double y)
    {
        if (!ComponentLibrary.TryGet(type, out var definition))
        {
            throw new EditException(Strings.EditUnknownType(type));
        }

        if (Circuit.Components.Count >= MaxComponents)
        {
            throw new EditException(Strings.EditTooManyComponents(MaxComponents));
        }

        Record();
        var id = NextId(IdPrefixes[type], Circuit.Components.Select(component => component.Id));
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        if (StarterValues.TryGetValue(type, out var starters))
        {
            foreach (var (name, text) in starters)
            {
                parameters[name] = text;
            }
        }

        Circuit.Components.Add(new ComponentDocument
        {
            Id = id,
            Type = type,
            Params = parameters,
            Pins = [.. definition.Pins],
            Layout = new LayoutDocument { X = Geometry.Snap(x), Y = Geometry.Snap(y), Rotation = 0 },
        });
        return Changed([id], [], [], usage: false);
    }

    /// <summary>
    /// Moves pin 1 of a component to (x, y) snapped to the grid. While <paramref name="dragging"/> is
    /// true, later moves of the same component, and the move that ends the drag, share one undo step.
    /// A move that lands on the same grid point changes nothing but still answers with the component.
    /// </summary>
    public EditScope MoveComponent(string componentId, double x, double y, bool dragging = false)
    {
        var component = Find(componentId);
        var (snappedX, snappedY) = (Geometry.Snap(x), Geometry.Snap(y));
        var continues = this.dragging == componentId;
        var moved = component.Layout.X != snappedX || component.Layout.Y != snappedY;
        if (moved)
        {
            if (!continues)
            {
                Record();
            }

            // Record() may have replaced the circuit's history, never the component itself.
            component.Layout.X = snappedX;
            component.Layout.Y = snappedY;
            Version = nextVersion++;
        }

        this.dragging = dragging && (moved || continues) ? componentId : null;
        return new EditScope([componentId], [], NetsOf(componentId), Usage: false, Full: false);
    }

    /// <summary>Turns a component 90° clockwise about pin 1.</summary>
    public EditScope RotateComponent(string componentId)
    {
        var component = Find(componentId);
        Record();
        component.Layout.Rotation = (Geometry.NormalizeRotation(component.Layout.Rotation) + 90) % 360;
        return Changed([componentId], [], NetsOf(componentId), usage: false);
    }

    /// <summary>Removes a component, its pins from every net, nets left with one pin, and its usage entry.</summary>
    public EditScope DeleteComponent(string componentId)
    {
        var component = Find(componentId);
        Record();
        var nets = NetsOf(componentId);
        Circuit.Components.Remove(component);
        foreach (var net in Circuit.Nets)
        {
            net.Connections.RemoveAll(pin => pin.ComponentId == componentId);
        }

        Circuit.Nets.RemoveAll(net => net.Connections.Count < 2);
        var usage = Circuit.UsageProfiles.RemoveAll(profile => profile.Target == componentId) > 0;
        return Changed([], [componentId], nets, usage);
    }

    /// <summary>Joins two pins, merging their nets. The merged net keeps the id of the first pin's net.</summary>
    public EditScope ConnectPins(PinRef from, PinRef to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        CheckPin(from);
        CheckPin(to);
        if (from == to)
        {
            throw new EditException(Strings.EditSamePin());
        }

        var fromNet = NetOf(from);
        var toNet = NetOf(to);
        if (fromNet is not null && fromNet == toNet)
        {
            throw new EditException(Strings.EditAlreadyConnected());
        }

        Record();
        fromNet = NetOf(from);
        toNet = NetOf(to);
        var touched = new List<string>();
        if (fromNet is null && toNet is null)
        {
            var id = NextId("N", Circuit.Nets.Select(net => net.Id));
            Circuit.Nets.Add(new NetDocument { Id = id, Connections = [Endpoint(from), Endpoint(to)] });
            touched.Add(id);
        }
        else if (toNet is null)
        {
            fromNet!.Connections.Add(Endpoint(to));
            touched.Add(fromNet.Id);
        }
        else if (fromNet is null)
        {
            toNet.Connections.Add(Endpoint(from));
            touched.Add(toNet.Id);
        }
        else
        {
            fromNet.Connections.AddRange(toNet.Connections);
            Circuit.Nets.Remove(toNet);
            touched.Add(fromNet.Id);
            touched.Add(toNet.Id);
        }

        return Changed([], [], touched, usage: false);
    }

    /// <summary>
    /// Removes one drawn wire. Its net splits in two at that wire: the part with the net's first pin
    /// keeps the id, the other part gets a new one, and a part left with one pin is dropped.
    /// </summary>
    public EditScope DeleteWire(string wireId)
    {
        var components = WireRouter.Index(Circuit);
        NetDocument? owner = null;
        WireRoute? cut = null;
        IReadOnlyList<WireRoute> routes = [];
        foreach (var net in Circuit.Nets)
        {
            if (!wireId.StartsWith(net.Id + ":", StringComparison.Ordinal))
            {
                continue;
            }

            routes = WireRouter.Route(net, components);
            cut = routes.FirstOrDefault(route => route.Id == wireId);
            if (cut is not null)
            {
                owner = net;
                break;
            }
        }

        if (owner is null || cut is null)
        {
            throw new EditException(Strings.EditNoWire());
        }

        // The pins on the far side of the cut: everything reachable from its end without crossing it.
        var adjacency = new Dictionary<PinRef, List<PinRef>>();
        foreach (var route in routes.Where(route => route.Id != wireId))
        {
            Link(adjacency, route.From, route.To);
            Link(adjacency, route.To, route.From);
        }

        var far = new HashSet<PinRef> { cut.To };
        var queue = new Queue<PinRef>([cut.To]);
        while (queue.TryDequeue(out var pin))
        {
            foreach (var next in adjacency.GetValueOrDefault(pin) ?? [])
            {
                if (far.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        Record();
        owner = Circuit.Nets.First(net => net.Id == owner.Id);
        var farSide = owner.Connections.Where(pin => far.Contains(new PinRef(pin.ComponentId, pin.Pin))).ToList();
        owner.Connections.RemoveAll(pin => far.Contains(new PinRef(pin.ComponentId, pin.Pin)));
        var touched = new List<string> { owner.Id };
        if (farSide.Count >= 2)
        {
            var id = NextId("N", Circuit.Nets.Select(net => net.Id));
            Circuit.Nets.Insert(Circuit.Nets.IndexOf(owner) + 1, new NetDocument { Id = id, Connections = farSide });
            touched.Add(id);
        }

        if (owner.Connections.Count < 2)
        {
            Circuit.Nets.Remove(owner);
        }

        return Changed([], [], touched, usage: false);
    }

    /// <summary>
    /// Sets a parameter from text with units, checked with the units library. Empty text clears an
    /// optional parameter back to its default. The text is stored as typed, trimmed.
    /// </summary>
    public EditScope SetParam(string componentId, string name, string text)
    {
        var (component, next) = CheckParam(componentId, name, text);
        var current = component.Params.GetValueOrDefault(name);
        if (current == next)
        {
            return new EditScope([componentId], [], [], Usage: false, Full: false);
        }

        Record();
        Store(component, name, next);
        return Changed([componentId], [], [], usage: false);
    }

    /// <summary>
    /// Sets several parameters as one undo step, all or nothing: every value is checked as
    /// <see cref="SetParam"/> checks it before any is stored. Used when the user accepts an assistant
    /// proposal (AI-7). Values equal to the stored ones are kept; if none differs nothing is recorded.
    /// </summary>
    public EditScope ApplyParams(IReadOnlyList<(string ComponentId, string Name, string Text)> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var checkedValues = values
            .Select(value => (value.ComponentId, value.Name, Checked: CheckParam(value.ComponentId, value.Name, value.Text)))
            .ToList();
        var ids = checkedValues.Select(value => value.ComponentId).Distinct(StringComparer.Ordinal).ToList();
        if (checkedValues.All(value => value.Checked.Component.Params.GetValueOrDefault(value.Name) == value.Checked.Next))
        {
            return new EditScope(ids, [], [], Usage: false, Full: false);
        }

        Record();
        // Record() stores a clone; the live components found by the check are the ones to change.
        foreach (var (_, name, (component, next)) in checkedValues)
        {
            Store(component, name, next);
        }

        return Changed(ids, [], [], usage: false);
    }

    private (ComponentDocument Component, string? Next) CheckParam(string componentId, string name, string text)
    {
        var component = Find(componentId);
        if (!ComponentLibrary.TryGet(component.Type, out var definition))
        {
            throw new EditException(Strings.EditUnknownType(component.Type));
        }

        var parameter = definition.Parameter(name) ?? throw new EditException(Strings.EditNoParameter(componentId, name));
        var label = Strings.ParameterLabel(name);
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            if (parameter.Required)
            {
                throw new EditException(Strings.MissingParameter(componentId, label));
            }
        }
        else if (parameter.Kind == ParameterKind.Quantity)
        {
            try
            {
                QuantityParser.Parse(value, parameter.Unit!.Dimension);
            }
            catch (QuantityFormatException exception)
            {
                throw new EditException(Strings.BadValue(componentId, name, exception.Message));
            }
        }
        else if (parameter.Kind == ParameterKind.Choice && !parameter.Choices!.Contains(value, StringComparer.Ordinal))
        {
            throw new EditException(Strings.BadChoice(componentId, name, string.Join(", ", parameter.Choices!.Select(Strings.ChoiceLabel))));
        }

        return (component, value.Length == 0 ? null : value);
    }

    private static void Store(ComponentDocument component, string name, string? next)
    {
        if (next is null)
        {
            component.Params.Remove(name);
        }
        else
        {
            component.Params[name] = next;
        }
    }

    /// <summary>
    /// Sets the hours per day the load runs (target <c>LOAD</c>) or the peak-sun hours of a solar panel.
    /// The text is hours, with or without "h", from 0 to 24. Empty text removes the entry.
    /// </summary>
    public EditScope SetUsage(string target, string text)
    {
        var isLoad = target == UsageSettings.LoadTarget;
        if (!isLoad && !Circuit.Components.Any(component => component.Id == target && component.Type == ComponentLibrary.SolarPanel))
        {
            throw new EditException(Strings.EditNoUsageTarget(target));
        }

        var value = (text ?? string.Empty).Trim();
        double? hours = value.Length == 0 ? null : ParseHours(value);
        var profile = Circuit.UsageProfiles.FirstOrDefault(entry => entry.Target == target);
        if (profile?.HoursPerDay == hours || (profile is null && hours is null))
        {
            return new EditScope([], [], [], Usage: true, Full: false);
        }

        Record();
        profile = Circuit.UsageProfiles.FirstOrDefault(entry => entry.Target == target);
        if (hours is null)
        {
            Circuit.UsageProfiles.RemoveAll(entry => entry.Target == target);
        }
        else if (profile is null)
        {
            Circuit.UsageProfiles.Add(new UsageProfileDocument { Target = target, HoursPerDay = hours.Value });
        }
        else
        {
            profile.HoursPerDay = hours.Value;
        }

        return Changed([], [], [], usage: true);
    }

    public EditScope Undo()
    {
        if (undo.Last is not { } last)
        {
            throw new EditException(Strings.EditNothingToUndo());
        }

        undo.RemoveLast();
        redo.Push(Current());
        Restore(last.Value);
        return EditScope.Everything;
    }

    public EditScope Redo()
    {
        if (!redo.TryPop(out var next))
        {
            throw new EditException(Strings.EditNothingToRedo());
        }

        PushUndo(Current());
        Restore(next);
        return EditScope.Everything;
    }

    /// <summary>The smallest <c>{prefix}{n}</c>, n ≥ 1, not already used.</summary>
    internal static string NextId(string prefix, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.Ordinal);
        for (var n = 1; ; n++)
        {
            var id = prefix + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!used.Contains(id))
            {
                return id;
            }
        }
    }

    /// <summary>Reads hours per day, with or without "h", from 0 to 24. Throws <see cref="EditException"/>.</summary>
    internal static double ParseHours(string value)
    {
        Quantity quantity;
        try
        {
            var bare = !value.Any(char.IsLetter);
            quantity = bare
                ? Quantity.Of(QuantityParser.Parse(value, Dimension.None).Value, KnownUnits.Hour)
                : QuantityParser.Parse(value, Dimension.Time);
        }
        catch (QuantityFormatException exception)
        {
            throw new EditException(Strings.EditBadHours(exception.Message));
        }

        var hours = quantity.In(KnownUnits.Hour);
        if (hours is < 0 or > 24)
        {
            throw new EditException(Strings.EditHoursRange());
        }

        return hours;
    }

    private static void Link(Dictionary<PinRef, List<PinRef>> adjacency, PinRef a, PinRef b)
    {
        if (!adjacency.TryGetValue(a, out var list))
        {
            adjacency[a] = list = [];
        }

        list.Add(b);
    }

    private static PinEndpoint Endpoint(PinRef pin) => new() { ComponentId = pin.ComponentId, Pin = pin.Pin };

    private EditScope Changed(IReadOnlyCollection<string> components, IReadOnlyCollection<string> removed, IReadOnlyCollection<string> nets, bool usage)
    {
        Version = nextVersion++;
        return new EditScope(components, removed, nets, usage, Full: false);
    }

    private ComponentDocument Find(string componentId) =>
        Circuit.Components.FirstOrDefault(component => component.Id == componentId)
        ?? throw new EditException(Strings.EditNoComponent(componentId));

    private void CheckPin(PinRef pin)
    {
        var component = Find(pin.ComponentId);
        if (Geometry.Pin(component, pin.Pin) is null)
        {
            throw new EditException(Strings.EditNoPin(pin.ComponentId, pin.Pin));
        }
    }

    private NetDocument? NetOf(PinRef pin) =>
        Circuit.Nets.FirstOrDefault(net => net.Connections.Any(endpoint => endpoint.ComponentId == pin.ComponentId && endpoint.Pin == pin.Pin));

    private List<string> NetsOf(string componentId) =>
        [.. Circuit.Nets.Where(net => net.Connections.Any(endpoint => endpoint.ComponentId == componentId)).Select(net => net.Id)];

    /// <summary>Saves the current circuit as an undo step before an edit changes it.</summary>
    private void Record()
    {
        dragging = null;
        redo.Clear();
        PushUndo(Current());
    }

    private void PushUndo(Snapshot snapshot)
    {
        undo.AddLast(snapshot);
        if (undo.Count > HistoryLimit)
        {
            undo.RemoveFirst();
        }
    }

    private void Restore(Snapshot snapshot)
    {
        dragging = null;
        Project.Modules.Circuits = snapshot.Circuit;
        Project.History = [.. snapshot.History];
        Version = snapshot.Version;
    }

    /// <summary>
    /// The circuit and the project history as they are now. The history is part of the step, so undoing an
    /// accepted assistant change also drops its history entry (PR17-P3-4). Entries are never changed once
    /// written, so a copy of the list is enough.
    /// </summary>
    private Snapshot Current() => new(CircuitCloner.Clone(Circuit), [.. Project.History], Version);

    private sealed record Snapshot(CircuitDocument Circuit, IReadOnlyList<ProjectHistoryEntry> History, long Version);
}
