/* Generated from schemas/bridge.v1.json by web/scripts/gen-types.mjs. Do not edit. */

/**
 * LABZ message contract v1 between the web UI and the C# core. Commands go from the web UI to the core; events go from the core to the web UI.
 */
export type BridgeMessage =
  | PingCommand
  | AddComponentCommand
  | MoveComponentCommand
  | RotateComponentCommand
  | DeleteComponentCommand
  | ConnectPinsCommand
  | DeleteWireCommand
  | SetParamCommand
  | SetUsageCommand
  | SetScenarioCommand
  | UndoCommand
  | RedoCommand
  | RequestStateCommand
  | NewProjectCommand
  | OpenProjectCommand
  | SaveProjectCommand
  | RequestSolveCommand
  | CancelSolveCommand
  | SetAutosaveIntervalCommand
  | GenerateTestSchematicCommand
  | SummarizeDiagnosticsCommand
  | ReportUiErrorCommand
  | RequestSimulationCommand
  | CancelSimulationCommand
  | RequestAssistantStatusCommand
  | SetAssistantSettingsCommand
  | AskAssistantCommand
  | CancelAssistantCommand
  | DecideProposalCommand
  | PongEvent
  | CoreErrorEvent
  | StateChangedEvent
  | StatePatchEvent
  | SolveResultEvent
  | SolveStatusEvent
  | DiagnosticsSummaryEvent
  | SimulationProgressEvent
  | SimulationResultEvent
  | AssistantStatusEvent
  | AssistantProgressEvent
  | AssistantReplyEvent
  | ProposalUpdatedEvent;
export type MessageId = string;
export type ComponentType =
  | 'resistor'
  | 'capacitor'
  | 'inductor'
  | 'diode'
  | 'led'
  | 'dc_voltage_source'
  | 'solar_panel'
  | 'battery'
  | 'switch'
  | 'ground';
/**
 * Schematic coordinate in pixels at 100% zoom.
 */
export type Coordinate = number;
/**
 * A component, net or panel id.
 */
export type EntityId = string;
/**
 * ngspice analysis: operating point, DC sweep, AC sweep or transient.
 */
export type SimulationAnalysis = 'op' | 'dc' | 'ac' | 'tran';
/**
 * idea: turn an idea into a circuit proposal. question: explain the open project and maybe propose value changes.
 */
export type AssistantMode = 'idea' | 'question';
export type ProposalId = number;
/**
 * Core state revision. Results for an older revision are stale.
 */
export type Revision = number;
export type Rotation = 0 | 90 | 180 | 270;
/**
 * Number of a simulation request, counted by the core. Progress and results name it.
 */
export type SimulationId = number;
export type AssistantRequestId = number;

/**
 * Command. Health check; the core answers with pong.
 */
export interface PingCommand {
  v: 1;
  type: 'ping';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Places a component with pin 1 at (x, y); the core snaps it to the 20 px grid. Reply: statePatch.
 */
export interface AddComponentCommand {
  v: 1;
  type: 'addComponent';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentType: ComponentType;
    x: Coordinate;
    y: Coordinate;
  };
}
/**
 * Command. Moves pin 1 of a component to (x, y), snapped to the grid. Reply: statePatch with the component and the wires of its nets. Moves sent with dragging true, and the move that ends them, form one undo step.
 */
export interface MoveComponentCommand {
  v: 1;
  type: 'moveComponent';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: EntityId;
    x: Coordinate;
    y: Coordinate;
    /**
     * True while the pointer is still down. The web sends at most one move in flight.
     */
    dragging?: boolean;
  };
}
/**
 * Command. Rotates a component 90° clockwise about pin 1. Reply: statePatch.
 */
export interface RotateComponentCommand {
  v: 1;
  type: 'rotateComponent';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: EntityId;
  };
}
/**
 * Command. Deletes a component and its connections. Reply: statePatch.
 */
