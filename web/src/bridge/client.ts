import type { BridgeMessage, CoreErrorEvent, PingCommand, PongEvent } from '../../../schemas/generated/bridge.v1';
import { ptBR } from '../i18n/pt-BR';
import type { WebViewLike } from './webview';

/** A refusal from the core (code from the contract) or a local failure (unavailable, timeout, invalid reply). */
export class BridgeError extends Error {
  readonly code: CoreErrorEvent['payload']['code'] | 'unavailable' | 'timeout' | 'invalid_reply';

  constructor(code: BridgeError['code'], message: string) {
    super(message);
    this.name = 'BridgeError';
    this.code = code;
  }
}

type Command = PingCommand;
type Event = Exclude<BridgeMessage, Command>;
type ReplyTo<C extends Command> = C extends PingCommand ? PongEvent : never;

interface Pending {
  expected: Event['type'];
  resolve: (event: Event) => void;
  reject: (error: BridgeError) => void;
  timer: ReturnType<typeof setTimeout>;
}

export interface BridgeClient {
  readonly available: boolean;
  ping(): Promise<PongEvent>;
  dispose(): void;
}

export interface BridgeClientOptions {
  timeoutMs?: number;
}

/** Talks to the core through WebView2. The core answers each command with an event whose replyTo is the command id. */
export function createBridgeClient(webview: WebViewLike | undefined, options: BridgeClientOptions = {}): BridgeClient {
  const timeoutMs = options.timeoutMs ?? 5000;
  const pending = new Map<string, Pending>();
  let counter = 0;

  const onMessage = (event: { data: unknown }) => {
    const message = parseEvent(event.data);
    if (!message?.replyTo) {
      return;
    }

    const entry = pending.get(message.replyTo);
    if (!entry) {
      return;
    }

    pending.delete(message.replyTo);
    clearTimeout(entry.timer);
    if (message.type === 'error') {
      entry.reject(new BridgeError(message.payload.code, message.payload.message));
    } else if (message.type === entry.expected) {
      entry.resolve(message);
    } else {
      entry.reject(new BridgeError('invalid_reply', ptBR.invalidReply));
    }
  };

  webview?.addEventListener('message', onMessage);

  function send<C extends Command>(command: Omit<C, 'v' | 'id'>, expected: ReplyTo<C>['type']): Promise<ReplyTo<C>> {
    if (!webview) {
      return Promise.reject(new BridgeError('unavailable', ptBR.bridgeUnavailable));
    }

    counter += 1;
    const id = `web-${counter}`;
    const message = { v: 1, id, ...command };
    return new Promise<ReplyTo<C>>((resolve, reject) => {
      const timer = setTimeout(() => {
        pending.delete(id);
        reject(new BridgeError('timeout', ptBR.timeout));
      }, timeoutMs);
      pending.set(id, { expected, resolve: resolve as (event: Event) => void, reject, timer });
      webview.postMessage(JSON.stringify(message));
    });
  }

  return {
    available: webview !== undefined,
    ping: () => send<PingCommand>({ type: 'ping', payload: {} }, 'pong'),
    dispose: () => {
      webview?.removeEventListener('message', onMessage);
      for (const entry of pending.values()) {
        clearTimeout(entry.timer);
      }
      pending.clear();
    },
  };
}

/** Reads a core event. The host posts strings; anything else, or a non-contract shape, is ignored. */
export function parseEvent(data: unknown): Event | undefined {
  if (typeof data !== 'string') {
    return undefined;
  }

  let value: unknown;
  try {
    value = JSON.parse(data);
  } catch {
    return undefined;
  }

  if (typeof value !== 'object' || value === null) {
    return undefined;
  }

  const candidate = value as Partial<Event>;
  if (candidate.v !== 1 || (candidate.type !== 'pong' && candidate.type !== 'error')) {
    return undefined;
  }

  return candidate as Event;
}
