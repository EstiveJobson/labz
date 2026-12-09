import { afterEach, describe, expect, it, vi } from 'vitest';
import { ptBR } from '../i18n/pt-BR';
import { BridgeError, createBridgeClient, parseEvent } from './client';
import type { WebViewLike } from './webview';

type Listener = (event: { data: unknown }) => void;

/** A stand-in for window.chrome.webview that lets a test play the core. */
function fakeWebView(reply: (sent: { id: string; type: string }) => unknown[]) {
  const listeners = new Set<Listener>();
  const sent: string[] = [];
  const webview: WebViewLike = {
    postMessage(message) {
      sent.push(message);
      const parsed = JSON.parse(message) as { id: string; type: string };
      for (const data of reply(parsed)) {
        queueMicrotask(() => listeners.forEach((listener) => listener({ data })));
      }
    },
    addEventListener: (_type, listener) => listeners.add(listener),
    removeEventListener: (_type, listener) => listeners.delete(listener),
  };
  return { webview, sent, listeners };
}

afterEach(() => {
  vi.useRealTimers();
});

describe('bridge client', () => {
  it('sends a v1 ping as a JSON string and resolves with the matching pong', async () => {
    const { webview, sent } = fakeWebView((message) => [
      JSON.stringify({ v: 1, type: 'pong', id: 'core-1', replyTo: 'other', payload: { coreVersion: '9.9.9', contractVersion: 1 } }),
      JSON.stringify({ v: 1, type: 'pong', id: 'core-2', replyTo: message.id, payload: { coreVersion: '0.1.0', contractVersion: 1 } }),
    ]);

    const pong = await createBridgeClient(webview).ping();

    expect(pong.payload).toEqual({ coreVersion: '0.1.0', contractVersion: 1 });
    expect(JSON.parse(sent[0]!)).toEqual({ v: 1, id: 'web-1', type: 'ping', payload: {} });
  });

  it('rejects with the core error code and its pt-BR message', async () => {
    const { webview } = fakeWebView((message) => [
      JSON.stringify({
        v: 1,
        type: 'error',
        id: 'core-1',
        replyTo: message.id,
        payload: { code: 'schema_invalid', message: 'A mensagem não segue o contrato da interface.' },
      }),
    ]);

    const failure = createBridgeClient(webview).ping();

    await expect(failure).rejects.toBeInstanceOf(BridgeError);
    await expect(failure).rejects.toMatchObject({
      code: 'schema_invalid',
      message: 'A mensagem não segue o contrato da interface.',
    });
  });

  it('rejects in pt-BR when there is no WebView2 host', async () => {
    const client = createBridgeClient(undefined);

    expect(client.available).toBe(false);
    await expect(client.ping()).rejects.toMatchObject({ code: 'unavailable', message: ptBR.bridgeUnavailable });
  });

  it('times out in pt-BR when the core never answers', async () => {
    vi.useFakeTimers();
    const { webview } = fakeWebView(() => []);

    const failure = createBridgeClient(webview, { timeoutMs: 100 }).ping();
    const assertion = expect(failure).rejects.toMatchObject({ code: 'timeout', message: ptBR.timeout });
    await vi.advanceTimersByTimeAsync(100);

    await assertion;
  });

  it('passes every event to subscribers in arrival order, before the reply settles', async () => {
    const order: string[] = [];
    const { webview } = fakeWebView((message) => [
      JSON.stringify({ v: 1, type: 'solveStatus', id: 'core-1', payload: { revision: 2, state: 'scheduled' } }),
      JSON.stringify({ v: 1, type: 'statePatch', id: 'core-2', replyTo: message.id, payload: { revision: 2 } }),
    ]);
    const client = createBridgeClient(webview);
    client.subscribe((event) => order.push(event.type));

    const reply = await client.request('moveComponent', { componentId: 'R1', x: 20, y: 40, dragging: true });

    expect(reply.type).toBe('statePatch');
    expect(order).toEqual(['solveStatus', 'statePatch']);
  });

  it('sends every command with v 1, its type and a web id', () => {
    const { webview, sent } = fakeWebView(() => []);
    const client = createBridgeClient(webview);

    void client.request('setParam', { componentId: 'R1', name: 'resistance', text: '4,7 kΩ' }).catch(() => undefined);

    expect(JSON.parse(sent[0]!)).toEqual({ v: 1, id: 'web-1', type: 'setParam', payload: { componentId: 'R1', name: 'resistance', text: '4,7 kΩ' } });
    client.dispose();
  });

  // PR15-P3-5 (c): a message over the cap is refused here, in pt-BR, and never reaches the host.
  it('refuses a 70 kB command with too_large and never posts it', async () => {
    const { webview, sent } = fakeWebView(() => []);
    const postMessage = vi.spyOn(webview, 'postMessage');
    const client = createBridgeClient(webview);

    const failure = client.request('setParam', { componentId: 'R1', name: 'resistance', text: 'a'.repeat(70_000) });

    await expect(failure).rejects.toBeInstanceOf(BridgeError);
    await expect(failure).rejects.toMatchObject({ code: 'too_large', message: ptBR.messageTooLargeOutbound });
    expect(postMessage).not.toHaveBeenCalled();
    expect(sent).toEqual([]);
    client.dispose();
  });

  it('waits without a timeout for commands that may open a host dialog', async () => {
    vi.useFakeTimers();
    let replyTo = '';
    const { webview, listeners } = fakeWebView((message) => {
      replyTo = message.id;
      return [];
    });
    const client = createBridgeClient(webview, { timeoutMs: 100 });

    const open = client.request('openProject', {});
    await vi.advanceTimersByTimeAsync(60_000);
    listeners.forEach((listener) => listener({ data: JSON.stringify({ v: 1, type: 'statePatch', id: 'core-1', replyTo, payload: { revision: 1 } }) }));

    await expect(open).resolves.toMatchObject({ type: 'statePatch' });
  });

  it('stops listening after dispose', () => {
    const { webview, listeners } = fakeWebView(() => []);
    const client = createBridgeClient(webview);
    expect(listeners.size).toBe(1);

    client.dispose();

    expect(listeners.size).toBe(0);
  });
});

describe('parseEvent', () => {
  it.each([
    [{ v: 1, type: 'pong' }],
    ['not json'],
    [JSON.stringify([1])],
    [JSON.stringify({ v: 2, type: 'pong' })],
    [JSON.stringify({ v: 1, type: 'ping' })],
    [JSON.stringify({ v: 1, type: 'statePatch' })],
  ])('ignores %j', (data) => {
    expect(parseEvent(data)).toBeUndefined();
  });

  it.each(['pong', 'error', 'stateChanged', 'statePatch', 'solveResult', 'solveStatus', 'diagnosticsSummary'])('reads a %s event', (type) => {
    expect(parseEvent(JSON.stringify({ v: 1, type, id: 'core-1', payload: {} }))?.type).toBe(type);
  });
});
