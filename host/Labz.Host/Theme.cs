using System.Windows.Media;

namespace Labz.Host;

/// <summary>
/// The host's few colours, from <c>docs/design/tokens.css</c>: the window and WebView2 background
/// before the page paints (<c>--lz-color-bg</c>), so opening LABZ no longer flashes a light window
/// before the black editor shows (PR15-P3-10), and the text and link of a message the host shows
/// itself, such as a missing WebView2 Runtime (<c>--lz-color-text-1</c>, <c>--lz-color-accent</c>).
/// </summary>
public static class Theme
{
    /// <summary><c>--lz-color-bg</c>.</summary>
    public const string BackgroundHex = "#000000";

    /// <summary><c>--lz-color-text-1</c>.</summary>
    public const string TextHex = "#EDEDED";

    /// <summary><c>--lz-color-accent</c>.</summary>
    public const string LinkHex = "#4D9FFF";

    /// <summary>The window background, used by <c>MainWindow.xaml</c>.</summary>
    public static SolidColorBrush BackgroundBrush { get; } = Brush(BackgroundHex);

    public static SolidColorBrush TextBrush { get; } = Brush(TextHex);

    public static SolidColorBrush LinkBrush { get; } = Brush(LinkHex);

    /// <summary>The WebView2 background until the page draws its own.</summary>
    public static System.Drawing.Color BackgroundColor { get; } = System.Drawing.ColorTranslator.FromHtml(BackgroundHex);

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
