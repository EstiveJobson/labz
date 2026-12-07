using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Labz.Bridge;

/// <summary>
/// The app's <c>settings.json</c> (autosave interval, assistant model). Each setting is written by merging
/// it into what is there, so saving one never drops another. It never holds the xAI key (AI-1).
/// </summary>
internal static class SettingsFile
{
    public const string FileName = "settings.json";

    /// <summary>The settings as written, or an empty object when there are none or they are unreadable.</summary>
    public static JsonObject Read(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Sets one value and keeps the others. Returns false if the file could not be written.</summary>
    public static bool Set(string path, string name, JsonNode? value)
    {
        try
        {
            var settings = Read(path);
            settings[name] = value;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AutosaveService.WriteAtomically(path, settings.ToJsonString());
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
