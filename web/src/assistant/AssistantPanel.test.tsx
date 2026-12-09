import { readFileSync, readdirSync, statSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { AssistantMode, AssistantProgressEvent, AssistantReplyEvent, AssistantStatusEvent, DocumentView, ProposalUpdatedEvent } from '../../../schemas/generated/bridge.v1';
import { parseEvent } from '../bridge/client';
import { EditorStore } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { fixture, stateChanged, stringsOf } from '../test/fixtures';
import { AssistantView, type AssistantData } from './AssistantPanel';

const noop = () => undefined;
const reply = () => fixture<AssistantReplyEvent>('assistant-reply.json');
const status = () => fixture<AssistantStatusEvent>('assistant-status.json');
const failed = () => fixture<AssistantProgressEvent>('assistant-progress.json');
const updated = () => fixture<ProposalUpdatedEvent>('proposal-updated.json');

const document: DocumentView = {
  name: 'REF-1',
  saveState: 'unsaved',
  status: 'Alterações não salvas',
  autosave: '2 min',
  history: [
    { at: '07/12/2026 15:04', source: 'grok', change: 'R1.resistance: 150 Ω → 180 Ω' },
    { at: '07/12/2026 14:00', source: 'user', change: 'Projeto criado' },
  ],
};

function textNodes(markup: string): string[] {
  return [...markup.matchAll(/>([^<]+)</g)].map((match) => decode(match[1]!).trim()).filter((text) => text !== '');
}

function decode(text: string): string {
  return text.replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&#x27;/g, "'");
}

function render(state: Partial<AssistantData>, mode: AssistantMode = 'question', text = ''): string {
  return renderToStaticMarkup(
    <AssistantView
      state={{ status: undefined, progress: undefined, reply: undefined, proposalUpdate: undefined, document: undefined, ...state }}
      mode={mode}
      text={text}
      onMode={noop}
      onText={noop}
      onSend={noop}
      onCancel={noop}
      onDecide={noop}
      onExample={noop}
      onBlank={noop}
      onOpenSettings={noop}
    />,
  );
}

describe('Assistente panel', () => {
  const core = stringsOf([reply(), status(), failed(), updated(), document]);
  const catalog = new Set<string>(Object.values(ptBR));
  const allowed = (text: string) => core.has(text) || catalog.has(text) || text === '→';

  // AI-6 (web): a number that matches no engine result shows the icon and the words "não verificado".
  it('marks unverified numbers with an icon and words, and verified ones with their result id', () => {
    const markup = render({ status: status().payload, reply: reply().payload });

    expect(markup).toMatch(/<mark class="unverified"[^>]*>35 mA<span class="unverified-badge"><svg[^>]*>.*?<\/svg>não verificado<\/span><\/mark>/);
    expect(markup).toContain('title="Confere com o resultado do motor R1.I."');
    expect(markup).toContain('>19,87 mA</span>');
    expect(markup.match(/não verificado</g)).toHaveLength(1);
  });

  // BRG-2: every number on the panel is a string the core sent.
  it('shows no number of its own', () => {
    const markup = render({ status: status().payload, reply: reply().payload, document });

    const numeric = textNodes(markup).filter((text) => /\d/.test(text));
    expect(numeric).toEqual(expect.arrayContaining(['19,87 mA', '35 mA', '150 Ω', '180 Ω', '07/12/2026 15:04']));
    expect(numeric.filter((text) => !allowed(text))).toEqual([]);
  });

  // D5 and AI-7 (web): the card says the values are not verified yet, and offers Aceitar and Recusar until decided.
  it('shows a change proposal with Aceitar and Recusar until it is decided', () => {
    const open = render({ reply: reply().payload });
    expect(open).toContain(ptBR.proposalNotVerified);
    expect(open).toContain(`>${ptBR.accept}</button>`);
    expect(open).toContain(`>${ptBR.reject}</button>`);
    expect(open).toContain('R1 · resistência');

    const decided = render({ reply: reply().payload, proposalUpdate: updated().payload });
    expect(decided).not.toContain(`>${ptBR.accept}</button>`);
    expect(decided).toContain(ptBR.proposalAccepted);
  });

  // AI-7 (web): the history shows which changes came from the assistant.
  it('lists the project history with the grok source', () => {
    const markup = render({ document });
    expect(markup).toContain(`history-source history-grok">${ptBR.sourceGrok}</span>`);
    expect(markup).toContain(`history-source">${ptBR.sourceUser}</span>`);
    expect(markup).toContain('R1.resistance: 150 Ω → 180 Ω');
    expect(render({})).toContain(ptBR.noHistory);
  });

  // AI-8 (web): offline, the core's pt-BR status is an alert; an idea offers REF-1 and a blank project instead.
  it('shows the offline status and the fallbacks for an idea', () => {
    const progress = { ...failed().payload, mode: 'idea' as const };
    const markup = render({ progress }, 'idea');

    expect(markup).toContain('role="alert"');
    expect(markup).toContain(progress.message);
    expect(markup).toContain(`>${ptBR.fallbackExample}</button>`);
    expect(markup).toContain(`>${ptBR.fallbackBlank}</button>`);
  });

  it('points to Configurações when there is no key', () => {
    const none = { ...status().payload, available: false, keySource: 'none' as const, message: 'Assistente sem chave.' };
    const progress = { requestId: 1, mode: 'question' as const, state: 'unavailable' as const, message: 'Assistente sem chave.' };
    const markup = render({ status: none, progress });

    expect(markup.match(new RegExp(`>${ptBR.openSettings}</button>`, 'g'))).toHaveLength(2);
    expect(markup).not.toContain(ptBR.fallbackExample);
  });

  it('shows the refusal reasons after the retry', () => {
    const refused = { requestId: 2, mode: 'idea' as const, segments: [{ text: 'O Grok não chegou a uma proposta válida.' }], rejection: { reasons: ['O circuito não tem terra.'] as [string, ...string[]] } };
    const markup = render({ reply: refused }, 'idea');

    expect(markup).toContain(ptBR.refusedReasons);
    expect(markup).toContain('<li>O circuito não tem terra.</li>');
    expect(markup).not.toContain(ptBR.accept);
  });

  it('disables Enviar while a request runs and offers Cancelar', () => {
    const running = render({ progress: { requestId: 3, mode: 'question', state: 'running' } }, 'question', 'Por quê?');
    expect(running).toMatch(/<button type="button" class="button button-primary" disabled="">Enviar<\/button>/);
    expect(running).toContain(`>${ptBR.cancelAssistant}</button>`);
    expect(running).toContain(ptBR.assistantRunning);

    const idle = render({}, 'question', 'Por quê?');
    expect(idle).toMatch(/<button type="button" class="button button-primary">Enviar<\/button>/);
    expect(render({}, 'question', '   ')).toMatch(/disabled="">Enviar/);
  });
});

describe('assistant events in the store', () => {
  it('reads the four events and keeps only the newest request', () => {
    for (const name of ['assistant-status.json', 'assistant-progress.json', 'assistant-reply.json', 'proposal-updated.json']) {
      expect(parseEvent(readFileSync(path.join(validDir, name), 'utf8'))?.type).toBeDefined();
    }

    const store = new EditorStore();
    store.apply(status());
    store.apply({ ...failed(), payload: { requestId: 3, mode: 'question', state: 'running' } });
    store.apply({ ...failed(), payload: { requestId: 3, mode: 'question', state: 'scheduled' } });
    expect(store.getState().assistantProgress?.state).toBe('running');
    store.apply({ ...failed(), payload: { requestId: 2, mode: 'question', state: 'done' } });
    expect(store.getState().assistantProgress?.requestId).toBe(3);

    store.apply(reply());
    store.apply({ ...updated(), payload: { proposalId: 99, status: 'accepted' } });
    expect(store.getState().proposalUpdate).toBeUndefined();
    store.apply(updated());
    expect(store.getState().proposalUpdate?.status).toBe('accepted');

    store.apply({ ...reply(), payload: { ...reply().payload, requestId: 1 } });
    expect(store.getState().assistantReply?.requestId).toBe(3);
    expect(store.getState().assistantStatus?.keySource).toBe('stored');
  });

  // PR17-P2-1: the core forgets proposals when another project loads, so the card goes too.
  it('a new project clears the proposal card', () => {
    const store = new EditorStore();
    const first = stateChanged();
    store.apply(first);
    store.apply(reply());
    store.apply(updated());

    store.apply({ ...first, payload: { ...first.payload, revision: first.payload.revision + 1 } });
    expect(store.getState().assistantReply?.proposal).toBeDefined();
    expect(store.getState().proposalUpdate).toBeDefined();

    store.apply({ ...first, payload: { ...first.payload, revision: first.payload.revision + 2, document: { ...first.payload.document, id: 'outro-projeto' } } });
    expect(store.getState().assistantReply).toBeUndefined();
    expect(store.getState().proposalUpdate).toBeUndefined();
  });
});

// BRG-6 and the CSP (connect-src 'none'): the web never calls xAI or any other server itself.
describe('the web never talks to xAI', () => {
  it('has no fetch, XMLHttpRequest, WebSocket or xAI address in its sources', () => {
    const forbidden = [/\bfetch\(/, /XMLHttpRequest/, /new WebSocket/, /x\.ai\b/i, /api\.x\.ai/i];
    const files = sources(srcDir);
    expect(files.length).toBeGreaterThan(20);

    const offenders = files.flatMap((file) => {
      const text = readFileSync(file, 'utf8');
      return forbidden.filter((pattern) => pattern.test(text)).map((pattern) => `${path.relative(srcDir, file)}: ${pattern}`);
    });

    expect(offenders).toEqual([]);
  });
});

const srcDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const validDir = path.resolve(srcDir, '..', '..', 'schemas', 'fixtures', 'bridge.v1', 'valid');

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = path.join(dir, entry);
    if (statSync(full).isDirectory()) {
      return sources(full);
    }

    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}
