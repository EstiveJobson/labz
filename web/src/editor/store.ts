import type {
  AssistantProgressEvent,
  AssistantReplyEvent,
  AssistantStatusEvent,
  ComponentView,
  DiagnosticsItem,
  DocumentView,
  HistoryView,
  ProblemView,
  ProposalUpdatedEvent,
  SimulationProgressEvent,
  SimulationResultEvent,
  SolveResultEvent,
  SolveStatusEvent,
  StateChangedEvent,
  UsageView,
  WireView,
} from '../../../schemas/generated/bridge.v1';
import type { CoreEvent } from '../bridge/client';

export type SolveResult = Omit<SolveResultEvent['payload'], 'part'>;
export type SimulationResult = Omit<SimulationResultEvent['payload'], 'part'>;
export type SimulationProgress = SimulationProgressEvent['payload'];
export type AssistantStatus = AssistantStatusEvent['payload'];
export type AssistantProgress = AssistantProgressEvent['payload'];
export type AssistantReply = AssistantReplyEvent['payload'];
export type ProposalUpdate = ProposalUpdatedEvent['payload'];
export type Selection = { kind: 'component'; id: string } | { kind: 'wire'; id: string } | undefined;

export interface Toast {
  /** Grows with every toast, so the same text shown twice still restarts the toast. */
  serial: number;
  message: string;
}

/**
 * What the web shows. Everything here comes from the core except the selection and the toast,
 * which are view state. Maps keep the core's order; an unchanged entry keeps its object identity.
 */
export interface EditorState {
  /** True once a whole state has arrived (stateChanged). */
  loaded: boolean;
  revision: number;
  document: DocumentView | undefined;
  usage: UsageView | undefined;
  history: HistoryView;
  components: ReadonlyMap<string, ComponentView>;
  /** Component id to its pt-BR type label. A new map only when a component is added, removed or retyped, so panels skip drag patches. */
  componentTypes: ReadonlyMap<string, string>;
  wires: ReadonlyMap<string, WireView>;
  problems: readonly ProblemView[];
  solve: SolveResult | undefined;
  solveStatus: SolveStatusEvent['payload'] | undefined;
  /** The core's latest summaries of measured timings, by kind. */
  diagnostics: { latency?: readonly DiagnosticsItem[]; frames?: readonly DiagnosticsItem[] };
  /** The latest ngspice result, whole once every part is in. */
  simulation: SimulationResult | undefined;
  /** State of the newest simulation request. */
  simulationProgress: SimulationProgress | undefined;
  /** Whether the assistant has a key (never the key), its model and a pt-BR status line. */
  assistantStatus: AssistantStatus | undefined;
  /** State of the newest assistant request. */
  assistantProgress: AssistantProgress | undefined;
  /** Grok's newest answer, with every number already checked by the core. */
  assistantReply: AssistantReply | undefined;
  /** The decision on the proposal of the newest answer. */
  proposalUpdate: ProposalUpdate | undefined;
  selection: Selection;
  toast: Toast | undefined;
}

export const initialState: EditorState = {
  loaded: false,
  revision: 0,
  document: undefined,
  usage: undefined,
  history: { canUndo: false, canRedo: false },
  components: new Map(),
  componentTypes: new Map(),
  wires: new Map(),
  problems: [],
  solve: undefined,
  solveStatus: undefined,
  diagnostics: {},
  simulation: undefined,
  simulationProgress: undefined,
  assistantStatus: undefined,
  assistantProgress: undefined,
  assistantReply: undefined,
  proposalUpdate: undefined,
  selection: undefined,
  toast: undefined,
};

type Partial = { index: number; count: number; payload: Record<string, unknown> };

/**
 * Holds the editor state and applies core events in arrival order. A split event is applied only
 * when every part of its revision has arrived. Subscribers follow useSyncExternalStore rules: the
 * snapshot is a new object only when something changed.
 */
export class EditorStore {
  private state: EditorState = initialState;
  private readonly listeners = new Set<() => void>();
  private readonly parts = new Map<string, { revision: number; list: Partial[] }>();
  private toastSerial = 0;