export interface DeleteComponentCommand {
  v: 1;
  type: 'deleteComponent';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: EntityId;
  };
}
/**
 * Command. Connects two pins, merging their nets. Reply: statePatch.
 */
export interface ConnectPinsCommand {
  v: 1;
  type: 'connectPins';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    from: PinRef;
    to: PinRef;
  };
}
export interface PinRef {
  componentId: EntityId;
  pin: string;
}
/**
 * Command. Deletes one drawn wire, splitting its net in two. Reply: statePatch.
 */
export interface DeleteWireCommand {
  v: 1;
  type: 'deleteWire';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    wireId: string;
  };
}
/**
 * Command. Sets a parameter from the text the user typed, such as "4,7 kΩ". The core parses and checks it. Reply: statePatch, or error with a pt-BR message.
 */
export interface SetParamCommand {
  v: 1;
  type: 'setParam';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    componentId: EntityId;
    name: string;
    text: string;
  };
}
/**
 * Command. Sets hours per day of use (target LOAD) or peak-sun hours (target is a panel id) from typed text. Reply: statePatch.
 */
export interface SetUsageCommand {
  v: 1;
  type: 'setUsage';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    target: EntityId;
    text: string;
  };
}
/**
 * Command. Sets the REF-1 scenario: A (S1 open, S2 closed), B (S1 closed, S2 open) or C (both closed). Both switches change in one undo step (PR15-P3-11). Only for a project whose document view has scenarios true. Reply: statePatch, or error with a pt-BR message.
 */
export interface SetScenarioCommand {
  v: 1;
  type: 'setScenario';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    scenario: 'A' | 'B' | 'C';
  };
}
/**
 * Command. Undoes the last edit. Reply: stateChanged.
 */
