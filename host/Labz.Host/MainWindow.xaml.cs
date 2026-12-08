using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Labz.Bridge;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Labz.Host;

/// <summary>
/// The thin shell: one WebView2 that shows the bundled web build and relays its messages to the core.
/// </summary>
public partial class MainWindow : Window
{
    private const string WebView2DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private readonly BridgeDispatcher _dispatcher;
    private readonly MessageRelay _relay;
    private readonly EventPump _events;
    private readonly DispatcherTimer _autosaveTimer = new();

    public MainWindow()
    {
        InitializeComponent();
        _events = new EventPump(Dispatcher);
        _dispatcher = new BridgeDispatcher(new BridgeOptions
        {
            Publish = _events.Publish,
            Dialogs = new FileDialogs(this),
            Autosave = new AutosaveService(DataRoot),
            Log = App.Log,

            // The real xAI service, the key protected by DPAPI, or XAI_API_KEY. Tests pass fakes instead.
            Assistant = new AssistantOptions
            {
                Handler = new System.Net.Http.SocketsHttpHandler(),
                DataRoot = DataRoot,
                Protector = new DpapiProtector(),
                ReadEnvironment = Environment.GetEnvironmentVariable,
            },
        });
        _relay = new MessageRelay(_dispatcher);
        App.Crashes.Dispatcher = _dispatcher;

        // The tick only starts the snapshot: the core may be busy behind a file dialog, and the
        // UI thread must never wait for it.
        _autosaveTimer.Interval = TimeSpan.FromMinutes(_dispatcher.Session.AutosaveMinutes);
        _autosaveTimer.Tick += (_, _) => _ = Task.Run(() => _dispatcher.AutosaveNow());
        _dispatcher.AutosaveIntervalChanged += (_, _) => Dispatcher.BeginInvoke(() =>
            _autosaveTimer.Interval = TimeSpan.FromMinutes(_dispatcher.Session.AutosaveMinutes));
        _autosaveTimer.Start();

        Loaded += OnLoaded;
        Closing += (_, _) => _ = Task.Run(() => _dispatcher.AutosaveNow()).Wait(TimeSpan.FromSeconds(2));

        // A simulation still running gets a bounded time to halt; ngspice is never unloaded under it.
        Closed += (_, _) => _dispatcher.Shutdown(TimeSpan.FromSeconds(2));
    }

    /// <summary>The app's data folder: settings, unsaved snapshots and the WebView2 profile.</summary>
    internal static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LABZ");

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (!File.Exists(Path.Combine(webRoot, "index.html")))
            {
                ShowMessage(Strings.WebBuildMissing);
                return;
            }

            try
            {
                _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                ShowMessage(Strings.WebView2Missing, WebView2DownloadUrl);
                return;
            }

            var userData = Path.Combine(DataRoot, "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, userData);
            var webView = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0xF4, 0xF7, 0xFB) };
            Host.Children.Add(webView);
            await webView.EnsureCoreWebView2Async(environment);

            var core = webView.CoreWebView2;
            Harden(core);
            core.SetVirtualHostNameToFolderMapping(
                NavigationPolicy.VirtualHost, webRoot, CoreWebView2HostResourceAccessKind.Deny);
            core.WebMessageReceived += OnWebMessageReceived;
            _events.Attach(core.PostWebMessageAsString);
            core.ProcessFailed += (_, args) =>
            {
                App.Log.Event("webview.process_failed." + args.ProcessFailedKind.ToString().ToLowerInvariant());
                _ = Task.Run(() => _dispatcher.AutosaveNow(force: true));
                ShowMessage(Strings.WebViewCrashed);
            };
            core.Navigate(NavigationPolicy.StartUri.AbsoluteUri);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowMessage(Strings.WebView2Missing, WebView2DownloadUrl);
        }
        catch (Exception exception)
        {
            App.Log.Error("webview.start.failed", exception);
            ShowMessage(Strings.WebViewFailed);
        }
    }

    private static void Harden(CoreWebView2 core)
    {
        var settings = core.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = true;
        settings.IsStatusBarEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
#if !DEBUG
        // Release builds behave like an app, not a browser: no devtools (F12), no context menu,
        // no browser shortcuts such as reload or find.
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
#endif

        core.NavigationStarting += (_, args) =>
        {
            if (!NavigationPolicy.IsAllowed(args.Uri))
            {
                args.Cancel = true;
            }
        };
        core.FrameNavigationStarting += (_, args) =>
        {
            if (!NavigationPolicy.IsAllowed(args.Uri))
            {
                args.Cancel = true;
            }
        };
        core.NewWindowRequested += (_, args) => args.Handled = true;
        core.DownloadStarting += (_, args) => args.Cancel = true;
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            if (sender is not CoreWebView2 core || !NavigationPolicy.IsAllowed(args.Source))
            {
                return;
            }

            string? text;
            try
            {
                text = args.TryGetWebMessageAsString();
            }
            catch (ArgumentException)
            {
                // The page posted an object instead of a string; let the core judge the raw JSON.
                text = args.WebMessageAsJson;
            }

            var replies = await _relay.RelayAsync(text);
            await Dispatcher.InvokeAsync(() =>
            {
                foreach (var reply in replies)
                {
                    core.PostWebMessageAsString(reply);
                }
            });
        }
        catch (Exception exception)
        {
            App.Log.Error("webview.message.failed", exception);
        }
    }

    private void ShowMessage(string message, string? link = null)
    {
        var text = new TextBlock
        {
            Margin = new Thickness(32),
            FontSize = 16,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x1F, 0x33)),
        };
        text.Inlines.Add(new Run(message));
        if (link is not null)
        {
            var hyperlink = new Hyperlink(new Run(link)) { NavigateUri = new Uri(link) };
            hyperlink.RequestNavigate += (_, args) =>
            {
                Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true });
                args.Handled = true;
            };
            text.Inlines.Add(new LineBreak());
            text.Inlines.Add(new LineBreak());
            text.Inlines.Add(hyperlink);
        }

        Host.Children.Clear();
        Host.Children.Add(text);
    }
}
