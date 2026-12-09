namespace Labz.Architecture.Tests;

/// <summary>CORE-7 on evaluated projects: what MSBuild resolves, not only what the csproj text says.</summary>
public class EvaluatedProjectTests
{
    private static readonly string Root = FindRoot();

    public static TheoryData<string> CoreProjects() => CoreBoundaryTests.CoreProjects();

    [Theory]
    [MemberData(nameof(CoreProjects))]
    public void Core_project_evaluates_without_windows_ui_reference(string project)
    {
        foreach (var configuration in EvaluatedProjectRules.Configurations)
        {
            var evaluated = EvaluatedProjectRules.Evaluate(Path.Combine(Root, project), configuration);

            Assert.False(string.IsNullOrEmpty(evaluated.Properties["TargetFramework"]), $"{project} did not evaluate in {configuration}.");
            var violations = EvaluatedProjectRules.FindViolations(evaluated);
            Assert.True(violations.Count == 0, $"{project} ({configuration}): {string.Join("; ", violations)}");
        }
    }

    // PR15-P3-6: a setting that only Release turns on must be caught too.
    [Fact]
    public void A_release_only_UseWPF_is_caught()
    {
        using var project = new TempProject(
            "<PropertyGroup><TargetFramework>net10.0</TargetFramework>"
            + "<UseWPF Condition=\"'$(Configuration)'=='Release'\">true</UseWPF></PropertyGroup>");

        Assert.Empty(EvaluatedProjectRules.FindViolations(EvaluatedProjectRules.Evaluate(project.Path, "Debug")));
        Assert.Contains("UseWPF evaluates to true", project.Violations());
    }

    [Fact]
    public void A_release_only_WebView2_package_reference_is_caught()
    {
        using var project = new TempProject(
            "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"
            + "<ItemGroup Condition=\"'$(Configuration)'=='Release'\">"
            + "<PackageReference Include=\"Microsoft.Web.WebView2\" Version=\"1.0.0\" /></ItemGroup>");

        Assert.Empty(EvaluatedProjectRules.FindViolations(EvaluatedProjectRules.Evaluate(project.Path, "Debug")));
        Assert.Contains("PackageReference 'Microsoft.Web.WebView2'", project.Violations());
    }

    // Negative tests: each hides the forbidden setting where a literal csproj scan cannot see it.
    [Fact]
    public void A_property_set_through_a_variable_from_Directory_Build_props_is_caught()
    {
        using var project = new TempProject(
            "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseWPF>$(LabzUi)</UseWPF></PropertyGroup>");
        project.Write("Directory.Build.props", "<Project><PropertyGroup><LabzUi>true</LabzUi></PropertyGroup></Project>");

        Assert.Empty(ArchitectureRules.FindProjectViolations(File.ReadAllText(project.Path)));
        Assert.Contains("UseWPF evaluates to true", project.Violations());
    }

    [Fact]
    public void A_setting_in_an_imported_props_file_is_caught()
    {
        using var project = new TempProject(
            "<Import Project=\"ui.props\" /><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>");
        project.Write("ui.props", "<Project><PropertyGroup><UseWindowsForms>true</UseWindowsForms></PropertyGroup></Project>");

        Assert.Empty(ArchitectureRules.FindProjectViolations(File.ReadAllText(project.Path)));
        Assert.Contains("UseWindowsForms evaluates to true", project.Violations());
    }

    [Fact]
    public void A_package_reference_added_by_Directory_Build_props_is_caught()
    {
        using var project = new TempProject("<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>");
        project.Write(
            "Directory.Build.props",
            "<Project><ItemGroup><PackageReference Include=\"Microsoft.Web.WebView2\" Version=\"1.0.0\" /></ItemGroup></Project>");

        Assert.Empty(ArchitectureRules.FindProjectViolations(File.ReadAllText(project.Path)));
        Assert.Contains("PackageReference 'Microsoft.Web.WebView2'", project.Violations());
    }

    [Fact]
    public void A_framework_reference_added_by_Directory_Build_targets_is_caught()
    {
        using var project = new TempProject("<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>");
        project.Write(
            "Directory.Build.targets",
            "<Project><ItemGroup><FrameworkReference Include=\"Microsoft.WindowsDesktop.App\" /></ItemGroup></Project>");

        Assert.Contains("FrameworkReference 'Microsoft.WindowsDesktop.App'", project.Violations());
    }

    [Fact]
    public void A_project_reference_into_host_through_a_variable_is_caught()
    {
        using var project = new TempProject(
            "<PropertyGroup><TargetFramework>net10.0</TargetFramework><Shell>host</Shell></PropertyGroup>"
            + "<ItemGroup><ProjectReference Include=\"..\\$(Shell)\\Shell.csproj\" /></ItemGroup>");

        Assert.Empty(ArchitectureRules.FindProjectViolations(File.ReadAllText(project.Path)));
        Assert.Contains(project.Violations(), violation => violation.Contains("points into host/", StringComparison.Ordinal));
    }

    [Fact]
    public void A_plain_library_evaluates_clean()
    {
        using var project = new TempProject(
            "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseWPF>false</UseWPF></PropertyGroup>"
            + "<ItemGroup><PackageReference Include=\"JsonSchema.Net\" Version=\"1.0.0\" /></ItemGroup>");

        Assert.Empty(project.Violations());
    }

    /// <summary>A throwaway library in its own temp folder, outside the repo and its Directory.Build.props.</summary>
    private sealed class TempProject : IDisposable
    {
        private readonly string _directory;

        public TempProject(string body)
        {
            _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "labz-core7-" + Guid.NewGuid().ToString("N"), "lib");
            Directory.CreateDirectory(_directory);
            Path = System.IO.Path.Combine(_directory, "Lib.csproj");
            File.WriteAllText(Path, $"<Project Sdk=\"Microsoft.NET.Sdk\">{body}</Project>");
        }

        public string Path { get; }

        public void Write(string name, string text) => File.WriteAllText(System.IO.Path.Combine(_directory, name), text);

        /// <summary>The violations found in any configuration.</summary>
        public IReadOnlyList<string> Violations() =>
            [.. EvaluatedProjectRules.Configurations
                .SelectMany(configuration => EvaluatedProjectRules.FindViolations(EvaluatedProjectRules.Evaluate(Path, configuration)))
                .Distinct(StringComparer.Ordinal)];

        public void Dispose()
        {
            try
            {
                Directory.Delete(System.IO.Path.GetDirectoryName(_directory)!, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder does not affect the result.
            }
        }
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Labz.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Labz.sln not found above the test output.");
    }
}
