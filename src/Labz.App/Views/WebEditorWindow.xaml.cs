using System.IO;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using Labz.App.Resources;
using Labz.Bridge;
using Labz.Core.Project;
using Labz.Modules.Circuits;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Labz.App.Views;

public partial class WebEditorWindow : Window
{
    private readonly BridgeDispatcher _dispatcher;
    private readonly Func<ProjectDocument> _copyCurrent;
    private readonly IUserDialogs _dialogs;
    private readonly TimeProvider _clock;
    private WebView2? _browser;

    public WebEditorWindow(
        ProjectDocument initial,
        int significantDigits,
        Func<ProjectDocument> copyCurrent,
        IUserDialogs dialogs,
        TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(copyCurrent);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(clock);

        var session = EditorSession.FromDocument(initial, clock);
        session.SignificantDigits = significantDigits;
        _dispatcher = new BridgeDispatcher(session);
        _copyCurrent = copyCurrent;
        _dialogs = dialogs;
        _clock = clock;

        OpenCommand = new AsyncRelayCommand(OpenAsync);
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        SaveAsCommand = new AsyncRelayCommand(SaveAsAsync);
        OpenCopyCommand = new AsyncRelayCommand(OpenCopyAsync);
        OpenRef1Command = new AsyncRelayCommand(OpenRef1Async);
        GenerateCommand = new AsyncRelayCommand(GenerateAsync);

        Title = Strings.WebEditorTitle;
        DataContext = this;
        InitializeComponent();
    }

    public string FileMenu => Strings.WebFile;

    public string OpenLabel => Strings.OpenProject;

    public string SaveLabel => Strings.Save;

    public string SaveAsLabel => Strings.SaveAs;

    public string OpenCopyLabel => Strings.WebOpenCopy;

    public string OpenRef1Label => Strings.OpenRef1;

    public string GenerateLabel => Strings.WebGenerate500;

    public IAsyncRelayCommand OpenCommand { get; }

    public IAsyncRelayCommand SaveCommand { get; }

    public IAsyncRelayCommand SaveAsCommand { get; }

    public IAsyncRelayCommand OpenCopyCommand { get; }

    public IAsyncRelayCommand OpenRef1Command { get; }

    public IAsyncRelayCommand GenerateCommand { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "web");
        if (!File.Exists(Path.Combine(root, "index.html")))
        {
            ShowMessage(Strings.WebEditorNotBuilt);
            return;
        }

        try
        {
            var browser = new WebView2();
            Host.Children.Add(browser);
            await browser.EnsureCoreWebView2Async();
            _browser = browser;
            browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                AppHost,
                root,
                CoreWebView2HostResourceAccessKind.Deny);
            LockToAppOrigin(browser.CoreWebView2);
            browser.CoreWebView2.WebMessageReceived += OnWebMessage;
            browser.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess && IsAppOrigin(browser.CoreWebView2.Source))
                {
                    Post([_dispatcher.Session.StateChangedEvent()]);
                }
            };
            browser.CoreWebView2.Navigate(AppOrigin);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowMessage(Strings.WebView2Missing);
        }
        catch (Exception)
        {
            ShowMessage(Strings.WebEditorFailed);
        }
    }

    private async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (!IsAppOrigin(args.Source))
        {
            return;
        }

        string json;
        try
        {
            json = args.WebMessageAsJson;
        }
        catch (Exception)
        {
            return;
        }

        IReadOnlyList<string> events;
        try
        {
            events = await _dispatcher.DispatchAsync(json);
        }
        catch (Exception)
        {
            events =
            [
                EditorSession.ErrorEvent(
                    BridgeReader.TryReadReplyId(json),
                    BridgeKinds.InvalidAction,
                    EditorSession.ActionFailedMessage),
            ];
        }

        try
        {
            await Dispatcher.InvokeAsync(() => Post(events));
        }
        catch (Exception)
        {
            // The window can close while a command is still running.
        }
    }

    private async Task OpenAsync()
    {
        var folder = _dialogs.ChooseFolder(Strings.ChooseFolder);
        if (folder is null)
        {
            return;
        }

        try
        {
            var events = await _dispatcher.RunAsync(session =>
            {
                var opened = ProjectStore.Open(folder);
                if (opened.Document is null)
                {
                    throw new InvalidOperationException(opened.Error ?? Strings.WebEditorFailed);
                }

                session.LoadDocument(opened.Document, folder);
                return [session.StateChangedEvent()];
            });
            await Dispatcher.InvokeAsync(() => Post(events));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            await Dispatcher.InvokeAsync(() => _dialogs.Alert(Shown(exception, Strings.OpenFailed)));
        }
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(_dispatcher.Session.Folder))
        {
            await SaveAsAsync();
            return;
        }

        var folder = _dispatcher.Session.Folder;
        await SaveToAsync(folder);
    }

    private async Task SaveAsAsync()
    {
        var folder = _dialogs.ChooseFolder(Strings.ChooseFolder);
        if (folder is null)
        {
            return;
        }

        await SaveToAsync(folder);
    }

    private async Task SaveToAsync(string folder)
    {
        try
        {
            var events = await _dispatcher.RunAsync(session =>
            {
                session.Save(folder);
                return [session.StateChangedEvent()];
            });
            await Dispatcher.InvokeAsync(() => Post(events));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await Dispatcher.InvokeAsync(() => _dialogs.Alert(Strings.SaveFailed));
        }
    }

    private Task OpenCopyAsync() => LoadDocumentAsync(_copyCurrent(), folder: null);

    private Task OpenRef1Async()
    {
        var document = Ref1Sample.Load();
        return LoadDocumentAsync(document, folder: null);
    }

    private Task GenerateAsync() =>
        LoadDocumentAsync(StressSchematic.Create(_clock), folder: null);

    private async Task LoadDocumentAsync(ProjectDocument document, string? folder)
    {
        try
        {
            var events = await _dispatcher.RunAsync(session =>
            {
                session.LoadDocument(document, folder);
                return [session.StateChangedEvent()];
            });
            await Dispatcher.InvokeAsync(() => Post(events));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            await Dispatcher.InvokeAsync(() => _dialogs.Alert(Shown(exception, Strings.WebEditorFailed)));
        }
    }

    private static string Shown(Exception exception, string fallback)
    {
        var message = EditorSession.ForDisplay(exception.Message);
        return message == EditorSession.ActionFailedMessage ? fallback : message;
    }

    private void Post(IReadOnlyList<string> events)
    {
        if (_browser?.CoreWebView2 is null)
        {
            return;
        }

        foreach (var message in events)
        {
            _browser.CoreWebView2.PostWebMessageAsJson(message);
        }
    }

    private const string AppHost = "labz.app";

    private const string AppOrigin = "https://labz.app/index.html";

    private static void LockToAppOrigin(CoreWebView2 core)
    {
        core.NavigationStarting += (_, args) =>
        {
            if (!IsAppOrigin(args.Uri))
            {
                args.Cancel = true;
            }
        };
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
        };
#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
#endif
    }

    private static bool IsAppOrigin(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        return parsed.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
            && parsed.Host.Equals(AppHost, StringComparison.OrdinalIgnoreCase);
    }

    private void ShowMessage(string message)
    {
        Host.Children.Clear();
        _browser = null;
        Host.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
            FontSize = 16,
        });
    }
}
