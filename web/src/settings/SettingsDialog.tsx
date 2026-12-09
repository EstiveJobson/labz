import { useEffect, useState } from 'react';
import type { DocumentView } from '../../../schemas/generated/bridge.v1';
import type { EditorActions } from '../editor/actions';
import { useEditor, useEditorContext } from '../editor/context';
import type { AssistantStatus } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { Field } from '../ui/Field';

/**
 * Configurações: the xAI key, the Grok model and the autosave interval. The key is typed here, sent to the
 * core once and cleared; the core keeps it protected and only ever says where it comes from (BRG-6).
 */
export function SettingsDialog({ onClose }: { onClose: () => void }) {
  const { actions } = useEditorContext();
  const status = useEditor((state) => state.assistantStatus);
  const document = useEditor((state) => state.document);
  const [key, setKey] = useState('');

  useEffect(() => {
    void actions.requestAssistantStatus();
  }, [actions]);

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        onClose();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  return (
    <SettingsView
      actions={actions}
      status={status}
      document={document}
      keyText={key}
      onKeyText={setKey}
      onSaveKey={() => submitKey(key, setKey, (typed) => void actions.setAssistantSettings({ key: typed }))}
      onClose={onClose}
    />
  );
}

/**
 * Saving the key: the field is cleared at once, whatever the core answers, so the key never stays on
 * screen; a key with text is sent trimmed (PR17-P3-1).
 */
export function submitKey(typed: string, setKeyText: (text: string) => void, send: (key: string) => void): void {
  const key = typed.trim();
  setKeyText('');
  if (key !== '') {
    send(key);
  }
}

/** The dialog's markup from a state, without hooks of the store, so tests can render it. */
export function SettingsView({
  actions,
  status,
  document,
  keyText,
  onKeyText,
  onSaveKey,
  onClose,
}: {
  actions: Pick<EditorActions, 'setAssistantSettings' | 'setAutosaveInterval'>;
  status: AssistantStatus | undefined;
  document: DocumentView | undefined;
  keyText: string;
  onKeyText: (text: string) => void;
  onSaveKey: () => void;
  onClose: () => void;
}) {
  const source = status?.keySource ?? 'none';
  const sourceText = source === 'stored' ? ptBR.keyStored : source === 'environment' ? ptBR.keyEnvironment : ptBR.keyNone;

  return (
    <div className="dialog-backdrop">
      <div className="dialog" role="dialog" aria-modal="true" aria-label={ptBR.settingsTitle}>
        <div className="dialog-head">
          <h2 className="dialog-title">{ptBR.settingsTitle}</h2>
          <button type="button" className="icon-button" aria-label={ptBR.closeSettings} onClick={onClose}>
            ×
          </button>
        </div>

        <section className="stack">
          <p className="label">{ptBR.keyTitle}</p>
          <p className={source === 'none' ? 'assistant-status assistant-off' : 'hint'} role="status">
            {sourceText}
          </p>
          <form
            className="stack"
            onSubmit={(event) => {
              event.preventDefault();
              onSaveKey();
            }}
          >
            <label className="field">
              {ptBR.keyField}
              <input
                className="mono"
                type="password"
                autoComplete="off"
                spellCheck={false}
                maxLength={400}
                value={keyText}
                placeholder={ptBR.keyPlaceholder}
                onChange={(event) => onKeyText(event.target.value)}
              />
            </label>
            <div className="actions-row">
              <button type="submit" className="button button-primary" disabled={keyText.trim() === ''}>
                {ptBR.keySave}
              </button>
              {source === 'stored' && (
                <button type="button" className="button" onClick={() => void actions.setAssistantSettings({ clearKey: true })}>
                  {ptBR.keyClear}
                </button>
              )}
            </div>
          </form>
          <p className="hint">{ptBR.keyHint}</p>
        </section>

        {status && (
          <section className="stack">
            <label className="field">
              {ptBR.model}
              <select
                className="select"
                value={status.model}
                onChange={(event) => void actions.setAssistantSettings({ model: event.target.value })}
              >
                {status.models.map((model) => (
                  <option key={model.id} value={model.id}>
                    {model.label}
                  </option>
                ))}
              </select>
            </label>
          </section>
        )}

        {document && (
          <section className="stack">
            <p className="label">{ptBR.autosaveTitle}</p>
            <Field key={`autosave:${document.autosave}`} label={ptBR.autosave} value={document.autosave} onCommit={(text) => actions.setAutosaveInterval(text)} />
          </section>
        )}
      </div>
    </div>
  );
}
