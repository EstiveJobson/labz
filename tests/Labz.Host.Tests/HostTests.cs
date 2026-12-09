using System.Text.Json.Nodes;
using Labz.Bridge;

namespace Labz.Host.Tests;

public class HostTests
{
    // FND-6 (CI part): the relay hands a page message to the core and returns the core's reply.
    [Fact]
    public async Task Relay_returns_pong_for_ping()
    {
        var relay = new MessageRelay(new BridgeDispatcher());

        var replies = await relay.RelayAsync("""{ "v": 1, "type": "ping", "id": "web-1", "payload": {} }""");

        var reply = JsonNode.Parse(Assert.Single(replies))!;
        Assert.Equal("pong", reply["type"]!.GetValue<string>());
        Assert.Equal("web-1", reply["replyTo"]!.GetValue<string>());
    }

    [Fact]
    public async Task Relay_returns_an_error_event_for_a_malformed_message()
    {
        var relay = new MessageRelay(new BridgeDispatcher());

        var replies = await relay.RelayAsync("{ nope");

        var reply = JsonNode.Parse(Assert.Single(replies))!;
        Assert.Equal("error", reply["type"]!.GetValue<string>());
        Assert.Equal("malformed_json", reply["payload"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Host_messages_are_pt_BR()
    {
        Assert.Contains("WebView2 Runtime", Strings.WebView2Missing, StringComparison.Ordinal);
        Assert.Contains("não está instalado", Strings.WebView2Missing, StringComparison.Ordinal);
        Assert.Contains("não foi encontrada", Strings.WebBuildMissing, StringComparison.Ordinal);
        Assert.Contains("Não foi possível", Strings.WebViewFailed, StringComparison.Ordinal);
        Assert.Contains("parou de responder", Strings.WebViewCrashed, StringComparison.Ordinal);
    }

    // FND-5 (CI part): the host output carries the bundled web build it serves offline.
    [Fact]
    public void The_web_build_is_copied_into_the_host_output()
    {
        var root = RepoRoot();
        var dist = Path.Combine(root, "web", "dist", "index.html");
        var onCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        Assert.SkipWhen(!onCi && !File.Exists(dist), "web/dist is not built; run npm run build in web/.");

        Assert.True(File.Exists(dist), "web/dist/index.html must exist on CI.");
        var copied = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
        Assert.True(File.Exists(copied), $"{copied} is missing.");
        Assert.Equal(File.ReadAllText(dist), File.ReadAllText(copied));
    }

    [Fact]
    public void The_window_applies_the_hardening_settings()
    {
        // A cheap guard against losing a setting in a refactor. The behaviour is checked on the notebook.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "host", "Labz.Host", "MainWindow.xaml.cs"));
        string[] required =
        [
            "#if !DEBUG",
            "AreDevToolsEnabled = false",
            "AreDefaultContextMenusEnabled = false",
            "AreBrowserAcceleratorKeysEnabled = false",
            "AreHostObjectsAllowed = false",
            "NavigationStarting +=",
            "FrameNavigationStarting +=",
            "NewWindowRequested +=",
            "CoreWebView2HostResourceAccessKind.Deny",
            "WebView2RuntimeNotFoundException",
        ];
        foreach (var fragment in required)
        {
            Assert.Contains(fragment, source, StringComparison.Ordinal);
        }
    }

    // PR15-P3-10: the window and WebView2 were #F4F7FB, so LABZ flashed light before the black editor painted.
    [Fact]
    public void The_host_colours_are_the_design_tokens()
    {
        var tokens = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "design", "tokens.css"));
        string Token(string name) => System.Text.RegularExpressions.Regex.Match(tokens, $@"--{name}:\s*(#[0-9a-fA-F]{{6}})").Groups[1].Value;

        Assert.Equal(Theme.BackgroundHex, Token("lz-color-bg"), ignoreCase: true);
        Assert.Equal(Theme.TextHex, Token("lz-color-text-1"), ignoreCase: true);
        Assert.Equal(Theme.LinkHex, Token("lz-color-accent"), ignoreCase: true);

        var brush = Theme.BackgroundBrush.Color;
        Assert.Equal((brush.R, brush.G, brush.B), (Theme.BackgroundColor.R, Theme.BackgroundColor.G, Theme.BackgroundColor.B));
        Assert.Equal(255, Theme.BackgroundColor.A);
    }

    [Fact]
    public void The_window_and_webview_use_the_shared_background()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "host", "Labz.Host", "MainWindow.xaml"));
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "host", "Labz.Host", "MainWindow.xaml.cs"));

        Assert.Contains("Background=\"{x:Static local:Theme.BackgroundBrush}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("DefaultBackgroundColor = Theme.BackgroundColor", code, StringComparison.Ordinal);
        Assert.DoesNotMatch("#[0-9A-Fa-f]{6}", xaml);
        Assert.DoesNotContain("FromArgb(", code, StringComparison.Ordinal);
        Assert.DoesNotContain("FromRgb(", code, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Labz.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Labz.sln not found.");
    }
}
