namespace Labz.Architecture.Tests;

public class CoreBoundaryTests
{
    private static readonly string Root = FindRoot();

    public static TheoryData<string> CoreProjects()
    {
        var data = new TheoryData<string>();
        foreach (var project in CoreProjectFiles())
        {
            data.Add(Path.GetRelativePath(Root, project).Replace('\\', '/'));
        }

        return data;
    }

    [Fact]
    public void Core_projects_are_found()
    {
        var names = CoreProjectFiles().Select(Path.GetFileNameWithoutExtension).ToList();
        Assert.Contains("Labz.Core", names);
        Assert.Contains("Labz.Bridge", names);
    }

    [Theory]
    [MemberData(nameof(CoreProjects))]
    public void Core_project_file_has_no_windows_ui_reference(string project)
    {
        var violations = ArchitectureRules.FindProjectViolations(File.ReadAllText(Path.Combine(Root, project)));
        Assert.True(violations.Count == 0, $"{project}: {string.Join("; ", violations)}");
    }

    [Theory]
    [MemberData(nameof(CoreProjects))]
    public void Core_assembly_has_no_windows_ui_reference(string project)
    {
        var assembly = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(project) + ".dll");
        Assert.True(
            File.Exists(assembly),
            $"{Path.GetFileName(assembly)} is not in the test output. Add a ProjectReference to {project} in Labz.Architecture.Tests.csproj.");

        var violations = ArchitectureRules.FindAssemblyViolations(assembly);
        Assert.True(violations.Count == 0, string.Join("; ", violations));
    }

    // Negative tests: the rules must be able to fail.
    [Fact]
    public void The_assembly_check_flags_the_wpf_host()
    {
        var host = Path.Combine(AppContext.BaseDirectory, "Labz.Host.dll");
        Assert.True(File.Exists(host));

        var violations = ArchitectureRules.FindAssemblyViolations(host);

        Assert.Contains(violations, violation => violation.EndsWith("-> PresentationFramework", StringComparison.Ordinal));
        Assert.Contains(violations, violation => violation.Contains("-> Microsoft.Web.WebView2", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<PropertyGroup><UseWPF>true</UseWPF></PropertyGroup>")]
    [InlineData("<PropertyGroup><UseWindowsForms>true</UseWindowsForms></PropertyGroup>")]
    [InlineData("<PropertyGroup><TargetFramework>net10.0-windows</TargetFramework></PropertyGroup>")]
    [InlineData("<PropertyGroup><TargetFrameworks>net10.0;net10.0-windows10.0.19041</TargetFrameworks></PropertyGroup>")]
    [InlineData("<ItemGroup><PackageReference Include=\"Microsoft.Web.WebView2\" /></ItemGroup>")]
    [InlineData("<ItemGroup><FrameworkReference Include=\"Microsoft.WindowsDesktop.App.WPF\" /></ItemGroup>")]
    [InlineData("<ItemGroup><Reference Include=\"System.Windows.Forms\" /></ItemGroup>")]
    [InlineData("<ItemGroup><Reference Include=\"PresentationCore\" /></ItemGroup>")]
    [InlineData("<ItemGroup><ProjectReference Include=\"..\\..\\host\\Labz.Host\\Labz.Host.csproj\" /></ItemGroup>")]
    public void The_project_check_flags_a_planted_reference(string body)
    {
        var csproj = $"<Project Sdk=\"Microsoft.NET.Sdk\">{body}</Project>";
        Assert.NotEmpty(ArchitectureRules.FindProjectViolations(csproj));
    }

    [Fact]
    public void The_project_check_accepts_a_plain_library()
    {
        const string csproj = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><UseWPF>false</UseWPF></PropertyGroup>
              <ItemGroup><PackageReference Include="JsonSchema.Net" /><ProjectReference Include="..\Labz.Core\Labz.Core.csproj" /></ItemGroup>
            </Project>
            """;
        Assert.Empty(ArchitectureRules.FindProjectViolations(csproj));
    }

    [Theory]
    [InlineData("PresentationFramework", true)]
    [InlineData("System.Windows.Forms", true)]
    [InlineData("System.Windows.Controls.Ribbon", true)]
    [InlineData("Microsoft.Web.WebView2.Core", true)]
    [InlineData("WindowsBase", true)]
    [InlineData("System.Text.Json", false)]
    [InlineData("System.WindowsRuntime.Extra", false)]
    [InlineData("Labz.Core", false)]
    public void Forbidden_names_are_matched_by_prefix(string name, bool forbidden)
    {
        Assert.Equal(forbidden, ArchitectureRules.IsForbiddenAssembly(name));
    }

    private static IEnumerable<string> CoreProjectFiles() =>
        Directory.EnumerateFiles(Path.Combine(Root, "core"), "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Labz.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Labz.sln not found.");
    }
}
