using System.Globalization;
using System.Resources;

namespace Labz.App.Resources;

public static class Strings
{
    private static readonly ResourceManager ResourceManager = new(
        "Labz.App.Resources.Strings",
        typeof(Strings).Assembly);

    public static string AppTitle => Get(nameof(AppTitle));

    public static string NavHome => Get(nameof(NavHome));

    public static string NavSchematic => Get(nameof(NavSchematic));

    public static string NavSimulation => Get(nameof(NavSimulation));

    public static string NavResults => Get(nameof(NavResults));

    public static string NavSettings => Get(nameof(NavSettings));

    public static string UnderConstruction => Get(nameof(UnderConstruction));

    public static string LibraryHeader => Get(nameof(LibraryHeader));

    public static string PropertiesHeader => Get(nameof(PropertiesHeader));

    public static string Undo => Get(nameof(Undo));

    public static string Redo => Get(nameof(Redo));

    public static string Rotate => Get(nameof(Rotate));

    public static string Delete => Get(nameof(Delete));

    public static string PlaceHint => Get(nameof(PlaceHint));

    public static string WireHint => Get(nameof(WireHint));

    public static string NoSelection => Get(nameof(NoSelection));

    public static string SwitchClosed => Get(nameof(SwitchClosed));

    public static string SwitchOpen => Get(nameof(SwitchOpen));

    public static string SchottkyPreset => Get(nameof(SchottkyPreset));

    public static string StandardDiodePreset => Get(nameof(StandardDiodePreset));

    public static string NewProjectName => Get(nameof(NewProjectName));

    public static string ColumnId => Get(nameof(ColumnId));

    public static string ColumnType => Get(nameof(ColumnType));

    public static string ColumnVoltage => Get(nameof(ColumnVoltage));

    public static string ColumnCurrent => Get(nameof(ColumnCurrent));

    public static string ColumnPower => Get(nameof(ColumnPower));

    public static string ColumnRating => Get(nameof(ColumnRating));

    public static string ValidationHeader => Get(nameof(ValidationHeader));

    public static string Calculating => Get(nameof(Calculating));

    public static string Cancel => Get(nameof(Cancel));

    public static string LoadHours => Get(nameof(LoadHours));

    public static string PeakSunHours => Get(nameof(PeakSunHours));

    public static string HoursInvalid => Get(nameof(HoursInvalid));

    public static string ChargeEfficiencyLabel => Get(nameof(ChargeEfficiencyLabel));

    public static string FixSchematicMessage => Get(nameof(FixSchematicMessage));

    public static string NewProject => Get(nameof(NewProject));

    public static string OpenProject => Get(nameof(OpenProject));

    public static string OpenRef1 => Get(nameof(OpenRef1));

    public static string NewFromIdea => Get(nameof(NewFromIdea));

    public static string IdeaHint => Get(nameof(IdeaHint));

    public static string RecentProjects => Get(nameof(RecentProjects));

    public static string Save => Get(nameof(Save));

    public static string SaveAs => Get(nameof(SaveAs));

    public static string DiscardChanges => Get(nameof(DiscardChanges));

    public static string ChooseFolder => Get(nameof(ChooseFolder));

    public static string AutosaveLabel => Get(nameof(AutosaveLabel));

    public static string AutosaveHint => Get(nameof(AutosaveHint));

    public static string SignificantDigitsLabel => Get(nameof(SignificantDigitsLabel));

    public static string NoRecentProjects => Get(nameof(NoRecentProjects));

    public static string SaveFailed => Get(nameof(SaveFailed));

    public static string WebEditorButton => Get(nameof(WebEditorButton));

    public static string WebEditorTitle => Get(nameof(WebEditorTitle));

    public static string WebEditorNotBuilt => Get(nameof(WebEditorNotBuilt));

    public static string WebView2Missing => Get(nameof(WebView2Missing));

    public static string WebEditorFailed => Get(nameof(WebEditorFailed));

    public static string OpenFailed => Get(nameof(OpenFailed));

    public static string WebFile => Get(nameof(WebFile));

    public static string WebOpenCopy => Get(nameof(WebOpenCopy));

    public static string WebGenerate500 => Get(nameof(WebGenerate500));

    public static string WebCalculate => Get(nameof(WebCalculate));

    public static string WebDiagnostics => Get(nameof(WebDiagnostics));

    public static string WebMeasureLatency => Get(nameof(WebMeasureLatency));

    public static string WebShowFps => Get(nameof(WebShowFps));

    public static string WebHideFps => Get(nameof(WebHideFps));

    public static string WebLatencyReport => Get(nameof(WebLatencyReport));

    public static string WebFpsReport => Get(nameof(WebFpsReport));

    public static string WebCommandTimeout => Get(nameof(WebCommandTimeout));

    public static string WebMissingHost => Get(nameof(WebMissingHost));

    public static string WebUndrawnWires => Get(nameof(WebUndrawnWires));

    public static string WebNoComponent => Get(nameof(WebNoComponent));

    public static string WebMeasuring => Get(nameof(WebMeasuring));

    public static string WebProblems => Get(nameof(WebProblems));

    public static string TypeResistor => Get(nameof(TypeResistor));

    public static string TypeCapacitor => Get(nameof(TypeCapacitor));

    public static string TypeInductor => Get(nameof(TypeInductor));

    public static string TypeDiode => Get(nameof(TypeDiode));

    public static string TypeLed => Get(nameof(TypeLed));

    public static string TypeVoltageSource => Get(nameof(TypeVoltageSource));

    public static string TypeSolarPanel => Get(nameof(TypeSolarPanel));

    public static string TypeBattery => Get(nameof(TypeBattery));

    public static string TypeSwitch => Get(nameof(TypeSwitch));

    public static string TypeGround => Get(nameof(TypeGround));

    private static string Get(string name)
    {
        return ResourceManager.GetString(name, CultureInfo.CurrentUICulture)
            ?? throw new InvalidOperationException($"Missing UI string '{name}'.");
    }
}
