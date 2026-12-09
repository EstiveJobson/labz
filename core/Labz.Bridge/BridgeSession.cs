using System.Text.Json;
using Labz.Core.Project;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Model;

namespace Labz.Bridge;

/// <summary>
/// Core state behind one web UI: the project being edited, where it is saved, and what the web was
/// last told, so an edit can be answered with only what changed. Not thread-safe; the dispatcher
/// calls it under its lock.
/// </summary>
public sealed class BridgeSession
{
    public const int DefaultAutosaveMinutes = 2;

    private readonly CircuitsModule _module = new();
    private readonly TimeProvider _time;
    private Dictionary<string, string[]> _wiresByNet = new(StringComparer.Ordinal);
    private string _problemsJson = string.Empty;
    private string _usageJson = string.Empty;
    private DocumentView? _document;
    private HistoryView? _history;

    public BridgeSession(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Editor = new CircuitEditor(NewDocument());
    }

    /// <summary>Increments once per accepted state change.</summary>
    public long Revision { get; private set; }

    public CircuitEditor Editor { get; private set; }

    /// <summary>Where the project was last opened from or saved to; null until it has a file.</summary>
    public string? FilePath { get; private set; }

    /// <summary>True when the last save attempt failed, until the next save or open.</summary>
    public bool SaveFailed { get; set; }

    /// <summary>Autosave interval in minutes, 1 to 60.</summary>
    public int AutosaveMinutes { get; set; } = DefaultAutosaveMinutes;

    public ProjectDocument Project => Editor.Project;

    /// <summary>
    /// Replaces the project and its history, as after new or open. A net with the id "0" from an older
    /// file gets a fresh id: ground comes only from a Terra component (PR15-P2-1).
    /// </summary>
    public void Load(ProjectDocument project, string? filePath)
    {
        ArgumentNullException.ThrowIfNull(project);
        GroundNets.RenameLegacyGround(project.Modules.Circuits);
        Editor = new CircuitEditor(project);
        FilePath = filePath;
        SaveFailed = false;
    }

    /// <summary>Starts an empty project with a new id.</summary>
    public void NewProject() => Load(NewDocument(), null);

    /// <summary>Records a successful save to <paramref name="filePath"/>.</summary>
    public void MarkSaved(string filePath)
    {
        FilePath = filePath;
        SaveFailed = false;
        Editor.MarkSaved();
    }

    public ProjectDocument TestSchematicDocument(int count) =>
        TestSchematic.Create(count, Strings.TestSchematicName(count), Guid.NewGuid().ToString(), _time.GetLocalNow());

    /// <summary>The whole picture, for open, new, undo and redo. Resets what the web was told.</summary>
    internal StateChangedPayload FullState()
    {
        Revision++;
        var circuit = Editor.Circuit;
        var wires = WireRouter.RouteAll(circuit);
        _wiresByNet = wires.GroupBy(wire => wire.NetId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(wire => wire.Id).ToArray(), StringComparer.Ordinal);
        var problems = StateProjector.Problems(_module.Validate(Project));
        var usage = StateProjector.Usage(circuit);
        _problemsJson = Json(problems);
        _usageJson = Json(usage);
        _document = Document();
        _history = StateProjector.History(Editor);
        return new StateChangedPayload(
            Revision,
            null,
            _document,
            usage,
            _history,
            [.. circuit.Components.Select(StateProjector.Component).OfType<ComponentView>()],
            [.. wires.Select(StateProjector.Wire)],
            problems);
    }

    /// <summary>Only what <paramref name="scope"/> touched, plus problems, usage, document and history if they changed.</summary>
    internal StatePatchPayload Patch(EditScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Revision++;
        var circuit = Editor.Circuit;

        var components = new List<ComponentView>();
        foreach (var id in scope.Components.Distinct(StringComparer.Ordinal))
        {
            if (circuit.Components.FirstOrDefault(component => component.Id == id) is { } component
                && StateProjector.Component(component) is { } view)
            {
                components.Add(view);
            }
        }

        var wires = new List<WireView>();
        var removedWires = new List<string>();
        if (scope.Nets.Count > 0)
        {
            var index = WireRouter.Index(circuit);
            var kept = new HashSet<string>(StringComparer.Ordinal);
            var previous = new List<string>();
            foreach (var netId in scope.Nets.Distinct(StringComparer.Ordinal))
            {
                if (_wiresByNet.Remove(netId, out var old))
                {
                    previous.AddRange(old);
                }

                if (circuit.Nets.FirstOrDefault(net => net.Id == netId) is { } net)
                {
                    var routes = WireRouter.Route(net, index);
                    _wiresByNet[netId] = [.. routes.Select(route => route.Id)];
                    foreach (var route in routes)
                    {
                        kept.Add(route.Id);
                        wires.Add(StateProjector.Wire(route));
                    }
                }
            }

            removedWires.AddRange(previous.Where(id => !kept.Contains(id)).Distinct(StringComparer.Ordinal));
        }

        var problems = StateProjector.Problems(_module.Validate(Project));
        var problemsJson = Json(problems);
        var problemsChanged = problemsJson != _problemsJson;
        _problemsJson = problemsJson;

        var usage = StateProjector.Usage(circuit);
        var usageJson = Json(usage);
        var usageChanged = usageJson != _usageJson;
        _usageJson = usageJson;

        var document = Document();
        var documentChanged = _document is null || Json(document) != Json(_document);
        _document = document;

        var history = StateProjector.History(Editor);
        var historyChanged = history != _history;
        _history = history;

        return new StatePatchPayload(
            Revision,
            documentChanged ? document : null,
            usageChanged ? usage : null,
            historyChanged ? history : null,
            components.Count > 0 ? components : null,
            scope.RemovedComponents.Count > 0 ? [.. scope.RemovedComponents] : null,
            wires.Count > 0 ? wires : null,
            removedWires.Count > 0 ? removedWires : null,
            problemsChanged ? problems : null);
    }

    /// <summary>A patch with only the document view, after a save or a settings change.</summary>
    internal StatePatchPayload DocumentPatch()
    {
        Revision++;
        _document = Document();
        return new StatePatchPayload(Revision, Document: _document);
    }

    internal DocumentView Document()
    {
        var name = string.IsNullOrWhiteSpace(Project.Name) ? Strings.UntitledProject : Project.Name;
        var autosave = Strings.AutosaveEvery(AutosaveMinutes);
        var history = StateProjector.ProjectHistory(Project);
        bool? scenarios = Ref1Scenarios.Apply(Project.Id, Editor.Circuit) ? true : null;
        if (SaveFailed)
        {
            return new DocumentView(name, "failed", Strings.StatusSaveFailed, autosave, history, Project.Id, scenarios);
        }

        if (Editor.IsDirty)
        {
            return new DocumentView(name, "unsaved", Strings.StatusUnsaved, autosave, history, Project.Id, scenarios);
        }

        return FilePath is null
            ? new DocumentView(name, "unsaved", Strings.StatusNeverSaved, autosave, history, Project.Id, scenarios)
            : new DocumentView(name, "saved", Strings.StatusSaved, autosave, history, Project.Id, scenarios);
    }

    private ProjectDocument NewDocument() => new()
    {
        Id = Guid.NewGuid().ToString(),
        Name = Strings.UntitledProject,
        CreatedAt = _time.GetLocalNow(),
    };

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, BridgeJson.Options);
}
