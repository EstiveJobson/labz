namespace Labz.Bridge;

// Payloads and views of the R3 events, shaped like their $defs in schemas/bridge.v1.json.
// Property names are written in camelCase and null properties are left out (BridgeJson.Options).
// Every text a person reads is pt-BR and every number is already a display string.

public sealed record DocumentView(string Name, string SaveState, string Status, string Autosave);

public sealed record UsageEntryView(string Target, string Label, string Display);

public sealed record UsageView(UsageEntryView Load, IReadOnlyList<UsageEntryView> Panels);

public sealed record HistoryView(bool CanUndo, bool CanRedo);

public sealed record ChoiceView(string Value, string Label);

public sealed record ParamView(
    string Name,
    string Label,
    string Kind,
    string Display,
    string Unit,
    bool Required,
    IReadOnlyList<ChoiceView>? Choices);

public sealed record PinView(string Name, string Label, double X, double Y);

public sealed record ComponentView(
    string Id,
    string Type,
    string TypeLabel,
    double X,
    double Y,
    int Rotation,
    string Summary,
    IReadOnlyList<ParamView> Params,
    IReadOnlyList<PinView> Pins);

public sealed record PinRefView(string ComponentId, string Pin);

public sealed record PointView(double X, double Y);

public sealed record WireView(string Id, string NetId, PinRefView From, PinRefView To, IReadOnlyList<PointView> Points);

public sealed record ProblemView(int Number, string Code, string Message, IReadOnlyList<string> ComponentIds, bool Blocking);

/// <summary>Which part of a split event this is. Parts share the event's revision.</summary>
public sealed record PartView(int Index, int Count);

public sealed record StateChangedPayload(
    long Revision,
    PartView? Part,
    DocumentView Document,
    UsageView Usage,
    HistoryView History,
    IReadOnlyList<ComponentView> Components,
    IReadOnlyList<WireView> Wires,
    IReadOnlyList<ProblemView> Problems);

public sealed record StatePatchPayload(
    long Revision,
    DocumentView? Document = null,
    UsageView? Usage = null,
    HistoryView? History = null,
    IReadOnlyList<ComponentView>? Components = null,
    IReadOnlyList<string>? RemovedComponentIds = null,
    IReadOnlyList<WireView>? Wires = null,
    IReadOnlyList<string>? RemovedWireIds = null,
    IReadOnlyList<ProblemView>? Problems = null);