  getState = (): EditorState => this.state;

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  /** Applies one event from the core. */
  apply = (event: CoreEvent): void => {
    switch (event.type) {
      case 'stateChanged': {
        const whole = this.assemble('stateChanged', event.payload.revision, event.payload);
        if (whole) {
          this.applyState(whole as StateChangedEvent['payload']);
        }
        break;
      }
      case 'statePatch':
        this.applyPatch(event.payload);
        break;
      case 'solveResult': {
        const whole = this.assemble('solveResult', event.payload.revision, event.payload);
        if (whole) {
          const result: SolveResultEvent['payload'] = { ...(whole as SolveResultEvent['payload']) };
          delete result.part;
          this.set({ solve: result });
        }
        break;
      }
      case 'solveStatus':
        this.set({ solveStatus: event.payload });
        break;
      case 'diagnosticsSummary':
        this.set({ diagnostics: { ...this.state.diagnostics, [event.payload.kind]: event.payload.items } });
        break;
      case 'simulationProgress':
        if (newerProgress(this.state.simulationProgress, event.payload)) {
          this.set({ simulationProgress: event.payload });
        }
        break;
      case 'simulationResult': {
        const whole = this.assemble('simulationResult', event.payload.simulationId, event.payload);
        if (whole && (this.state.simulation?.simulationId ?? 0) <= event.payload.simulationId) {
          const result: SimulationResultEvent['payload'] = { ...(whole as SimulationResultEvent['payload']) };
          delete result.part;
          this.set({ simulation: result });
        }
        break;
      }
      case 'assistantStatus':
        this.set({ assistantStatus: event.payload });
        break;
      case 'assistantProgress':
        if (newerAssistantProgress(this.state.assistantProgress, event.payload)) {
          this.set({ assistantProgress: event.payload });
        }
        break;
      case 'assistantReply':
        if ((this.state.assistantReply?.requestId ?? 0) <= event.payload.requestId) {
          this.set({ assistantReply: event.payload, proposalUpdate: undefined });
        }
        break;
      case 'proposalUpdated':
        if (this.state.assistantReply?.proposal?.proposalId === event.payload.proposalId) {
          this.set({ proposalUpdate: event.payload });
        }
        break;
      case 'error':
        this.showToast(event.payload.message);
        break;
      case 'pong':
        break;
    }
  };

  select = (selection: Selection): void => {
    const current = this.state.selection;
    if (current?.kind === selection?.kind && current?.id === selection?.id) {
      return;
    }

    this.set({ selection });
  };

  showToast = (message: string): void => {
    this.toastSerial += 1;
    this.set({ toast: { serial: this.toastSerial, message } });
  };

  dismissToast = (): void => {
    if (this.state.toast) {
      this.set({ toast: undefined });
    }
  };

  /** A simulation is current when it ran on the revision on screen. */
  static simulationCurrent(state: Pick<EditorState, 'simulation' | 'revision'>): boolean {
    return state.simulation !== undefined && state.simulation.revision >= state.revision;
  }

  /** Results are current when they belong to the revision on screen. */
  static resultsCurrent(state: Pick<EditorState, 'solve' | 'revision'>): boolean {
    return state.solve !== undefined && state.solve.revision >= state.revision;
  }

  private applyState(payload: StateChangedEvent['payload']): void {
    const previous = this.state;
    const components = new Map<string, ComponentView>();
    for (const component of payload.components) {
      components.set(component.id, component);
    }

    const wires = new Map<string, WireView>();
    for (const wire of payload.wires) {
      wires.set(wire.id, wire);
    }

    // Another project: a proposal card about the previous one goes away, as the core forgot it (PR17-P2-1).
    const otherProject = previous.document !== undefined && previous.document.id !== payload.document.id;
    this.set({
      ...(otherProject ? { assistantReply: undefined, proposalUpdate: undefined } : {}),
      loaded: true,
      revision: payload.revision,
      document: payload.document,
      usage: payload.usage,
      history: payload.history,
      components,
      componentTypes: typesOf(components, previous.componentTypes),
      wires,
      problems: payload.problems,
      selection: keepSelection(previous.selection, components, wires),
    });
  }

  private applyPatch(payload: Extract<CoreEvent, { type: 'statePatch' }>['payload']): void {
    const previous = this.state;
    const next: { -readonly [K in keyof EditorState]?: EditorState[K] } = { revision: payload.revision };

    if (payload.components || payload.removedComponentIds) {
      const components = new Map(previous.components);
      for (const id of payload.removedComponentIds ?? []) {
        components.delete(id);
      }
      for (const component of payload.components ?? []) {
        components.set(component.id, component);
      }
      next.components = components;
      next.componentTypes = typesOf(components, previous.componentTypes);
    }

    if (payload.wires || payload.removedWireIds) {
      const wires = new Map(previous.wires);
      for (const id of payload.removedWireIds ?? []) {
        wires.delete(id);
      }
      for (const wire of payload.wires ?? []) {
        wires.set(wire.id, wire);
      }
      next.wires = wires;
    }

    if (payload.document) {
      next.document = payload.document;
    }
    if (payload.usage) {
      next.usage = payload.usage;
    }
    if (payload.history) {
      next.history = payload.history;
    }
    if (payload.problems) {
      next.problems = payload.problems;
    }

    next.selection = keepSelection(previous.selection, next.components ?? previous.components, next.wires ?? previous.wires);
    this.set(next);
  }