export interface UndoCommand {
  v: 1;
  type: 'undo';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Redoes the last undone edit. Reply: stateChanged.
 */
export interface RedoCommand {
  v: 1;
  type: 'redo';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Asks for the whole picture without changing anything, as after a page reload. Reply: stateChanged.
 */
export interface RequestStateCommand {
  v: 1;
  type: 'requestState';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Starts an empty project. Reply: stateChanged.
 */
export interface NewProjectCommand {
  v: 1;
  type: 'newProject';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Opens a project. Without example, the host shows the file dialog. Reply: stateChanged, or an empty statePatch when the dialog is cancelled.
 */
export interface OpenProjectCommand {
  v: 1;
  type: 'openProject';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    example?: 'REF-1';
  };
}
/**
 * Command. Saves the project; asks for a path when there is none or saveAs is true. Reply: statePatch with the document.
 */
export interface SaveProjectCommand {
  v: 1;
  type: 'saveProject';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    saveAs?: boolean;
  };
}
/**
 * Command. Solves now. Reply: solveResult.
 */
export interface RequestSolveCommand {
  v: 1;
  type: 'requestSolve';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Cancels a calculation in progress. Reply: solveStatus.
 */
export interface CancelSolveCommand {
  v: 1;
  type: 'cancelSolve';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Sets the autosave interval from typed text, 1 to 60 minutes. Reply: statePatch with the document.
 */
export interface SetAutosaveIntervalCommand {
  v: 1;
  type: 'setAutosaveInterval';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    text: string;
  };
}
/**
 * Command. Diagnostics: replaces the project with a generated test schematic. Reply: stateChanged.
 */
export interface GenerateTestSchematicCommand {
  v: 1;
  type: 'generateTestSchematic';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    count: number;
  };
}
/**
 * Command. Diagnostics: the web sends raw timings in milliseconds and the core computes and formats the summary. Reply: diagnosticsSummary.
 */
export interface SummarizeDiagnosticsCommand {
  v: 1;
  type: 'summarizeDiagnostics';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    kind: 'latency' | 'frames';
    /**
     * @maxItems 2000
     */
    samplesMs: number[];
  };
}
/**
 * Command. The web UI failed and shows its error screen. The core records it in the log, without details, and writes an emergency autosave snapshot (PKG-3). Reply: statePatch with no changes.
 */
export interface ReportUiErrorCommand {
  v: 1;
  type: 'reportUiError';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Runs one ngspice analysis on a snapshot of the circuit in the background. Settings are the texts the person typed; the core parses them and refuses bad ones with invalid_action. Reply: simulationProgress (scheduled).
 */
export interface RequestSimulationCommand {
  v: 1;
  type: 'requestSimulation';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    analysis: SimulationAnalysis;
    settings: {
      source?: EntityId;
      output?: EntityId;
      /**
       * DC sweep start, such as "9 V".
       */
      start?: string;
      /**
       * DC sweep end or transient end, such as "13 V" or "5 s".
       */
      stop?: string;
      /**
       * DC sweep step or transient time step, such as "10 mV" or "1 ms".
       */
      step?: string;
      /**
       * AC start frequency, such as "10 Hz".
       */
      fStart?: string;
      /**
       * AC end frequency, such as "100 kHz".
       */
      fStop?: string;
      /**
       * AC points per decade, such as "100".
       */
      pointsPerDecade?: string;
    };
  };
}
/**
 * Command. Stops the simulation in progress. The project is not changed. Reply: simulationProgress (cancelled).
 */
export interface CancelSimulationCommand {
  v: 1;
  type: 'cancelSimulation';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Asks for the assistant status: whether a key is set (never the key), the model and the models offered. Reply: assistantStatus.
 */
export interface RequestAssistantStatusCommand {
  v: 1;
  type: 'requestAssistantStatus';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Saves the xAI key (protected by Windows DPAPI in the core, never sent back), removes it, or picks the model. Reply: assistantStatus.
 */
export interface SetAssistantSettingsCommand {
  v: 1;
  type: 'setAssistantSettings';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    /**
     * The key as typed in Configurações. The core stores it protected and never returns it.
     */
    key?: string;
    clearKey?: true;
    model?: string;
  };
}
/**
 * Command. Sends an idea or a question to Grok in the background. Reply: assistantProgress (scheduled, or unavailable with a pt-BR status). Later: assistantProgress and assistantReply.
 */
export interface AskAssistantCommand {
  v: 1;
  type: 'askAssistant';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    mode: AssistantMode;
    text: string;
  };
}
/**
 * Command. Stops the assistant request in progress. The project is not changed. Reply: assistantProgress (cancelled).
 */
export interface CancelAssistantCommand {
  v: 1;
  type: 'cancelAssistant';
  id: MessageId;
  replyTo?: MessageId;
  payload: {};
}
/**
 * Command. Accepts or rejects a proposal, all or nothing. Accepting a change applies it as one undo step with history source grok, then the engine recalculates (reply statePatch); accepting a circuit opens it as a new project (reply stateChanged). Rejecting changes nothing. Also: proposalUpdated.
 */
export interface DecideProposalCommand {
  v: 1;
  type: 'decideProposal';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    proposalId: ProposalId;
    decision: 'accept' | 'reject';
  };
}
/**
 * Event. Reply to ping with the core and contract versions.
 */
export interface PongEvent {
  v: 1;
  type: 'pong';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    coreVersion: string;
    contractVersion: 1;
  };
}
/**
 * Event. The core refused a message. The message text is pt-BR and ready to show.
 */
export interface CoreErrorEvent {
  v: 1;
  type: 'error';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    code: 'malformed_json' | 'unknown_type' | 'wrong_version' | 'schema_invalid' | 'invalid_action';
    message: string;
  };
}
/**
 * Event. The whole editor state, sent on open, new, undo, redo and test schematics. May be split into parts.
 */
export interface StateChangedEvent {
  v: 1;
  type: 'stateChanged';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    revision: Revision;
    part?: MessagePart;
    document: DocumentView;
    usage: UsageView;
    history: HistoryView;
    components: ComponentView[];
    wires: WireView[];
    problems: ProblemView[];
  };
}
/**
 * Present when a large event is split so each message stays within 64 KiB. Apply only when every part of the revision has arrived.
 */
