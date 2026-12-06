namespace Labz.Modules.Circuits.Tests;

internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Ref1Sample => Path.Combine(Root, "samples", "REF-1-solar-led", "project.labz.json");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Labz.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Labz.sln not found above the test output.");
    }
}
