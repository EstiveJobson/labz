import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { AssistantStatusEvent, DocumentView } from '../../../schemas/generated/bridge.v1';
import { ptBR } from '../i18n/pt-BR';
import { fixture } from '../test/fixtures';
import { SettingsView, submitKey } from './SettingsDialog';

const noop = () => undefined;
const actions = { setAssistantSettings: () => Promise.resolve(undefined), setAutosaveInterval: () => Promise.resolve(undefined) };
const status = () => fixture<AssistantStatusEvent>('assistant-status.json').payload;
const document: DocumentView = { name: 'REF-1', saveState: 'saved', status: 'Salvo', autosave: '2 min' };

function render(keySource: 'none' | 'stored' | 'environment', keyText = ''): string {
  return renderToStaticMarkup(
    <SettingsView
      actions={actions}
      status={{ ...status(), keySource, available: keySource !== 'none' }}
      document={document}
      keyText={keyText}
      onKeyText={noop}
      onSaveKey={noop}
      onClose={noop}
    />,
  );
}

describe('Configurações', () => {
  // AI-1 and BRG-6 (web): the key is typed in a password field; the core only says where the key comes from.
  it('takes the key in a password field and shows only its source', () => {
    const markup = render('stored');

    expect(markup).toMatch(/<input class="mono" type="password" autoComplete="off"[^>]*value=""/);
    expect(markup).toContain(ptBR.keyStored);
    expect(markup).toContain(`>${ptBR.keyClear}</button>`);
    expect(markup).toContain(ptBR.keyHint);
  });

  // PR17-P3-1: after Salvar the field is empty and the typed key went to the core once, trimmed.
  it('empties the key field when the key is saved', () => {
    const fakeKey = ['xai', '-', 't'.repeat(30)].join('');
    let field = '';
    const sent: string[] = [];
    const type = (text: string) => {
      field = text;
    };

    type(` ${fakeKey} `);
    expect(render('none', field)).toContain(`value=" ${fakeKey} "`);
    submitKey(field, type, (key) => sent.push(key));

    expect(field).toBe('');
    expect(sent).toEqual([fakeKey]);
    expect(render('stored', field)).toMatch(/type="password"[^>]*value=""/);
    expect(render('stored', field)).not.toContain(fakeKey);
  });

  it('sends nothing for a blank key and still empties the field', () => {
    let field = '   ';
    const sent: string[] = [];

    submitKey(field, (text) => (field = text), (key) => sent.push(key));

    expect(field).toBe('');
    expect(sent).toEqual([]);
  });

  it('says when the key comes from XAI_API_KEY or is missing', () => {
    expect(render('environment')).toContain(ptBR.keyEnvironment);
    expect(render('environment')).not.toContain(ptBR.keyClear);
    const none = render('none');
    expect(none).toContain(ptBR.keyNone);
    expect(none).toMatch(/type="submit" class="button button-primary" disabled="">/);
  });

  it('offers the models the core lists, with the current one selected', () => {
    const markup = render('stored');

    expect(markup).toContain('<option value="grok-4.3" selected="">Grok 4.3 (padrão)</option>');
    expect(markup).toContain('<option value="grok-4.7">Grok 4.7 (casos complexos)</option>');
  });

  it('keeps the autosave interval as a core display string', () => {
    expect(render('none')).toContain('value="2 min"');
  });
});
