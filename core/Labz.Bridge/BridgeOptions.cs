using Labz.Core.Logging;
using Labz.Core.Modules;
using Labz.Modules.Circuits.Model;

namespace Labz.Bridge;

/// <summary>
/// The file dialogs the host shows. The core asks for a path and does the reading and writing
/// itself; the host only shows the dialog (G3). Called on a background thread; an implementation
/// marshals to its UI thread and blocks until the person answers.
/// </summary>
public interface IFileDialogs
{
    /// <summary>The project file to open, or null if the person cancelled.</summary>
    string? PickOpenPath();

    /// <summary>Where to save the project, or null if the person cancelled.</summary>
    string? PickSavePath(string suggestedFileName);

    /// <summary>True if the person agrees to drop unsaved changes (before new or open).</summary>
    bool ConfirmDiscardChanges();
}

/// <summary>What the host plugs into the dispatcher. Everything is optional; tests leave most of it out.</summary>
public sealed class BridgeOptions
{
    public BridgeSession? Session { get; init; }

    /// <summary>Sends events that are not replies, such as background solve results. Null turns background solving off.</summary>
    public Action<string>? Publish { get; init; }

    public TimeSpan? SolveDelay { get; init; }

    /// <summary>Null means open and save from files are not available.</summary>
    public IFileDialogs? Dialogs { get; init; }

    /// <summary>Null means no autosave snapshots and no saved settings.</summary>
    public AutosaveService? Autosave { get; init; }

    /// <summary>Where events and failures are recorded (PKG-2). Null keeps no log.</summary>
    public ILog? Log { get; init; }

    /// <summary>Where ngspice.dll is. Null uses the copy next to the app (native/ngspice/x64).</summary>
    public string? NgspicePath { get; init; }

    /// <summary>What the Grok assistant needs (R6). Null turns the assistant off; everything else still works.</summary>
    public AssistantOptions? Assistant { get; init; }

    // Tests stand in for a slow solve and for an unexpected exception.
    internal Func<CircuitModel, CancellationToken, ModuleCalculation>? Calculate { get; init; }

    internal Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? FaultInjection { get; init; }

    // Tests stand in for ngspice.
    internal SimulationService.Simulate? Simulate { get; init; }
}
