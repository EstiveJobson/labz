using System.Windows;
using Labz.Bridge;
using Microsoft.Win32;

namespace Labz.Host;

/// <summary>
/// The Windows file dialogs behind <see cref="IFileDialogs"/>. The core calls these from a background
/// thread; each one runs modally on the window's UI thread and blocks the caller until it closes.
/// </summary>
internal sealed class FileDialogs(Window owner) : IFileDialogs
{
    public string? PickOpenPath() => owner.Dispatcher.Invoke(() =>
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.OpenDialogTitle,
            Filter = Strings.ProjectFileFilter,
            CheckFileExists = true,
            Multiselect = false,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    });

    public string? PickSavePath(string suggestedFileName) => owner.Dispatcher.Invoke(() =>
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.SaveDialogTitle,
            Filter = Strings.ProjectFileFilter,
            FileName = suggestedFileName,
            AddExtension = false,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    });

    public bool ConfirmDiscardChanges() => owner.Dispatcher.Invoke(() =>
        MessageBox.Show(owner, Strings.DiscardQuestion, Strings.DiscardTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            == MessageBoxResult.Yes);
}

/// <summary>
/// Sends events that are not replies, such as background solve results, to the page on the UI
/// thread without blocking the sender. Events sent before the page is ready are dropped: the page
/// asks for the whole picture when it starts.
/// </summary>
internal sealed class EventPump(System.Windows.Threading.Dispatcher ui)
{
    private Action<string>? _post;

    public void Attach(Action<string> post) => _post = post;

    public void Publish(string message) => ui.BeginInvoke(() => _post?.Invoke(message));
}
