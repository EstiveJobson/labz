using System.Globalization;
using System.Resources;

namespace Labz.Modules.Circuits;

/// <summary>User-facing pt-BR messages of the Circuits module, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Modules.Circuits.Strings", typeof(Strings).Assembly);

    // Reading the project file
    public static string UnknownType(string id, string type) => Format(nameof(UnknownType), id, type);

    public static string WrongPins(string id, string pins) => Format(nameof(WrongPins), id, pins);

    public static string UnknownParameter(string id, string name) => Format(nameof(UnknownParameter), id, name);

    public static string MissingParameter(string id, string name) => Format(nameof(MissingParameter), id, name);

    /// <summary>"Valor inválido na resistência de R1: …". <paramref name="parameter"/> is the library name, such as "resistance".</summary>
    public static string BadValue(string id, string parameter, string reason) => Format(nameof(BadValue), id, ParameterIn(parameter), reason);

    public static string BadChoice(string id, string parameter, string choices) => Format(nameof(BadChoice), id, ParameterOf(parameter), choices);

    // Validator
    public static string UnconnectedPin(string id, string pin) => Format(nameof(UnconnectedPin), id, pin);

    public static string MissingGround() => Format(nameof(MissingGround));

    public static string SourceShorted(string id) => Format(nameof(SourceShorted), id);

    public static string SourceLoop(string ids) => Format(nameof(SourceLoop), ids);

    public static string SelfLoop(string id) => Format(nameof(SelfLoop), id);

    public static string LedWithoutResistor(string id, string ids) => Format(nameof(LedWithoutResistor), id, ids);

    public static string Floating(string ids) => Format(nameof(Floating), ids);

    public static string OutOfRangeBetween(string id, string parameter, string value, string min, string max) => Format(nameof(OutOfRangeBetween), id, ParameterThe(parameter), value, min, max);

    public static string OutOfRangePositive(string id, string parameter, string value) => Format(nameof(OutOfRangePositive), id, ParameterThe(parameter), value);

    public static string OutOfRangeNegative(string id, string parameter, string value) => Format(nameof(OutOfRangeNegative), id, ParameterThe(parameter), value);

    public static string OutOfRangeDepth(string id, string value) => Format(nameof(OutOfRangeDepth), id, value);

    // Solver
    public static string LedsNoConvergence(string ids) => Format(nameof(LedsNoConvergence), ids);

    public static string DiodesNoConvergence(string ids) => Format(nameof(DiodesNoConvergence), ids);

    public static string Singular() => Format(nameof(Singular));

    public static string LedOff(string id) => Format(nameof(LedOff), id);

    public static string UndeterminedNodes(string nets) => Format(nameof(UndeterminedNodes), nets);

    public static string PowerBalance(string value) => Format(nameof(PowerBalance), value);

    // Power rating
    public static string RatingOk() => Format(nameof(RatingOk));

    public static string RatingWarning() => Format(nameof(RatingWarning));

    public static string RatingExceeded() => Format(nameof(RatingExceeded));

    public static string RatingWarningNote(string id, string power, string rating) => Format(nameof(RatingWarningNote), id, power, rating);

    public static string RatingExceededNote(string id, string power, string rating) => Format(nameof(RatingExceededNote), id, power, rating);

    // Editing
    public static string EditUnknownType(string type) => Format(nameof(EditUnknownType), type);

    public static string EditNoComponent(string id) => Format(nameof(EditNoComponent), id);

    public static string EditNoParameter(string id, string name) => Format(nameof(EditNoParameter), id, name);

    public static string EditNoPin(string id, string pin) => Format(nameof(EditNoPin), id, pin);

    public static string EditSamePin() => Format(nameof(EditSamePin));

    public static string EditAlreadyConnected() => Format(nameof(EditAlreadyConnected));

    public static string EditNoWire() => Format(nameof(EditNoWire));

    public static string EditNoUsageTarget(string target) => Format(nameof(EditNoUsageTarget), target);

    public static string EditBadHours(string reason) => Format(nameof(EditBadHours), reason);

    public static string EditHoursRange() => Format(nameof(EditHoursRange));

    public static string EditNothingToUndo() => Format(nameof(EditNothingToUndo));

    public static string EditNothingToRedo() => Format(nameof(EditNothingToRedo));

    public static string EditTooManyComponents(int max) => Format(nameof(EditTooManyComponents), max);

    // Simulation (R5)
    public static string SimUnknownSetting(string key) => Format(nameof(SimUnknownSetting), key);

    public static string SimMissing(string field) => Format(nameof(SimMissing), field);

    public static string SimBadValue(string field, string value) => Format(nameof(SimBadValue), field, value);

    public static string SimBadValueBecause(string field, string reason) => Format(nameof(SimBadValueBecause), field, reason);

    public static string SimPositive(string field) => Format(nameof(SimPositive), field);

    public static string SimOrder(string larger, string smaller) => Format(nameof(SimOrder), larger, smaller);

    public static string SimTooManyPoints(string points, string max) => Format(nameof(SimTooManyPoints), points, max);

    public static string SimPointsPerDecade(int max) => Format(nameof(SimPointsPerDecade), max);

    public static string SimNotASource(string id) => Format(nameof(SimNotASource), id);

    public static string SimNoNet(string id) => Format(nameof(SimNoNet), id);

    public static string SimBlocked() => Format(nameof(SimBlocked));

    public static string SimUnavailable() => Format(nameof(SimUnavailable));

    public static string SimFailed(string detail) => Format(nameof(SimFailed), detail);

    public static string SimNetlistRejected() => Format(nameof(SimNetlistRejected));

    public static string SimAnalysisError() => Format(nameof(SimAnalysisError));

    public static string SimSimulatorExit() => Format(nameof(SimSimulatorExit));

    public static string SimNoData() => Format(nameof(SimNoData));

    public static string SimWarnings(int count) => Format(nameof(SimWarnings), count);

    public static string SimField(string key) => Format("SimField_" + key);

    public static string SimTime() => Format(nameof(SimTime));

    public static string SimFrequency() => Format(nameof(SimFrequency));

    public static string SimSweptSource(string id) => Format(nameof(SimSweptSource), id);

    public static string SimNodeVoltage(string net) => Format(nameof(SimNodeVoltage), net);

    public static string SimCurrent(string id) => Format(nameof(SimCurrent), id);

    public static string SimComponentVoltage(string id) => Format(nameof(SimComponentVoltage), id);

    public static string SimGain(string net) => Format(nameof(SimGain), net);

    public static string SimPhase(string net) => Format(nameof(SimPhase), net);

    public static string SimCutoff(string net) => Format(nameof(SimCutoff), net);

    public static string SimGainAtCutoff(string net) => Format(nameof(SimGainAtCutoff), net);

    public static string SimPhaseAtCutoff(string net) => Format(nameof(SimPhaseAtCutoff), net);

    public static string SimNoCutoff(string net) => Format(nameof(SimNoCutoff), net);

    public static string SimAcDisconnected(string source) => Format(nameof(SimAcDisconnected), source);

    public static string SimAcFlat() => Format(nameof(SimAcFlat));

    // Assistant proposals (R6)
    public static string ProposalInvalidJson() => Format(nameof(ProposalInvalidJson));

    public static string ProposalSchema(string location) => Format(nameof(ProposalSchema), location);

    public static string ProposalDuplicateId(string id) => Format(nameof(ProposalDuplicateId), id);

    public static string ProposalDuplicateParameter(string id, string name) => Format(nameof(ProposalDuplicateParameter), id, name);

    public static string ProposalDuplicateNet(string net) => Format(nameof(ProposalDuplicateNet), net);

    public static string ProposalUnknownComponent(string net, string pin) => Format(nameof(ProposalUnknownComponent), net, pin);

    public static string ProposalUnknownPin(string id, string pin) => Format(nameof(ProposalUnknownPin), id, pin);

    public static string ProposalPinReused(string pin) => Format(nameof(ProposalPinReused), pin);

    public static string ProposalGroundNet() => Format(nameof(ProposalGroundNet));

    public static string ProposalBadUsage(string target) => Format(nameof(ProposalBadUsage), target);

    public static string ChangeTarget(string target) => Format(nameof(ChangeTarget), target);

    public static string ChangeDuplicate(string target) => Format(nameof(ChangeDuplicate), target);

    /// <summary>"O valor atual da resistência de R1 é …".</summary>
    public static string ChangeStale(string id, string parameter, string current, string from) => Format(nameof(ChangeStale), $"{ParameterOf(parameter)} de {id}", current, from);

    public static string HistoryChange(string target, string from, string to) => Format(nameof(HistoryChange), target, from, to);

    public static string HistoryIdea(string summary) => Format(nameof(HistoryIdea), summary);

    // Parameter and choice labels
    public static string ParameterLabel(string name) => Format("Param_" + name);

    // PR15-P3-9: "na resistência de R1" reads better than "R1.resistência". Labels are feminine unless
    // the resx marks them masculine (ParamGender_<name> = m), as "fator de idealidade" and "estado".
    public static string ParameterIn(string name) => (Masculine(name) ? "no " : "na ") + ParameterLabel(name);

    public static string ParameterOf(string name) => (Masculine(name) ? "do " : "da ") + ParameterLabel(name);

    public static string ParameterThe(string name) => (Masculine(name) ? "O " : "A ") + ParameterLabel(name);

    private static bool Masculine(string name) => Resources.GetString("ParamGender_" + name, CultureInfo.InvariantCulture) == "m";

    public static string ChoiceLabel(string value) => Format("Choice_" + value);

    internal static string Format(string name, params object[] args)
    {
        var template = Resources.GetString(name, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Missing string resource '{name}'.");
        return args.Length == 0 ? template : string.Format(CultureInfo.InvariantCulture, template, args);
    }
}