export interface MessagePart {
  index: number;
  count: number;
}
/**
 * Project name and save state. Every text is pt-BR and ready to show.
 */
export interface DocumentView {
  name: string;
  /**
   * The project id. It changes when another project is loaded, so the web can drop what belonged to the previous one (PR17-P2-1).
   */
  id?: string;
  /**
   * True when the project is the REF-1 example, whose S1 and S2 switches are the Noite/Dia scenarios set by setScenario (PR15-P3-11). Left out otherwise.
   */
  scenarios?: boolean;
  saveState: 'saved' | 'unsaved' | 'failed';
  status: string;
  /**
   * The autosave interval as shown, such as "2 min".
   */
  autosave: string;
  /**
   * The newest project history entries, newest first (R6). Sent with the document.
   *
   * @maxItems 50
   */
  history?: HistoryEntryView[];
}
/**
 * One entry of the project history, newest first. source grok marks a change the user accepted from the assistant.
 */
export interface HistoryEntryView {
  at: string;
  source: 'user' | 'grok';
  change: string;
}
/**
 * Hours per day of load use and peak-sun hours per panel, as display strings.
 */
export interface UsageView {
  load: UsageEntry;
  panels: UsageEntry[];
}
export interface UsageEntry {
  target: EntityId;
  label: string;
  display: string;
}
export interface HistoryView {
  canUndo: boolean;
  canRedo: boolean;
}
/**
 * A placed component with its pins in schematic coordinates. Values are display strings.
 */
export interface ComponentView {
  id: EntityId;
  type: ComponentType;
  typeLabel: string;
  x: number;
  y: number;
  rotation: Rotation;
  summary: string;
  params: ParamView[];
  pins: PinView[];
}
export interface ParamView {
  name: string;
  label: string;
  kind: 'quantity' | 'choice' | 'text';
  display: string;
  unit: string;
  required: boolean;
  choices?: ChoiceView[];
}
export interface ChoiceView {
  value: string;
  label: string;
}
export interface PinView {
  name: string;
  label: string;
  x: number;
  y: number;
}
/**
 * One drawn wire between two pins of a net, as an orthogonal polyline computed by the core.
 */
export interface WireView {
  id: string;
  netId: EntityId;
  from: PinRef;
  to: PinRef;
  /**
   * @minItems 2
   */
  points: [Point, Point, ...Point[]];
}
export interface Point {
  x: number;
  y: number;
}
export interface ProblemView {
  number: number;
  code: string;
  message: string;
  componentIds: EntityId[];
  blocking: boolean;
}
/**
 * Event. Changes after an edit: upserted components and wires, removed ids, and the full problem list when it changed.
 */
export interface StatePatchEvent {
  v: 1;
  type: 'statePatch';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    revision: Revision;
    document?: DocumentView;
    usage?: UsageView;
    history?: HistoryView;
    components?: ComponentView[];
    removedComponentIds?: EntityId[];
    wires?: WireView[];
    removedWireIds?: string[];
    problems?: ProblemView[];
  };
}
/**
 * Event. DC results for a revision as display strings with result ids. Empty while blocking problems exist. May be split into parts.
 */
export interface SolveResultEvent {
  v: 1;
  type: 'solveResult';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    revision: Revision;
    part?: MessagePart;
    status: 'ok' | 'blocked' | 'failed';
    components: ResultRow[];
    nodes: NodeResult[];
    cards: EnergyCard[];
    balance?: BalanceView;
    notes: NoteView[];
    ledsOff: EntityId[];
  };
}
export interface ResultRow {
  componentId: EntityId;
  voltage?: QuantityView;
  current?: QuantityView;
  power?: QuantityView;
  rating?: RatingView;
}
/**
 * An engine result as shown: its result id and the pt-BR display string. The web never formats the number.
 */
