import { useEditor, useEditorContext } from '../editor/context';
import { fill, ptBR } from '../i18n/pt-BR';
import { CheckIcon, RedoIcon, UndoIcon, WarningIcon, Wordmark } from './icons';
import { Menu, type MenuItem } from './Menu';
import type { ComponentView, DocumentView } from '../../../schemas/generated/bridge.v1';
import { currentScenario, scenarios, showsScenarios, switchCaption, type ScenarioId } from './scenario';

const scenarioLabels: Record<ScenarioId, string> = { A: ptBR.scenarioA, B: ptBR.scenarioB, C: ptBR.scenarioC };

export function TopBar({
  coreVersion,
  diagnostics,
  onOpened,
  simulationOpen,
  onToggleSimulation,
  assistantOpen,
  onToggleAssistant,
  onOpenSettings,
}: {
  coreVersion: string;
  diagnostics: MenuItem[];
  onOpened: () => void;
  simulationOpen: boolean;
  onToggleSimulation: () => void;
  assistantOpen: boolean;
  onToggleAssistant: () => void;
  onOpenSettings: () => void;
}) {
  const { actions } = useEditorContext();
  const document = useEditor((state) => state.document);
  const history = useEditor((state) => state.history);
  const components = useEditor((state) => state.components);

  const caption = switchCaption(components);

  const projectItems: MenuItem[] = [
    { label: ptBR.newProject, onSelect: () => void actions.send('newProject', {}).then(onOpened) },
    { label: ptBR.openProject, onSelect: () => void actions.send('openProject', {}).then(onOpened) },
    { label: ptBR.openExample, onSelect: () => void actions.send('openProject', { example: 'REF-1' }).then(onOpened) },
    { label: ptBR.save, onSelect: actions.save },
    { label: ptBR.saveAs, onSelect: actions.saveAs },
  ];

  return (
    <header className="topbar">
      <Wordmark label={ptBR.appTitle} />
      <div className="divider" />
      <div className="doc">
        <span className="doc-name" title={document?.name}>
          {document?.name}
        </span>
        {document && (
          <span className={`doc-status doc-${document.saveState}`}>
            {document.saveState === 'saved' && <CheckIcon />}
            {document.saveState === 'unsaved' && <span className="dot-ring" aria-hidden="true" />}
            {document.saveState === 'failed' && <WarningIcon />}
            {document.status}
            <span className="doc-autosave">· {fill(ptBR.autosaveEvery, { interval: document.autosave })}</span>
          </span>
        )}
      </div>
      <div className="history">
        <button type="button" className="icon-button" aria-label={ptBR.undo} title={ptBR.undo} disabled={!history.canUndo} onClick={actions.undo}>
          <UndoIcon />
        </button>
        <button type="button" className="icon-button" aria-label={ptBR.redo} title={ptBR.redo} disabled={!history.canRedo} onClick={actions.redo}>
          <RedoIcon />
        </button>
      </div>
      <div className="spacer" />
      <ScenarioSelector document={document} components={components} onChoose={(id) => void actions.setScenario(id)} />
      {caption !== '' && <span className="mono switch-caption">{caption}</span>}
      <div className="spacer" />
      <button
        type="button"
        className={simulationOpen ? 'button sim-toggle sim-toggle-on' : 'button sim-toggle'}
        aria-pressed={simulationOpen}
        title={ptBR.simulationToggle}
        onClick={onToggleSimulation}
      >
        {ptBR.simulation}
      </button>
      <button
        type="button"
        className={assistantOpen ? 'button sim-toggle sim-toggle-on' : 'button sim-toggle'}
        aria-pressed={assistantOpen}
        title={ptBR.assistantToggle}
        onClick={onToggleAssistant}
      >
        {ptBR.assistant}
      </button>
      <button type="button" className="button button-quiet" onClick={onOpenSettings}>
        {ptBR.settings}
      </button>
      <Menu label={ptBR.projectMenu} items={projectItems} />
      <Menu
        label={ptBR.diagnosticsMenu}
        items={diagnostics}
        footer={coreVersion === '' ? undefined : <span className="mono">{fill(ptBR.version, { version: coreVersion })}</span>}
      />
    </header>
  );
}

/** The Noite/Dia selector, shown only for REF-1 (PR15-P3-11). One choice sets S1 and S2 in one undo step. */
export function ScenarioSelector({
  document,
  components,
  onChoose,
}: {
  document: DocumentView | undefined;
  components: ReadonlyMap<string, ComponentView>;
  onChoose: (id: ScenarioId) => void;
}) {
  if (!showsScenarios(document, components)) {
    return null;
  }

  const active = currentScenario(components);
  return (
    <div className="scenario">
      <p className="label">{ptBR.scenario}</p>
      <div className="segmented" role="radiogroup" aria-label={ptBR.scenario}>
        {scenarios.map((scenario) => (
          <button
            key={scenario.id}
            type="button"
            role="radio"
            aria-checked={active === scenario.id}
            className={active === scenario.id ? 'segment segment-on' : 'segment'}
            onClick={() => onChoose(scenario.id)}
          >
            <span className="mono">{scenario.id}</span>
            <span>{scenarioLabels[scenario.id]}</span>
          </button>
        ))}
      </div>
    </div>
  );
}
