namespace Labz.Host;

/// <summary>
/// The page may only live on the virtual host that serves the bundled web build. Every other
/// navigation, frame or new window is refused. The host name uses the reserved .example TLD so it
/// can never resolve on the internet.
/// </summary>
internal static class NavigationPolicy
{
    public const string VirtualHost = "labz.example";

    public static Uri StartUri { get; } = new($"https://{VirtualHost}/index.html");

    public static bool IsAllowed(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && IsAllowed(parsed);

    public static bool IsAllowed(Uri? uri) =>
        uri is { IsAbsoluteUri: true }
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, VirtualHost, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo);
}
