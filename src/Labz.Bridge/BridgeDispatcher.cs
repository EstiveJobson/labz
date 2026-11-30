namespace Labz.Bridge;

/// <summary>
/// Serializes bridge work and runs it off the caller. The WPF host uses this so WebView2 stays a thin adapter.
/// </summary>
public sealed class BridgeDispatcher
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public BridgeDispatcher(EditorSession session)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public EditorSession Session { get; }

    public Task<IReadOnlyList<string>> DispatchAsync(string json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        return RunAsync(session => session.Handle(json), cancellationToken);
    }

    public async Task<IReadOnlyList<string>> RunAsync(
        Func<EditorSession, IReadOnlyList<string>> work,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => work(Session), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