export interface QuantityView {
  resultId: string;
  display: string;
}
export interface RatingView {
  status: 'ok' | 'warning' | 'exceeded';
  label: string;
  usage: QuantityView;
  nominal: QuantityView;
}
export interface NodeResult {
  netId: EntityId;
  voltage: QuantityView;
}
export interface EnergyCard {
  id: string;
  label: string;
  value: string;
  hint: string;
  applies: boolean;
  resultId?: string;
}
export interface BalanceView {
  closed: boolean;
  label: string;
  display: string;
  resultId: string;
}
export interface NoteView {
  code: string;
  message: string;
  componentIds: EntityId[];
}
/**
 * Event. Progress of the background calculation for a revision.
 */
export interface SolveStatusEvent {
  v: 1;
  type: 'solveStatus';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    revision: Revision;
    state: 'scheduled' | 'running' | 'done' | 'cancelled' | 'blocked' | 'failed';
  };
}
/**
 * Event. The core summary of measured timings, as display strings.
 */
export interface DiagnosticsSummaryEvent {
  v: 1;
  type: 'diagnosticsSummary';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    kind: 'latency' | 'frames';
    items: DiagnosticsItem[];
  };
}
export interface DiagnosticsItem {
  id: string;
  label: string;
  display: string;
}
/**
 * Event. State of a simulation. While running, fraction (0 to 1) places the progress bar and display is its pt-BR text.
 */
export interface SimulationProgressEvent {
  v: 1;
  type: 'simulationProgress';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    simulationId: SimulationId;
    revision: Revision;
    analysis: SimulationAnalysis;
    state: 'scheduled' | 'running' | 'done' | 'cancelled' | 'blocked' | 'failed' | 'unavailable';
    fraction?: number;
    display?: string;
  };
}
/**
 * Event. The outcome of a simulation for the revision it ran on: plot axes with core tick labels, curves as rows of numbers, single values with their source, the pt-BR message and the raw ngspice log. May be split into parts.
 */
export interface SimulationResultEvent {
  v: 1;
  type: 'simulationResult';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    simulationId: SimulationId;
    revision: Revision;
    analysis: SimulationAnalysis;
    part?: MessagePart;
    status: 'done' | 'blocked' | 'failed' | 'cancelled' | 'unavailable';
    source: 'ngspice';
    message?: string;
    problems: NoteView[];
    /**
     * @maxItems 8
     */
    axes:
      | []
      | [SimulationAxis]
      | [SimulationAxis, SimulationAxis]
      | [SimulationAxis, SimulationAxis, SimulationAxis]
      | [SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis]
      | [SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis]
      | [SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis]
      | [SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis, SimulationAxis]
      | [
          SimulationAxis,
          SimulationAxis,
          SimulationAxis,
          SimulationAxis,
          SimulationAxis,
          SimulationAxis,
          SimulationAxis,
          SimulationAxis
        ];
    series: SimulationSeries[];
    /**
     * Plot points: x first, then one value per series (null where ngspice gave no finite number).
     */
    rows: [number | null, ...(number | null)[]][];
    values: SimulationValue[];
    log: string[];
  };
}
/**
 * A plot axis. Id "x" is the swept value; the others are value axes, one per unit. The web maps values to pixels with min, max and scale and draws only the tick labels given.
 */
export interface SimulationAxis {
  id: string;
  label: string;
  unit: string;
  scale: 'linear' | 'log';
  min: number;
  max: number;
  /**
   * @maxItems 40
   */
  ticks: SimulationTick[];
}
/**
 * An axis tick: where it goes, and its pt-BR label from the core.
 */
export interface SimulationTick {
  value: number;
  display: string;
}
/**
 * One curve: column index + 1 in each row (column 0 is x), drawn against the named value axis.
 */
