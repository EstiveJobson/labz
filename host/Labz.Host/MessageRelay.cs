using Labz.Bridge;

namespace Labz.Host;

/// <summary>
/// Passes page messages to the core off the UI thread and returns the replies. It holds no logic of
/// its own: the bridge dispatcher decides every answer.
/// </summary>
internal sealed class MessageRelay(BridgeDispatcher dispatcher)
{
    public async Task<IReadOnlyList<string>> RelayAsync(string? text)
    {
        try
        {
            return await Task.Run(() => dispatcher.Handle(text)).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The dispatcher never throws; this only keeps the window alive if that ever changes.
            App.Log.Error("relay.failed", exception);
            return [];
        }
    }
}
