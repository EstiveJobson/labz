namespace Labz.Bridge;

/// <summary>Constants of the versioned message contract in <c>schemas/bridge.v1.json</c>.</summary>
public static class BridgeContract
{
    /// <summary>Envelope version (<c>v</c>) this core speaks.</summary>
    public const int Version = 1;

    /// <summary>Largest message accepted, in UTF-8 bytes. Shared with the web in <c>schemas/bridge.limits.json</c>.</summary>
    public const int MaxMessageBytes = 64 * 1024;

    /// <summary>Longest typed value of setParam and setUsage (<c>text</c>) the schema allows.</summary>
    public const int MaxTypedText = 200;

    /// <summary>Longest typed simulation setting (start, stop, step, …) the schema allows.</summary>
    public const int MaxSettingText = 40;

    /// <summary>Longest message id allowed by the schema.</summary>
    public const int MaxIdLength = 64;

    /// <summary>Message types the web UI may send to the core.</summary>
    public static IReadOnlyList<string> Commands { get; } =
    [
        MessageTypes.Ping,
        MessageTypes.AddComponent,
        MessageTypes.MoveComponent,
        MessageTypes.RotateComponent,
        MessageTypes.DeleteComponent,
        MessageTypes.ConnectPins,
        MessageTypes.DeleteWire,
        MessageTypes.SetParam,
        MessageTypes.SetUsage,
        MessageTypes.SetScenario,
        MessageTypes.Undo,
        MessageTypes.Redo,
        MessageTypes.RequestState,
        MessageTypes.NewProject,
        MessageTypes.OpenProject,
        MessageTypes.SaveProject,
        MessageTypes.RequestSolve,
        MessageTypes.CancelSolve,
        MessageTypes.SetAutosaveInterval,
        MessageTypes.GenerateTestSchematic,
        MessageTypes.SummarizeDiagnostics,
        MessageTypes.ReportUiError,
        MessageTypes.RequestSimulation,
        MessageTypes.CancelSimulation,
        MessageTypes.RequestAssistantStatus,
        MessageTypes.SetAssistantSettings,
        MessageTypes.AskAssistant,
        MessageTypes.CancelAssistant,
        MessageTypes.DecideProposal,
    ];

    /// <summary>Message types the core sends to the web UI.</summary>
    public static IReadOnlyList<string> Events { get; } =
    [
        MessageTypes.Pong,
        MessageTypes.Error,
        MessageTypes.StateChanged,
        MessageTypes.StatePatch,
        MessageTypes.SolveResult,
        MessageTypes.SolveStatus,
        MessageTypes.DiagnosticsSummary,
        MessageTypes.SimulationProgress,
        MessageTypes.SimulationResult,
        MessageTypes.AssistantStatus,
        MessageTypes.AssistantProgress,
        MessageTypes.AssistantReply,
        MessageTypes.ProposalUpdated,
    ];

    /// <summary>Every message type in the contract.</summary>
    public static IReadOnlyList<string> AllTypes { get; } = [.. Commands, .. Events];

    public static bool IsCommand(string type) => Commands.Contains(type, StringComparer.Ordinal);

    public static bool IsKnown(string type) => AllTypes.Contains(type, StringComparer.Ordinal);
}

/// <summary>Message type names.</summary>
public static class MessageTypes
{
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string Error = "error";

    // Editor commands (R3).
    public const string AddComponent = "addComponent";
    public const string MoveComponent = "moveComponent";
    public const string RotateComponent = "rotateComponent";
    public const string DeleteComponent = "deleteComponent";
    public const string ConnectPins = "connectPins";
    public const string DeleteWire = "deleteWire";
    public const string SetParam = "setParam";
    public const string SetUsage = "setUsage";
    public const string SetScenario = "setScenario";
    public const string Undo = "undo";
    public const string Redo = "redo";
    public const string RequestState = "requestState";
    public const string NewProject = "newProject";
    public const string OpenProject = "openProject";
    public const string SaveProject = "saveProject";
    public const string RequestSolve = "requestSolve";
    public const string CancelSolve = "cancelSolve";
    public const string SetAutosaveInterval = "setAutosaveInterval";
    public const string GenerateTestSchematic = "generateTestSchematic";
    public const string SummarizeDiagnostics = "summarizeDiagnostics";

    // Hardening (R4).
    public const string ReportUiError = "reportUiError";

    // Simulation (R5).
    public const string RequestSimulation = "requestSimulation";
    public const string CancelSimulation = "cancelSimulation";
    public const string SimulationProgress = "simulationProgress";
    public const string SimulationResult = "simulationResult";

    // Assistant (R6).
    public const string RequestAssistantStatus = "requestAssistantStatus";
    public const string SetAssistantSettings = "setAssistantSettings";
    public const string AskAssistant = "askAssistant";
    public const string CancelAssistant = "cancelAssistant";
    public const string DecideProposal = "decideProposal";
    public const string AssistantStatus = "assistantStatus";
    public const string AssistantProgress = "assistantProgress";
    public const string AssistantReply = "assistantReply";
    public const string ProposalUpdated = "proposalUpdated";

    // Editor events (R3).
    public const string StateChanged = "stateChanged";
    public const string StatePatch = "statePatch";
    public const string SolveResult = "solveResult";
    public const string SolveStatus = "solveStatus";
    public const string DiagnosticsSummary = "diagnosticsSummary";
}

/// <summary>Error codes carried by the <c>error</c> event.</summary>
public static class ErrorCodes
{
    public const string MalformedJson = "malformed_json";
    public const string UnknownType = "unknown_type";
    public const string WrongVersion = "wrong_version";
    public const string SchemaInvalid = "schema_invalid";
    public const string InvalidAction = "invalid_action";

    public static IReadOnlyList<string> All { get; } =
        [MalformedJson, UnknownType, WrongVersion, SchemaInvalid, InvalidAction];
}