export interface SimulationSeries {
  id: string;
  resultId: string;
  label: string;
  axis: string;
  /**
   * True when the core picked this curve as one of the main ones to plot first (.dc only). Absent means not marked; when no curve of a result is marked, every curve is plotted.
   */
  default?: boolean;
}
/**
 * A single result as shown, tagged with where it came from: the C# engine or ngspice.
 */
export interface SimulationValue {
  resultId: string;
  label: string;
  source: 'engine' | 'ngspice';
  display: string;
}
/**
 * Event. Whether the assistant can be used, where its key comes from (never the key itself, BRG-6), the model and the models offered, and a pt-BR status line.
 */
export interface AssistantStatusEvent {
  v: 1;
  type: 'assistantStatus';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    available: boolean;
    keySource: 'none' | 'stored' | 'environment';
    model: string;
    /**
     * @minItems 1
     * @maxItems 10
     */
    models:
      | [AssistantModel]
      | [AssistantModel, AssistantModel]
      | [AssistantModel, AssistantModel, AssistantModel]
      | [AssistantModel, AssistantModel, AssistantModel, AssistantModel]
      | [AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel]
      | [AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel]
      | [AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel, AssistantModel]
      | [
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel
        ]
      | [
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel
        ]
      | [
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel,
          AssistantModel
        ];
    message: string;
  };
}
export interface AssistantModel {
  id: string;
  label: string;
}
/**
 * Event. State of an assistant request, with a pt-BR message for unavailable, failed and cancelled. Design, calculation and simulation never wait for it.
 */
export interface AssistantProgressEvent {
  v: 1;
  type: 'assistantProgress';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    requestId: AssistantRequestId;
    mode: AssistantMode;
    state: 'scheduled' | 'running' | 'done' | 'cancelled' | 'failed' | 'unavailable';
    message?: string;
  };
}
/**
 * Event. Grok's answer: the text in segments with every number checked against the engine, and a proposal to accept or reject, or the pt-BR reasons a proposal was refused after the one automatic retry.
 */
export interface AssistantReplyEvent {
  v: 1;
  type: 'assistantReply';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    requestId: AssistantRequestId;
    mode: AssistantMode;
    /**
     * @maxItems 2000
     */
    segments: AssistantSegment[];
    proposal?: ProposalView;
    rejection?: {
      /**
       * @minItems 1
       * @maxItems 50
       */
      reasons: [string, ...string[]];
    };
  };
}
/**
 * A piece of reply text. verified is absent for plain text, true for a number that matches an engine result within 0.5% (resultId names it) and false for one that matches none, shown as "não verificado".
 */
export interface AssistantSegment {
  text: string;
  verified?: boolean;
  resultId?: string;
}
/**
 * A proposal waiting for the user. Its values are not verified until accepted and recalculated by the engine (D5).
 */
export interface ProposalView {
  proposalId: ProposalId;
  kind: 'circuit' | 'change';
  summary: string;
  /**
   * @maxItems 10
   */
  assumptions:
    | []
    | [string]
    | [string, string]
    | [string, string, string]
    | [string, string, string, string]
    | [string, string, string, string, string]
    | [string, string, string, string, string, string]
    | [string, string, string, string, string, string, string]
    | [string, string, string, string, string, string, string, string]
    | [string, string, string, string, string, string, string, string, string]
    | [string, string, string, string, string, string, string, string, string, string];
  /**
   * @maxItems 300
   */
  items: ProposalItem[];
}
/**
 * One row of a proposal card, as pt-BR display text: a part of a circuit proposal, or a value change with from and to.
 */
export interface ProposalItem {
  label: string;
  detail?: string;
  from?: string;
  to?: string;
}
/**
 * Event. A proposal was accepted, rejected, or can no longer apply (stale) because the project changed.
 */
export interface ProposalUpdatedEvent {
  v: 1;
  type: 'proposalUpdated';
  id: MessageId;
  replyTo?: MessageId;
  payload: {
    proposalId: ProposalId;
    status: 'accepted' | 'rejected' | 'stale';
    message?: string;
  };
}
