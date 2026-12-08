import { useEditor, useEditorContext } from '../editor/context';
import { fill, ptBR } from '../i18n/pt-BR';
import { CheckIcon, RedoIcon, UndoIcon, WarningIcon, Wordmark } from './icons';
import { Menu, type MenuItem } from './Menu';
import { currentScenario, hasScenarioSwitches, scenarios, switchCaption, type ScenarioId } from './scenario';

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

  const showScenarios = hasScenarioSwitches(components);
  const active = showScenarios ? currentScenario(components) : undefined;
  const caption = switchCaption(components);

  const setScenario = async (id: ScenarioId) => {
    const scenario = scenarios.find((item) => item.id === id)!;
    await actions.setParam('S1', 'state', scenario.s1);
    await actions.setParam('S2', 'state', scenario.s2);
  };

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
      {showScenarios && (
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
                onClick={() => void setScenario(scenario.id)}
              >
                <span className="mono">{scenario.id}</span>
                <span>{scenarioLabels[scenario.id]}</span>
              </button>
            ))}
          </div>
        </div>
      )}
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
