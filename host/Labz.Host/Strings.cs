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

    private static string Get(string name) =>
        Resources.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Missing string resource '{name}'.");
}