  /** Collects the parts of a split event; returns the whole payload once every part is in. */
  private assemble(type: string, revision: number, payload: { part?: { index: number; count: number } }): Record<string, unknown> | undefined {
    const part = payload.part;
    if (!part || part.count <= 1) {
      return payload as Record<string, unknown>;
    }

    // Parts of one event arrive together; a different revision means the earlier one is dropped.
    let entry = this.parts.get(type);
    if (!entry || entry.revision !== revision) {
      entry = { revision, list: [] };
      this.parts.set(type, entry);
    }

    const list = entry.list;
    if (!list.some((item) => item.index === part.index)) {
      list.push({ index: part.index, count: part.count, payload: payload as Record<string, unknown> });
    }
    if (list.length < part.count) {
      return undefined;
    }

    this.parts.delete(type);
    return mergeParts(list);
  }

  private set(changes: { -readonly [K in keyof EditorState]?: EditorState[K] }): void {
    this.state = { ...this.state, ...changes };
    for (const listener of this.listeners) {
      listener();
    }
  }
}

/** Joins the arrays of every part in index order; other fields come from the first part. */
export function mergeParts(parts: readonly Partial[]): Record<string, unknown> {
  const ordered = [...parts].sort((a, b) => a.index - b.index);
  const merged: Record<string, unknown> = { ...ordered[0]!.payload };
  delete merged.part;
  for (const [key, value] of Object.entries(merged)) {
    if (Array.isArray(value)) {
      merged[key] = ordered.flatMap((item) => (item.payload[key] as unknown[] | undefined) ?? []);
    }
  }

  return merged;
}

const progressStage: Record<SimulationProgress['state'], number> = {
  scheduled: 0,
  running: 1,
  done: 2,
  cancelled: 2,
  blocked: 2,
  failed: 2,
  unavailable: 2,
};

/**
 * True when `next` moves the simulation state on. Events of an older request are dropped, and so
 * is a reply that arrives after the background events it announced (scheduled after running).
 */
export function newerProgress(current: SimulationProgress | undefined, next: SimulationProgress): boolean {
  if (!current || next.simulationId > current.simulationId) {
    return true;
  }

  if (next.simulationId < current.simulationId) {
    return false;
  }

  return next.state === 'cancelled' || (progressStage[current.state] < 2 && progressStage[next.state] >= progressStage[current.state]);
}

const assistantStage: Record<AssistantProgress['state'], number> = {
  scheduled: 0,
  running: 1,
  done: 2,
  cancelled: 2,
  failed: 2,
  unavailable: 2,
};

/** Like {@link newerProgress}, for assistant requests: older requests are dropped, and a state never goes back. */
export function newerAssistantProgress(current: AssistantProgress | undefined, next: AssistantProgress): boolean {
  if (!current || next.requestId > current.requestId) {
    return true;
  }

  if (next.requestId < current.requestId) {
    return false;
  }

  return next.state === 'cancelled' || (assistantStage[current.state] < 2 && assistantStage[next.state] >= assistantStage[current.state]);
}

/** The id-to-type-label map, or the previous one when it would be equal. */
function typesOf(components: ReadonlyMap<string, ComponentView>, previous: ReadonlyMap<string, string>): ReadonlyMap<string, string> {
  let same = components.size === previous.size;
  if (same) {
    for (const [id, component] of components) {
      if (previous.get(id) !== component.typeLabel) {
        same = false;
        break;
      }
    }
  }

  if (same) {
    return previous;
  }

  const types = new Map<string, string>();
  for (const [id, component] of components) {
    types.set(id, component.typeLabel);
  }

  return types;
}

function keepSelection(selection: Selection, components: ReadonlyMap<string, unknown>, wires: ReadonlyMap<string, unknown>): Selection {
  if (!selection) {
    return undefined;
  }

  const exists = selection.kind === 'component' ? components.has(selection.id) : wires.has(selection.id);
  return exists ? selection : undefined;
}
