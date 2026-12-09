namespace Labz.Bridge;

// Payloads and views of the R3 events, shaped like their $defs in schemas/bridge.v1.json.
// Property names are written in camelCase and null properties are left out (BridgeJson.Options).
// Every text a person reads is pt-BR and every number is already a display string.

/// <summary>
/// History is the newest project history entries (R6), left out when there are none. Id is the project id; it
/// changes when another project loads (PR17-P2-1). Scenarios is true for REF-1 only, whose S1 and S2 are the Noite/Dia
/// scenario switches (PR15-P3-11), and left out otherwise.
/// </summary>
public sealed record DocumentView(
    string Name,
    string SaveState,
    string Status,
    string Autosave,
    IReadOnlyList<HistoryEntryView>? History = null,
    string? Id = null,
    bool? Scenarios = null);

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

public sealed record QuantityView(string ResultId, string Display);

public sealed record RatingView(string Status, string Label, QuantityView Usage, QuantityView Nominal);

public sealed record ResultRowView(string ComponentId, QuantityView? Voltage, QuantityView? Current, QuantityView? Power, RatingView? Rating);

public sealed record NodeResultView(string NetId, QuantityView Voltage);

public sealed record EnergyCardView(string Id, string Label, string Value, string Hint, bool Applies, string? ResultId);

public sealed record BalanceView(bool Closed, string Label, string Display, string ResultId);

public sealed record NoteView(string Code, string Message, IReadOnlyList<string> ComponentIds);

public sealed record SolveResultPayload(
    long Revision,
    PartView? Part,
    string Status,
    IReadOnlyList<ResultRowView> Components,
    IReadOnlyList<NodeResultView> Nodes,
    IReadOnlyList<EnergyCardView> Cards,
    BalanceView? Balance,
    IReadOnlyList<NoteView> Notes,
    IReadOnlyList<string> LedsOff);

public sealed record SolveStatusPayload(long Revision, string State);

public sealed record SimulationProgressPayload(long SimulationId, long Revision, string Analysis, string State, double? Fraction = null, string? Display = null);

public sealed record SimulationTickView(double Value, string Display);

public sealed record SimulationAxisView(string Id, string Label, string Unit, string Scale, double Min, double Max, IReadOnlyList<SimulationTickView> Ticks);

/// <param name="Default">True for a main curve the plot shows first (UX-DC). Null, and so left out of the JSON, otherwise.</param>
public sealed record SimulationSeriesView(string Id, string ResultId, string Label, string Axis, bool? Default = null);

public sealed record SimulationValueView(string ResultId, string Label, string Source, string Display);

public sealed record SimulationResultPayload(
    long SimulationId,
    long Revision,
    string Analysis,
    PartView? Part,
    string Status,
    string Source,
    string? Message,
    IReadOnlyList<NoteView> Problems,
    IReadOnlyList<SimulationAxisView> Axes,
    IReadOnlyList<SimulationSeriesView> Series,
    IReadOnlyList<double?[]> Rows,
    IReadOnlyList<SimulationValueView> Values,
    IReadOnlyList<string> Log);

// R6 assistant payloads. The key is never part of any of them (BRG-6).

public sealed record HistoryEntryView(string At, string Source, string Change);

public sealed record AssistantModelView(string Id, string Label);

public sealed record AssistantStatusPayload(bool Available, string KeySource, string Model, IReadOnlyList<AssistantModelView> Models, string Message);

public sealed record AssistantProgressPayload(long RequestId, string Mode, string State, string? Message = null);

public sealed record AssistantSegmentView(string Text, bool? Verified = null, string? ResultId = null);

public sealed record ProposalItemView(string Label, string? Detail = null, string? From = null, string? To = null);

public sealed record ProposalView(long ProposalId, string Kind, string Summary, IReadOnlyList<string> Assumptions, IReadOnlyList<ProposalItemView> Items);

public sealed record RejectionView(IReadOnlyList<string> Reasons);

public sealed record AssistantReplyPayload(long RequestId, string Mode, IReadOnlyList<AssistantSegmentView> Segments, ProposalView? Proposal = null, RejectionView? Rejection = null);

public sealed record ProposalUpdatedPayload(long ProposalId, string Status, string? Message = null);
