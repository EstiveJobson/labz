import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { ptBR } from '../i18n/pt-BR';
import { createBridgeClient, parseEvent, readEvent } from './client';
import { checkMessageSize, maxMessageBytes, utf8Length } from './limits';
import type { WebViewLike } from './webview';

const limitsFile = new URL('../../../schemas/bridge.limits.json', import.meta.url);

/** A pong padded with an extra field so the whole message is exactly `bytes` UTF-8 bytes. */
function paddedPong(bytes: number, filler = 'a'): string {
  const head = '{"v":1,"type":"pong","id":"core-1","replyTo":"web-1","payload":{"coreVersion":"0.1.0","contractVersion":1},"pad":"';
  const tail = '"}';
  const room = bytes - utf8Length(head) - utf8Length(tail);
  const unit = utf8Length(filler);
  const text = head + filler.repeat(Math.floor(room / unit)) + 'a'.repeat(room % unit) + tail;
  expect(utf8Length(text)).toBe(bytes);
  return text;
}

describe('message size cap', () => {
  it('uses the limit shared with the core', () => {
    const shared = JSON.parse(readFileSync(limitsFile, 'utf8')) as { maxMessageBytes: number };
    expect(maxMessageBytes).toBe(65536);
    expect(shared.maxMessageBytes).toBe(maxMessageBytes);
  });

  it('accepts 65536 bytes and refuses 65537 in both directions', () => {
    expect(checkMessageSize('a'.repeat(65536), 'outbound')).toBeUndefined();
    expect(checkMessageSize('a'.repeat(65537), 'outbound')).toBe(ptBR.messageTooLargeOutbound);
    expect(checkMessageSize('a'.repeat(65536), 'inbound')).toBeUndefined();
    expect(checkMessageSize('a'.repeat(65537), 'inbound')).toBe(ptBR.messageTooLargeInbound);
  });

  it('measures multibyte text in UTF-8 bytes, not characters', () => {
    // "é" is 2 bytes and "😀" is 4 bytes (two UTF-16 code units).
    expect(utf8Length('é')).toBe(2);
    expect(utf8Length('😀')).toBe(4);
    expect(checkMessageSize('é'.repeat(32768), 'outbound')).toBeUndefined();
    expect(checkMessageSize('é'.repeat(32769), 'outbound')).toBe(ptBR.messageTooLargeOutbound);
    expect(checkMessageSize('😀'.repeat(16384), 'inbound')).toBeUndefined();
    expect(checkMessageSize('😀'.repeat(16384) + 'a', 'inbound')).toBe(ptBR.messageTooLargeInbound);
  });

  it('parses an event of exactly 65536 bytes', () => {
    const event = parseEvent(paddedPong(65536));
    expect(event?.type).toBe('pong');
  });

  it('refuses an event of 65537 bytes before parsing it', () => {
    expect(readEvent(paddedPong(65537))).toEqual({ refused: ptBR.messageTooLargeInbound });
    expect(parseEvent(paddedPong(65537))).toBeUndefined();
  });

  it('refuses a multibyte event over the cap even when it has fewer than 65536 characters', () => {
    const text = paddedPong(65538, 'é');
    expect(text.length).toBeLessThan(65536);
    expect(readEvent(text)).toEqual({ refused: ptBR.messageTooLargeInbound });
  });

  it('reports a refused event through onRefused and leaves the command pending', async () => {
    const listeners = new Set<(event: { data: unknown }) => void>();
    const webview: WebViewLike = {
      postMessage() {
        queueMicrotask(() => listeners.forEach((listener) => listener({ data: paddedPong(65537) })));
      },
      addEventListener: (_type, listener) => listeners.add(listener),
      removeEventListener: (_type, listener) => listeners.delete(listener),
    };
    const refused: string[] = [];
    const client = createBridgeClient(webview, { timeoutMs: 50, onRefused: (message) => refused.push(message) });

    await expect(client.ping()).rejects.toMatchObject({ code: 'timeout' });
    expect(refused).toEqual([ptBR.messageTooLargeInbound]);
    client.dispose();
  });
});
