using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace Labz.Architecture.Tests;

/// <summary>
/// CORE-7: nothing under core/ (including the bridge and contract assemblies) may reference WPF,
/// WinForms, System.Windows or WebView2. Only host/ may.
/// </summary>
internal static class ArchitectureRules
{
    private static readonly string[] ForbiddenAssemblyPrefixes =
    [
        "PresentationFramework",
        "PresentationCore",
        "PresentationUI",
        "WindowsBase",
        "System.Xaml",
        "System.Windows",
        "System.Windows.Forms",
        "UIAutomation",
        "ReachFramework",
        "System.Printing",
        "Microsoft.Web.WebView2",
        "Microsoft.WindowsDesktop",
    ];

    public static bool IsForbiddenAssembly(string name) =>
        ForbiddenAssemblyPrefixes.Any(prefix =>
            name.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase));

    /// <summary>Checks a project file for settings or references that pull in a Windows UI stack.</summary>
    public static IReadOnlyList<string> FindProjectViolations(string csprojXml)
    {
        var document = XDocument.Parse(csprojXml);
        var violations = new List<string>();
        foreach (var element in document.Descendants())
        {
            var name = element.Name.LocalName;
            var value = element.Value.Trim();
            var include = (string?)element.Attribute("Include") ?? string.Empty;
            switch (name)
            {
                case "UseWPF" or "UseWindowsForms" or "UseWinUI" when value.Equals("true", StringComparison.OrdinalIgnoreCase):
                    violations.Add($"{name} is true");
                    break;
                case "TargetFramework" or "TargetFrameworks" when value.Contains("-windows", StringComparison.OrdinalIgnoreCase):
                    violations.Add($"{name} '{value}' targets Windows");
                    break;
                case "PackageReference" or "Reference" or "FrameworkReference" when IsForbiddenAssembly(include):
                    violations.Add($"{name} '{include}'");
                    break;
                case "ProjectReference" when include.Replace('\\', '/').Contains("/host/", StringComparison.OrdinalIgnoreCase):
                    violations.Add($"ProjectReference '{include}' points into host/");
                    break;
            }
        }

        return violations;
    }

    /// <summary>
    /// Reads the compiled assembly's references and follows the ones that sit next to it (core and
    /// package assemblies), so an indirect reference is caught too.
    /// </summary>
    public static IReadOnlyList<string> FindAssemblyViolations(string assemblyPath)
    {
        var directory = Path.GetDirectoryName(assemblyPath)!;
        var violations = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Path, string Chain)>();
        queue.Enqueue((assemblyPath, Path.GetFileNameWithoutExtension(assemblyPath)));

        while (queue.Count > 0)
        {
            var (path, chain) = queue.Dequeue();
            if (!visited.Add(path))
            {
                continue;
            }

            foreach (var reference in ReadReferences(path))
            {
                if (IsForbiddenAssembly(reference))
                {
                    violations.Add($"{chain} -> {reference}");
                    continue;
                }

                var local = Path.Combine(directory, reference + ".dll");
                if (File.Exists(local))
                {
                    queue.Enqueue((local, $"{chain} -> {reference}"));
                }
            }
        }

        return violations;
    }

    private static IEnumerable<string> ReadReferences(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            return [];
        }

        var reader = pe.GetMetadataReader();
        return reader.AssemblyReferences
            .Select(handle => reader.GetString(reader.GetAssemblyReference(handle).Name))
            .ToList();
    }
}
