import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { ComponentView, DocumentView } from '../../../schemas/generated/bridge.v1';
import type { BridgeClient } from '../bridge/client';
import { EditorActions } from '../editor/actions';
import { EditorStore } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { showsScenarios } from './scenario';
import { ScenarioSelector } from './TopBar';

// PR15-P3-11: the Noite/Dia selector is for REF-1 only, and one choice is one command.
function switchView(id: string, state: 'open' | 'closed'): ComponentView {
  return {
    id,
    type: 'switch',
    typeLabel: 'Chave',
    x: 0,
    y: 0,
    rotation: 0,
    summary: state === 'open' ? 'aberta' : 'fechada',
    params: [{ name: 'state', label: 'Estado', kind: 'choice', display: state, unit: '', required: true }],
    pins: [],
  };
}

const switches = new Map([
  ['S1', switchView('S1', 'open')],
  ['S2', switchView('S2', 'closed')],
]);
const ref1: DocumentView = { name: 'REF-1 painel solar, bateria e LEDs', saveState: 'unsaved', status: 'Ainda não salvo', autosave: '2 min', scenarios: true };
const other: DocumentView = { name: 'Projeto sem nome', saveState: 'unsaved', status: 'Ainda não salvo', autosave: '2 min' };

describe('PR15-P3-11: scenario selector', () => {
  it('shows Noite/Dia for REF-1 with the active scenario checked', () => {
    const markup = renderToStaticMarkup(<ScenarioSelector document={ref1} components={switches} onChoose={() => undefined} />);

    expect(markup).toContain(ptBR.scenarioA);
    expect(markup).toContain(ptBR.scenarioC);
    expect(markup).toMatch(/aria-checked="true"[^>]*>.*?A</);
  });

  it('a circuit with S1 and S2 that is not REF-1 shows no selector', () => {
    expect(showsScenarios(other, switches)).toBe(false);
    expect(renderToStaticMarkup(<ScenarioSelector document={other} components={switches} onChoose={() => undefined} />)).toBe('');
  });

  it('REF-1 without its switches shows no selector', () => {
    expect(showsScenarios(ref1, new Map([['S1', switchView('S1', 'open')]]))).toBe(false);
  });

  it('a choice sends one setScenario command, not two setParam', async () => {
    const sent: { type: string; payload: unknown }[] = [];
    const client = {
      request: (type: string, payload: unknown) => {
        sent.push({ type, payload });
        return Promise.resolve(undefined);
      },
    } as unknown as BridgeClient;

    await new EditorActions(client, new EditorStore()).setScenario('B');

    expect(sent).toEqual([{ type: 'setScenario', payload: { scenario: 'B' } }]);
  });
});
