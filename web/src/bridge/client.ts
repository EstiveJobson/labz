import strings from '../i18n/strings.pt-BR.json';
import type {
  AddComponent,
  BridgeMessage,
  ConnectPins,
  DeleteComponent,
  DeleteWire,
  Error as ErrorMessage,
  MoveComponent,
  RequestSolve,
  StateChanged,
  StatePatch,
} from './generated/bridge';

export const commandTimeoutMs = 5000;

type CommandMessage =
  | AddComponent
  | MoveComponent
  | DeleteComponent
  | ConnectPins
  | DeleteWire
  | RequestSolve;

type Pending = {
  resolve: (state: StateChanged | StatePatch) => void;
  reject: (error: ErrorMessage['payload']) => void;
};

const pending = new Map<string, Pending>();
let listeners: Array<(message: BridgeMessage) => void> = [];
let counter = 0;

export function subscribe(listener: (message: BridgeMessage) => void): () => void {
  listeners = [...listeners, listener];
  return () => {
    listeners = listeners.filter((item) => item !== listener);
  };
}

export function acceptHostMessage(data: unknown): void {
  const message = parseMessage(data);
  if (!message) {
    return;
  }

  for (const listener of listeners) {
    listener(message);
  }

  const replyTo = 'replyTo' in message ? message.replyTo : undefined;
  if (!replyTo) {
    return;
  }

  const waiter = pending.get(replyTo);
  if (!waiter) {
    return;
  }

  if (message.type === 'stateChanged' || message.type === 'statePatch') {
    pending.delete(replyTo);
    waiter.resolve(message);
    return;
  }

  if (message.type === 'error') {
    pending.delete(replyTo);
    waiter.reject(message.payload);
  }
}

export function postCommand<T extends CommandMessage['type']>(
  type: T,
  payload: Extract<CommandMessage, { type: T }>['payload'],
): Promise<StateChanged | StatePatch> {
  const id = nextId();
  const message = { v: 1 as const, type, id, payload };
  return new Promise((resolve, reject) => {
    const webview = hostWindow()?.chrome?.webview;
    if (!webview) {
      reject({ message: strings.WebMissingHost, code: 'invalid_action' as const });
      return;
    }

    const timer = setTimeout(() => {
      if (!pending.has(id)) {
        return;
      }

      pending.delete(id);
      reject({ message: strings.WebCommandTimeout, code: 'invalid_action' as const });
    }, commandTimeoutMs);

    pending.set(id, {
      resolve: (state) => {
        clearTimeout(timer);
        resolve(state);
      },
      reject: (error) => {
        clearTimeout(timer);
        reject(error);
      },
    });
    webview.postMessage(message);
  });
}

export function installHostListener(): void {
  const host = hostWindow();
  if (!host) {
    return;
  }

  host.__labzOnMessage = acceptHostMessage;
  const queued = host.__labzQueue.splice(0, host.__labzQueue.length);
  for (const item of queued) {
    acceptHostMessage(item);
  }
}

function hostWindow(): Window | undefined {
  if (typeof globalThis === 'undefined' || !('window' in globalThis)) {
    return undefined;
  }

  return globalThis.window;
}

function nextId(): string {
  counter += 1;
  return `cmd-${counter}`;
}

function parseMessage(data: unknown): BridgeMessage | null {
  try {
    const value = typeof data === 'string' ? (JSON.parse(data) as unknown) : data;
    if (!value || typeof value !== 'object' || !('type' in value) || !('v' in value)) {
      return null;
    }

    return value as BridgeMessage;
  } catch {
    return null;
  }
}
