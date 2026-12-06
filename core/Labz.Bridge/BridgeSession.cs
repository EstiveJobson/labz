namespace Labz.Bridge;

/// <summary>
/// Core state behind one web UI. R1 has no state-changing commands, so <see cref="Revision"/>
/// only proves that refused and read-only messages leave the state as it was.
/// </summary>
public sealed class BridgeSession
{
    /// <summary>Increments once per accepted state change.</summary>
    public long Revision { get; private set; }

    internal void MarkChanged() => Revision++;
}
