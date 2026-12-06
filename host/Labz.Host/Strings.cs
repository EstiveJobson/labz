using System.Globalization;
using System.Resources;

namespace Labz.Host;

/// <summary>User-facing pt-BR messages of the host window, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Host.Strings", typeof(Strings).Assembly);

    public static string WebView2Missing => Get(nameof(WebView2Missing));

    public static string WebBuildMissing => Get(nameof(WebBuildMissing));

    public static string WebViewFailed => Get(nameof(WebViewFailed));

    public static string WebViewCrashed => Get(nameof(WebViewCrashed));

    public static string OpenDialogTitle => Get(nameof(OpenDialogTitle));

    public static string SaveDialogTitle => Get(nameof(SaveDialogTitle));

    public static string ProjectFileFilter => Get(nameof(ProjectFileFilter));

    public static string DiscardTitle => Get(nameof(DiscardTitle));

    public static string DiscardQuestion => Get(nameof(DiscardQuestion));

    private static string Get(string name) =>
        Resources.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Missing string resource '{name}'.");
}
