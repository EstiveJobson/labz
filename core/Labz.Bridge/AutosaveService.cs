using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Labz.Core.Project;

namespace Labz.Bridge;

/// <summary>
/// Autosave snapshots and the saved autosave interval (CORE-9, D7). A project that has a file keeps
/// its snapshots in a <c>history</c> folder next to it; one that has never been saved keeps them under
/// <c>unsaved\{project id}\history</c> in the app's data folder. Only the newest
/// <see cref="KeptSnapshots"/> of each project are kept. Nothing here throws: a failed write returns null.
/// </summary>
public sealed class AutosaveService
{
    public const int KeptSnapshots = 20;
    public const int MinMinutes = 1;
    public const int MaxMinutes = 60;
    public const int DefaultMinutes = 2;
    public const string HistoryFolder = "history";
    public const string SnapshotExtension = ".labz.json";

    private readonly TimeProvider _time;

    /// <param name="dataRoot">The app's data folder, normally <c>%LOCALAPPDATA%\LABZ</c>.</param>
    public AutosaveService(string dataRoot, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        DataRoot = dataRoot;
        _time = time ?? TimeProvider.System;
    }

    public string DataRoot { get; }

    public string SettingsPath => Path.Combine(DataRoot, "settings.json");

    /// <summary>The saved interval in minutes, or the default when there is none or it is out of range.</summary>
    public int LoadMinutes()
    {
        try
        {
            using var settings = JsonDocument.Parse(File.ReadAllText(SettingsPath, Encoding.UTF8));
            if (settings.RootElement.TryGetProperty("autosaveMinutes", out var minutes)
                && minutes.TryGetInt32(out var value)
                && value is >= MinMinutes and <= MaxMinutes)
            {
                return value;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // No settings yet, or unreadable ones: use the default.
        }

        return DefaultMinutes;
    }

    /// <summary>Saves the interval. Returns false if the settings file could not be written.</summary>
    public bool SaveMinutes(int minutes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minutes, MinMinutes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minutes, MaxMinutes);
        try
        {
            Directory.CreateDirectory(DataRoot);
            WriteAtomically(SettingsPath, JsonSerializer.Serialize(new { autosaveMinutes = minutes }));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The folder that holds a project's snapshots.</summary>
    public string HistoryDirectory(ProjectDocument project, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (projectPath is not null && Path.GetDirectoryName(Path.GetFullPath(projectPath)) is { } folder)
        {
            return Path.Combine(folder, HistoryFolder);
        }

        return Path.Combine(DataRoot, "unsaved", SafeName(project.Id), HistoryFolder);
    }

    /// <summary>Writes a snapshot of the project and drops the oldest beyond 20. Returns its path, or null on failure.</summary>
    public string? Snapshot(ProjectDocument project, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        try
        {
            var folder = HistoryDirectory(project, projectPath);
            Directory.CreateDirectory(folder);
            var prefix = Prefix(project, projectPath);
            var stamp = _time.GetLocalNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var path = Path.Combine(folder, prefix + stamp + SnapshotExtension);
            for (var copy = 2; File.Exists(path); copy++)
            {
                path = Path.Combine(folder, $"{prefix}{stamp}-{copy}{SnapshotExtension}");
            }

            WriteAtomically(path, ProjectLoader.Save(project));
            Prune(folder, prefix);
            return path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The snapshots of a project, oldest first.</summary>
    public IReadOnlyList<string> Snapshots(ProjectDocument project, string? projectPath)
    {
        var folder = HistoryDirectory(project, projectPath);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Matching(folder, Prefix(project, projectPath));
    }

    /// <summary>Writes UTF-8 text through a temporary file, so a crash never leaves half a file.</summary>
    public static void WriteAtomically(string path, string text)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    private void Prune(string folder, string prefix)
    {
        var snapshots = Matching(folder, prefix);
        foreach (var old in snapshots.Take(Math.Max(0, snapshots.Count - KeptSnapshots)))
        {
            File.Delete(old);
        }
    }

    // Only this project's snapshots: "{prefix}yyyyMMdd-HHmmss-fff[-n].labz.json", oldest first.
    private static List<string> Matching(string folder, string prefix)
    {
        var pattern = new Regex("^" + Regex.Escape(prefix) + @"\d{8}-\d{6}-\d{3}(-\d+)?\.labz\.json$", RegexOptions.CultureInvariant);
        return [.. Directory.GetFiles(folder, "*" + SnapshotExtension)
            .Where(path => pattern.IsMatch(Path.GetFileName(path)))
            .Order(StringComparer.Ordinal)];
    }

    // Snapshots of different projects can share a folder, so each file starts with its project's name.
    private static string Prefix(ProjectDocument project, string? projectPath)
    {
        var file = projectPath is null ? "projeto" : Path.GetFileName(projectPath);
        var name = file.EndsWith(SnapshotExtension, StringComparison.OrdinalIgnoreCase)
            ? file[..^SnapshotExtension.Length]
            : Path.GetFileNameWithoutExtension(file);
        return SafeName(name) + "-";
    }

    private static string SafeName(string text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string([.. text.Select(character => invalid.Contains(character) ? '_' : character)]);
        return safe.Length == 0 ? "_" : safe;
    }
}
