using System.Diagnostics;
using System.Text.Json;

namespace Labz.Architecture.Tests;

/// <summary>
/// CORE-7 on the project as MSBuild evaluates it: properties set through <c>$(X)</c>, imported
/// <c>.props</c> or <c>.targets</c> files and <c>Directory.Build.props</c> or <c>Directory.Build.targets</c>
/// are all resolved, which the literal csproj scan in <see cref="ArchitectureRules"/> cannot see.
/// </summary>
internal static class EvaluatedProjectRules
{
    /// <summary>The configurations every project is evaluated in: a condition on one of them must not hide a UI reference (PR15-P3-6).</summary>
    public static readonly string[] Configurations = ["Debug", "Release"];

    private static readonly string[] Properties = ["UseWPF", "UseWindowsForms", "UseWinUI", "TargetFramework", "TargetFrameworks"];
    private static readonly string[] Items = ["PackageReference", "FrameworkReference", "Reference", "ProjectReference"];

    /// <summary>A project's evaluated properties and items (identity and full path).</summary>
    public sealed record EvaluatedProject(
        IReadOnlyDictionary<string, string> Properties,
        IReadOnlyDictionary<string, IReadOnlyList<(string Identity, string FullPath)>> Items);

    /// <summary>Evaluates the project in <paramref name="configuration"/> with <c>dotnet msbuild -getProperty -getItem</c>. No target runs.</summary>
    public static EvaluatedProject Evaluate(string projectPath, string configuration = "Debug")
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(projectPath)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("msbuild");
        start.ArgumentList.Add(projectPath);
        start.ArgumentList.Add("-nologo");
        start.ArgumentList.Add("-p:Configuration=" + configuration);
        foreach (var property in Properties)
        {
            start.ArgumentList.Add("-getProperty:" + property);
        }

        foreach (var item in Items)
        {
            start.ArgumentList.Add("-getItem:" + item);
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";

        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        var errorTask = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"dotnet msbuild timed out on {projectPath}.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet msbuild failed on {projectPath}:\n{output}\n{errorTask.Result}");
        }

        using var json = JsonDocument.Parse(output);
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in json.RootElement.GetProperty("Properties").EnumerateObject())
        {
            properties[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        var items = new Dictionary<string, IReadOnlyList<(string, string)>>(StringComparer.Ordinal);
        foreach (var item in json.RootElement.GetProperty("Items").EnumerateObject())
        {
            items[item.Name] = item.Value.EnumerateArray()
                .Select(entry => (Text(entry, "Identity"), Text(entry, "FullPath")))
                .ToList();
        }

        return new EvaluatedProject(properties, items);
    }

    /// <summary>Applies the CORE-7 rules to the evaluated values.</summary>
    public static IReadOnlyList<string> FindViolations(EvaluatedProject project)
    {
        var violations = new List<string>();
        foreach (var name in new[] { "UseWPF", "UseWindowsForms", "UseWinUI" })
        {
            if (project.Properties.TryGetValue(name, out var value) && value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                violations.Add($"{name} evaluates to true");
            }
        }

        foreach (var name in new[] { "TargetFramework", "TargetFrameworks" })
        {
            if (project.Properties.TryGetValue(name, out var value) && value.Contains("-windows", StringComparison.OrdinalIgnoreCase))
            {
                violations.Add($"{name} evaluates to '{value}', which targets Windows");
            }
        }

        foreach (var name in new[] { "PackageReference", "FrameworkReference", "Reference" })
        {
            foreach (var (identity, _) in project.Items.GetValueOrDefault(name) ?? [])
            {
                // A Reference may carry a strong name: "System.Windows.Forms, Version=...".
                var assembly = identity.Split(',')[0].Trim();
                if (ArchitectureRules.IsForbiddenAssembly(assembly))
                {
                    violations.Add($"{name} '{identity}'");
                }
            }
        }

        foreach (var (identity, fullPath) in project.Items.GetValueOrDefault("ProjectReference") ?? [])
        {
            var segments = fullPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Contains("host", StringComparer.OrdinalIgnoreCase))
            {
                violations.Add($"ProjectReference '{identity}' points into host/");
            }
        }

        return violations;
    }

    private static string Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;
}
