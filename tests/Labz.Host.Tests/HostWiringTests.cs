using System.Windows.Threading;

namespace Labz.Host.Tests;

public class HostWiringTests
{
    [Fact]
    public void Dialog_texts_are_pt_BR_and_filter_project_files()
    {
        Assert.Equal("Abrir projeto", Strings.OpenDialogTitle);
        Assert.Equal("Salvar projeto", Strings.SaveDialogTitle);
        Assert.Contains("*.labz.json", Strings.ProjectFileFilter, StringComparison.Ordinal);
        Assert.StartsWith("Projetos LABZ", Strings.ProjectFileFilter, StringComparison.Ordinal);
        Assert.Contains("descartá-las", Strings.DiscardQuestion, StringComparison.Ordinal);
    }

    [Fact]
    public void Published_events_reach_the_page_in_order_on_the_ui_thread()
    {
        var received = new List<(string Message, int Thread)>();
        var uiThread = 0;
        var thread = new Thread(() =>
        {
            uiThread = Environment.CurrentManagedThreadId;
            var pump = new EventPump(Dispatcher.CurrentDispatcher);
            pump.Attach(message => received.Add((message, Environment.CurrentManagedThreadId)));
            var senders = Enumerable.Range(0, 3).Select(index => Task.Run(() => pump.Publish($"m{index}"))).ToArray();
            Task.WaitAll(senders);
            pump.Publish("last");

            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));

        Assert.Equal(4, received.Count);
        Assert.Equal("last", received[^1].Message);
        Assert.All(received, item => Assert.Equal(uiThread, item.Thread));
    }

    [Fact]
    public void The_window_plugs_dialogs_autosave_and_events_into_the_core()
    {
        // The window cannot open on CI, so this guards the wiring that keeps the UI thread free.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "host", "Labz.Host", "MainWindow.xaml.cs"));
        string[] required =
        [
            "Publish = _events.Publish",
            "Dialogs = new FileDialogs(this)",
            "Autosave = new AutosaveService(DataRoot)",
            "Log = App.Log",
            "Task.Run(() => _dispatcher.AutosaveNow())",
            "AutosaveIntervalChanged +=",
            "_events.Attach(core.PostWebMessageAsString)",
        ];
        foreach (var fragment in required)
        {
            Assert.Contains(fragment, source, StringComparison.Ordinal);
        }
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
