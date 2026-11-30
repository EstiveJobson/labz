import { afterEach, expect, test, vi } from 'vitest';
import strings from '../i18n/strings.pt-BR.json';
import { acceptHostMessage, commandTimeoutMs, postCommand } from './client';

const scope = globalThis as unknown as { window: { chrome?: Window['chrome'] } };

function useWindow(): void {
  scope.window = scope.window ?? ({} as { chrome?: Window['chrome'] });
}

afterEach(() => {
  vi.useRealTimers();
  if (scope.window) {
    delete scope.window.chrome;
  }
});

test('postCommand resolves when stateChanged carries the same replyTo', async () => {
  useWindow();
  const posted: Array<{ id: string }> = [];
  scope.window.chrome = {
    webview: {
      postMessage(message: unknown) {
        posted.push(message as { id: string });
      },
      addEventListener() {},
    },
  };

  const pending = postCommand('requestSolve', {});
  acceptHostMessage({
    v: 1,
    type: 'stateChanged',
    id: 'evt',
    replyTo: posted[0]?.id,
    payload: { components: [], wires: [], nets: [], problems: [] },
  });
  await expect(pending).resolves.toMatchObject({ replyTo: posted[0]?.id });
});

test('postCommand resolves when statePatch carries the same replyTo', async () => {
  useWindow();
  const posted: Array<{ id: string }> = [];
  scope.window.chrome = {
    webview: {
      postMessage(message: unknown) {
        posted.push(message as { id: string });
      },
      addEventListener() {},
    },
  };

  const pending = postCommand('moveComponent', { componentId: 'R1', x: 20, y: 0 });
  acceptHostMessage({
    v: 1,
    type: 'statePatch',
    id: 'evt',
    replyTo: posted[0]?.id,
    payload: { components: [] },
  });
  await expect(pending).resolves.toMatchObject({ type: 'statePatch', replyTo: posted[0]?.id });
});

test('postCommand rejects when the host answers with an error', async () => {
  useWindow();
  const posted: Array<{ id: string }> = [];
  scope.window.chrome = {
    webview: {
      postMessage(message: unknown) {
        posted.push(message as { id: string });
      },
      addEventListener() {},
    },
  };

  const pending = postCommand('moveComponent', { componentId: 'R1', x: 0, y: 0 });
  acceptHostMessage({
    v: 1,
    type: 'error',
    id: 'evt',
    replyTo: posted[0]?.id,
    payload: { code: 'invalid_action', message: 'O componente "R1" não existe.' },
  });
  await expect(pending).rejects.toMatchObject({ code: 'invalid_action' });
});

test('postCommand rejects after 5 seconds without a reply', async () => {
  vi.useFakeTimers();
  useWindow();
  scope.window.chrome = {
    webview: {
      postMessage() {},
      addEventListener() {},
    },
  };

  const pending = postCommand('moveComponent', { componentId: 'R1', x: 20, y: 0 });
  const rejected = expect(pending).rejects.toEqual({
    code: 'invalid_action',
    message: strings.WebCommandTimeout,
  });
  await vi.advanceTimersByTimeAsync(commandTimeoutMs);
  await rejected;
});

test('postCommand rejects immediately when the host is missing', async () => {
  await expect(postCommand('requestSolve', {})).rejects.toEqual({
    code: 'invalid_action',
    message: strings.WebMissingHost,
  });
});
