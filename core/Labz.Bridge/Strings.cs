using System.Globalization;
using System.Resources;

namespace Labz.Bridge;

/// <summary>User-facing pt-BR messages of the bridge, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Bridge.Strings", typeof(Strings).Assembly);

    public static string MalformedJson => Get(nameof(MalformedJson));

    public static string MessageTooLarge => Get(nameof(MessageTooLarge));

    public static string WrongVersionType => Get(nameof(WrongVersionType));

    public static string SchemaInvalid => Get(nameof(SchemaInvalid));

    public static string ValueTooLong => Get(nameof(ValueTooLong));

    public static string ActionFailed => Get(nameof(ActionFailed));

    public static string ActionFailedSnapshot => Get(nameof(ActionFailedSnapshot));

    public static string UntitledProject => Get(nameof(UntitledProject));

    public static string StatusSaved => Get(nameof(StatusSaved));

    public static string StatusUnsaved => Get(nameof(StatusUnsaved));

    public static string StatusSaveFailed => Get(nameof(StatusSaveFailed));

    public static string StatusNeverSaved => Get(nameof(StatusNeverSaved));

    public static string UsageLoadLabel => Get(nameof(UsageLoadLabel));

    public static string AutosaveEvery(int minutes) => Format(nameof(AutosaveEvery), minutes);

    public static string UsagePanelLabel(string panelId) => Format(nameof(UsagePanelLabel), panelId);

    public static string TestSchematicName(int count) => Format(nameof(TestSchematicName), count);

    public static string CardEnergyPerDay => Get(nameof(CardEnergyPerDay));

    public static string CardChargePerDay => Get(nameof(CardChargePerDay));

    public static string CardAutonomy => Get(nameof(CardAutonomy));

    public static string CardRuntime => Get(nameof(CardRuntime));

    public static string CardChargeCurrent => Get(nameof(CardChargeCurrent));

    public static string CardRecharge => Get(nameof(CardRecharge));

    public static string CardNotApplicable => Get(nameof(CardNotApplicable));

    public static string HintNoDischarge => Get(nameof(HintNoDischarge));

    public static string HintNoCharge => Get(nameof(HintNoCharge));

    public static string HintNeedLoadHours => Get(nameof(HintNeedLoadHours));

    public static string HintNeedSunHours => Get(nameof(HintNeedSunHours));

    public static string BalanceClosed => Get(nameof(BalanceClosed));

    public static string BalanceOpen => Get(nameof(BalanceOpen));

    public static string BalanceNearZero => Get(nameof(BalanceNearZero));

    public static string CardLabelFor(string label, string battery) => Format(nameof(CardLabelFor), label, battery);

    public static string HintLoadHours(string battery, string hours) => Format(nameof(HintLoadHours), battery, hours);

    public static string HintSunHours(string panel, string hours) => Format(nameof(HintSunHours), panel, hours);

    public static string HintUsable(string amount) => Format(nameof(HintUsable), amount);

    public static string HintUntilUsable(string amount) => Format(nameof(HintUntilUsable), amount);

    public static string HintInto(string battery) => Format(nameof(HintInto), battery);

    public static string HintIdle(string battery) => Format(nameof(HintIdle), battery);

    public static string SimAxisWithUnit(string label, string unit) => Format(nameof(SimAxisWithUnit), label, unit);

    public static string SimAxisVoltage => Get(nameof(SimAxisVoltage));

    public static string SimAxisCurrent => Get(nameof(SimAxisCurrent));

    public static string SimAxisGain => Get(nameof(SimAxisGain));

    public static string SimAxisPhase => Get(nameof(SimAxisPhase));

    public static string SimAxisValue => Get(nameof(SimAxisValue));

    public static string SimNothingToCancel => Get(nameof(SimNothingToCancel));

    public static string SimWaitingPrevious => Get(nameof(SimWaitingPrevious));

    public static string DiagSamples => Get(nameof(DiagSamples));

    public static string DiagAverage => Get(nameof(DiagAverage));

    public static string DiagP50 => Get(nameof(DiagP50));

    public static string DiagP95 => Get(nameof(DiagP95));

    public static string DiagP5 => Get(nameof(DiagP5));

    public static string DiagMax => Get(nameof(DiagMax));

    public static string DiagUnder50 => Get(nameof(DiagUnder50));

    public static string DiagAtLeast30 => Get(nameof(DiagAtLeast30));

    public static string DiagWorst => Get(nameof(DiagWorst));

    public static string FilesUnavailable => Get(nameof(FilesUnavailable));

    public static string AutosaveRange => Get(nameof(AutosaveRange));

    public static string OpenUnreadable(string file) => Format(nameof(OpenUnreadable), file);

    public static string OpenFailed(string file, string reason) => Format(nameof(OpenFailed), file, reason);

    public static string SaveFailed(string file) => Format(nameof(SaveFailed), file);

    public static string AutosaveBadText(string reason) => Format(nameof(AutosaveBadText), reason);

    public static string UnknownType(string type) => Format(nameof(UnknownType), type);

    public static string WrongVersion(string version) => Format(nameof(WrongVersion), version);

    public static string InboundEvent(string type) => Format(nameof(InboundEvent), type);

    public static string AssistantModelDefault => Get(nameof(AssistantModelDefault));

    public static string AssistantModelComplex => Get(nameof(AssistantModelComplex));

    public static string AssistantReadyStored => Get(nameof(AssistantReadyStored));

    public static string AssistantReadyEnvironment => Get(nameof(AssistantReadyEnvironment));

    public static string AssistantNoKey => Get(nameof(AssistantNoKey));

    public static string AssistantOff => Get(nameof(AssistantOff));

    public static string AssistantOffline => Get(nameof(AssistantOffline));

    public static string AssistantUnauthorized => Get(nameof(AssistantUnauthorized));

    public static string AssistantNoCredits => Get(nameof(AssistantNoCredits));

    public static string AssistantRateLimited => Get(nameof(AssistantRateLimited));

    public static string AssistantTimeout => Get(nameof(AssistantTimeout));

    public static string AssistantServiceError => Get(nameof(AssistantServiceError));

    public static string AssistantBadResponse => Get(nameof(AssistantBadResponse));

    public static string AssistantFailed => Get(nameof(AssistantFailed));

    public static string AssistantCancelled => Get(nameof(AssistantCancelled));

    public static string AssistantNothingToCancel => Get(nameof(AssistantNothingToCancel));

    public static string AssistantRefused => Get(nameof(AssistantRefused));

    public static string AssistantNoChanges => Get(nameof(AssistantNoChanges));

    public static string AssistantKeyNotSaved => Get(nameof(AssistantKeyNotSaved));

    public static string AssistantKeyInvalid => Get(nameof(AssistantKeyInvalid));

    public static string AssistantKeyNotCleared => Get(nameof(AssistantKeyNotCleared));

    public static string AssistantModelNotSaved => Get(nameof(AssistantModelNotSaved));

    public static string ProposalUnknown => Get(nameof(ProposalUnknown));

    public static string AssistantUnknownModel(string model) => Format(nameof(AssistantUnknownModel), model);

    public static string ProposalStale(string reason) => Format(nameof(ProposalStale), reason);

    public static string ProposalProjectChanged => Get(nameof(ProposalProjectChanged));

    public static string ScenarioUnavailable => Get(nameof(ScenarioUnavailable));

    public static string ProposalCircuitItem(string id, string type) => Format(nameof(ProposalCircuitItem), id, type);

    public static string ProposalChangeItem(string id, string parameter) => Format(nameof(ProposalChangeItem), id, parameter);

    public static string IdeaProjectName(string idea) => Format(nameof(IdeaProjectName), idea);

    private static string Get(string name) =>
        Resources.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Missing string resource '{name}'.");

    private static string Format(string name, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, Get(name), args);
}
