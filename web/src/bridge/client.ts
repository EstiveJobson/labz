import type {
  AssistantProgressEvent,
  AssistantReplyEvent,
  AssistantStatusEvent,
  BridgeMessage,
  CoreErrorEvent,
  DiagnosticsSummaryEvent,
  PongEvent,
  ProposalUpdatedEvent,
  SimulationProgressEvent,
  SimulationResultEvent,
  SolveResultEvent,
  SolveStatusEvent,
  StateChangedEvent,
  StatePatchEvent,
} from '../../../schemas/generated/bridge.v1';
import { ptBR } from '../i18n/pt-BR';
import { checkMessageSize } from './limits';
import type { WebViewLike } from './webview';

/** A refusal from the core (code from the contract) or a local failure (unavailable, timeout, invalid reply, too large). */
export class BridgeError extends Error {
  readonly code: CoreErrorEvent['payload']['code'] | 'unavailable' | 'timeout' | 'invalid_reply' | 'too_large';

  constructor(code: BridgeError['code'], message: string) {
    super(message);
    this.name = 'BridgeError';
    this.code = code;
  }
}

/** Every event the core sends. */
export type CoreEvent =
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

/** Every command the web sends. */
export type Command = Exclude<BridgeMessage, CoreEvent>;
export type CommandType = Command['type'];
export type PayloadOf<T extends CommandType> = Extract<Command, { type: T }>['payload'];

const eventTypes: ReadonlySet<string> = new Set<CoreEvent['type']>([
  'pong',
  'error',
  'stateChanged',
  'statePatch',
  'solveResult',
  'solveStatus',
  'diagnosticsSummary',
  'simulationProgress',
  'simulationResult',
  'assistantStatus',
  'assistantProgress',
  'assistantReply',
  'proposalUpdated',
]);

/**
 * Commands that may open a host dialog (file pickers, "discard changes?"), so they wait for the
 * person instead of timing out.
 */
const waitsForPerson: ReadonlySet<CommandType> = new Set<CommandType>(['newProject', 'openProject', 'saveProject', 'generateTestSchematic', 'decideProposal']);

interface Pending {
  resolve: (event: CoreEvent) => void;
  reject: (error: BridgeError) => void;
  timer: ReturnType<typeof setTimeout> | undefined;
}

export interface BridgeClient {
  readonly available: boolean;
  ping(): Promise<PongEvent>;
  /**
   * Sends a command and resolves with the first event that replies to it (rejects on an error
   * reply). Every event, replies included, also reaches the subscribers, in arrival order and
   * before the promise settles.
   */
  request<T extends CommandType>(type: T, payload: PayloadOf<T>): Promise<CoreEvent>;
  subscribe(listener: (event: CoreEvent) => void): () => void;
  dispose(): void;
}

export interface BridgeClientOptions {
  timeoutMs?: number;
  /** Called with a pt-BR message when an event from the core is refused before parsing (over 64 KiB). */
  onRefused?: (message: string) => void;
}

/** Talks to the core through WebView2. The core answers each command with events whose replyTo is the command id. */
export function createBridgeClient(webview: WebViewLike | undefined, options: BridgeClientOptions = {}): BridgeClient {
  const timeoutMs = options.timeoutMs ?? 5000;
  const pending = new Map<string, Pending>();
  const listeners = new Set<(event: CoreEvent) => void>();
  let counter = 0;

  const onMessage = (event: { data: unknown }) => {
    const read = readEvent(event.data);
    if ('refused' in read) {
      options.onRefused?.(read.refused);
      return;
    }

    const message = read.event;
    if (!message) {
      return;
    }

    for (const listener of listeners) {
      listener(message);
    }

    const entry = message.replyTo === undefined ? undefined : pending.get(message.replyTo);
    if (!entry || message.replyTo === undefined) {
      return;
    }

    pending.delete(message.replyTo);
    clearTimeout(entry.timer);
    if (message.type === 'error') {
      entry.reject(new BridgeError(message.payload.code, message.payload.message));
    } else {
      entry.resolve(message);
    }
  };

  webview?.addEventListener('message', onMessage);

  function request<T extends CommandType>(type: T, payload: PayloadOf<T>): Promise<CoreEvent> {
    if (!webview) {
      return Promise.reject(new BridgeError('unavailable', ptBR.bridgeUnavailable));
    }

    counter += 1;
    const id = `web-${counter}`;
    const text = JSON.stringify({ v: 1, type, id, payload });
    const refusal = checkMessageSize(text, 'outbound');
    if (refusal) {
      return Promise.reject(new BridgeError('too_large', refusal));
    }

    return new Promise<CoreEvent>((resolve, reject) => {
      const timer = waitsForPerson.has(type)
        ? undefined
        : setTimeout(() => {
            pending.delete(id);
            reject(new BridgeError('timeout', ptBR.timeout));
          }, timeoutMs);
      pending.set(id, { resolve, reject, timer });
      webview.postMessage(text);
    });
  }

  return {
    available: webview !== undefined,
    ping: async () => {
      const reply = await request('ping', {});
      if (reply.type !== 'pong') {
        throw new BridgeError('invalid_reply', ptBR.invalidReply);
      }

      return reply;
    },
    request,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    dispose: () => {
      webview?.removeEventListener('message', onMessage);
      for (const entry of pending.values()) {
        clearTimeout(entry.timer);
      }
      pending.clear();
      listeners.clear();
    },
  };
}

/** Reads a core event. The host posts strings; anything else, or a non-contract shape, is ignored. */
export function parseEvent(data: unknown): CoreEvent | undefined {
  const read = readEvent(data);
  return 'event' in read ? read.event : undefined;
}

/**
 * Reads a core event and refuses a message over the 64 KiB cap before parsing it. The result is
 * the event, undefined for ignored input, or the pt-BR refusal.
 */
export function readEvent(data: unknown): { event: CoreEvent | undefined } | { refused: string } {
  if (typeof data !== 'string') {
    return { event: undefined };
  }

  const refusal = checkMessageSize(data, 'inbound');
  if (refusal) {
    return { refused: refusal };
  }

  return { event: parseText(data) };
}

function parseText(data: string): CoreEvent | undefined {
  let value: unknown;
  try {
    value = JSON.parse(data);
  } catch {
    return undefined;
  }

  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return undefined;
  }

  const candidate = value as { v?: unknown; type?: unknown; payload?: unknown };
  if (candidate.v !== 1 || typeof candidate.type !== 'string' || !eventTypes.has(candidate.type)) {
    return undefined;
  }

  if (typeof candidate.payload !== 'object' || candidate.payload === null) {
    return undefined;
  }

  return candidate as CoreEvent;
}
