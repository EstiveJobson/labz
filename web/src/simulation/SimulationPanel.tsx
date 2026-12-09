import { memo, useMemo, useState } from 'react';
import type { ComponentView, SimulationAnalysis, WireView } from '../../../schemas/generated/bridge.v1';
import { useEditor, useEditorContext } from '../editor/context';
import { EditorStore, type EditorState, type SimulationProgress, type SimulationResult } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { WarningIcon } from '../ui/icons';
import { Plot } from './Plot';
import { curvesKey, filterAbove, filterCurves, hasMainCurves, mainOnlyHidden, toggleCurve } from './legend';
import { plotGroups, seriesColor, type PlotGroup } from './plotOptions';

/** The texts typed for each analysis. The core parses them; the web never reads a number from them. */
export interface SimulationForm {
  analysis: SimulationAnalysis;
  dc: { source: string; start: string; stop: string; step: string };
  ac: { source: string; output: string; fStart: string; fStop: string; pointsPerDecade: string };
  tran: { step: string; stop: string };
}

// What a new screen suggests: REF-1's battery swept from 9 V to 13 V (SIM-6), a Bode plot over four
// decades (SIM-5), and five time constants of the 1 s RC reference at τ/1000 (SIM-4).
export const initialForm: SimulationForm = {
  analysis: 'op',
  dc: { source: '', start: '9 V', stop: '13 V', step: '10 mV' },
  ac: { source: '', output: '', fStart: '10 Hz', fStop: '100 kHz', pointsPerDecade: '100' },
  tran: { step: '1 ms', stop: '5 s' },
};

const analyses: readonly { id: SimulationAnalysis; label: string }[] = [
  { id: 'op', label: ptBR.analysisOp },
  { id: 'dc', label: ptBR.analysisDc },
  { id: 'ac', label: ptBR.analysisAc },
  { id: 'tran', label: ptBR.analysisTran },
];

const sourceTypes: ReadonlySet<ComponentView['type']> = new Set(['dc_voltage_source', 'battery', 'solar_panel']);

/** The Simulação screen: settings, progress and cancel, plots, values with their source, and the raw log. */
export function SimulationPanel() {
  const { actions } = useEditorContext();
  const simulation = useEditor((state) => state.simulation);
  const simulationProgress = useEditor((state) => state.simulationProgress);
  const revision = useEditor((state) => state.revision);
  const sourceKey = useEditor(sourcesKey);
  const netKey = useEditor((state) => netsKey(state.wires));
  const [form, setForm] = useState<SimulationForm>(initialForm);
  const [showLog, setShowLog] = useState(false);

  // Sources change only when components are added, removed or retyped; nets only when wiring does.
  const sources = useMemo(() => (sourceKey === '' ? [] : sourceKey.split('\n')), [sourceKey]);
  const nets = useMemo(() => (netKey === '' ? [] : netKey.split('\n')), [netKey]);

  const simulate = () => {
    const settings = settingsFor(form, sources, nets);
    void actions.simulate(form.analysis, settings);
  };

  return (
    <SimulationView
      state={{ simulation, simulationProgress, revision }}
      form={form}
      sources={sources}
      nets={nets}
      showLog={showLog}
      onForm={setForm}
      onSimulate={simulate}
      onCancel={() => void actions.cancelSimulation()}
      onToggleLog={() => setShowLog((value) => !value)}
    />
  );
}

export type SimulationData = Pick<EditorState, 'simulation' | 'simulationProgress' | 'revision'>;

/** The screen's markup from a state, without hooks of the store, so tests can render it. */
export function SimulationView({
  state,
  form,
  sources,
  nets,
  showLog,
  onForm,
  onSimulate,
  onCancel,
  onToggleLog,
}: {
  state: SimulationData;
  form: SimulationForm;
  sources: readonly string[];
  nets: readonly string[];
  showLog: boolean;
  onForm: (form: SimulationForm) => void;
  onSimulate: () => void;
  onCancel: () => void;
  onToggleLog: () => void;
}) {
  const progress = state.simulationProgress;
  const busy = progress?.state === 'scheduled' || progress?.state === 'running';
  const result = state.simulation;

  return (
    <section className="simulation" aria-label={ptBR.simulation}>
      <div className="sim-head">
        <div className="segmented" role="radiogroup" aria-label={ptBR.analysis}>
          {analyses.map((item) => (
            <button
              key={item.id}
              type="button"
              role="radio"
              aria-checked={form.analysis === item.id}
              className={form.analysis === item.id ? 'segment segment-on' : 'segment'}
              onClick={() => onForm({ ...form, analysis: item.id })}
            >
              <span className="mono">.{item.id}</span>
              <span>{item.label}</span>
            </button>
          ))}
        </div>
        <Settings form={form} sources={sources} nets={nets} onForm={onForm} />
        <div className="sim-actions">
          <button type="button" className="button button-primary" disabled={busy} onClick={onSimulate}>
            {ptBR.simulate}
          </button>
          {busy && (
            <button type="button" className="button" onClick={onCancel}>
              {ptBR.cancelSimulation}
            </button>
          )}
          <ProgressIndicator progress={progress} />
          {result && (
            <button type="button" className="text-button" aria-expanded={showLog} onClick={onToggleLog}>
              {showLog ? ptBR.simHideLog : ptBR.simShowLog}
            </button>
          )}
        </div>
      </div>
      {result ? (
        <SimulationBody result={result} stale={!EditorStore.simulationCurrent(state)} showLog={showLog} />
      ) : (
        <div className="sim-empty">
          <p className="hint">{ptBR.simNoResult}</p>
          <p className="hint">{ptBR.simSettingsHint}</p>
        </div>
      )}
    </section>
  );
}

function Settings({ form, sources, nets, onForm }: { form: SimulationForm; sources: readonly string[]; nets: readonly string[]; onForm: (form: SimulationForm) => void }) {
  if (form.analysis === 'op') {
    return null;
  }

  if (form.analysis === 'tran') {
    const set = (key: keyof SimulationForm['tran']) => (text: string) => onForm({ ...form, tran: { ...form.tran, [key]: text } });
    return (
      <div className="sim-settings">
        <TextSetting label={ptBR.simStep} value={form.tran.step} onChange={set('step')} />
        <TextSetting label={ptBR.simStop} value={form.tran.stop} onChange={set('stop')} />
      </div>
    );
  }

  if (form.analysis === 'dc') {
    const set = (key: keyof SimulationForm['dc']) => (text: string) => onForm({ ...form, dc: { ...form.dc, [key]: text } });
    return (
      <div className="sim-settings">
        <ChoiceSetting label={ptBR.simSource} value={pick(form.dc.source, sources)} options={sources} empty={ptBR.simNoSources} onChange={set('source')} />
        <TextSetting label={ptBR.simStart} value={form.dc.start} onChange={set('start')} />
        <TextSetting label={ptBR.simStop} value={form.dc.stop} onChange={set('stop')} />
        <TextSetting label={ptBR.simStep} value={form.dc.step} onChange={set('step')} />
      </div>
    );
  }

  const set = (key: keyof SimulationForm['ac']) => (text: string) => onForm({ ...form, ac: { ...form.ac, [key]: text } });
  return (
    <div className="sim-settings">
      <ChoiceSetting label={ptBR.simSource} value={pick(form.ac.source, sources)} options={sources} empty={ptBR.simNoSources} onChange={set('source')} />
      <ChoiceSetting label={ptBR.simOutput} value={pickOutput(form.ac.output, nets)} options={nets} empty={ptBR.simNoNets} onChange={set('output')} />
      <TextSetting label={ptBR.simFStart} value={form.ac.fStart} onChange={set('fStart')} />
      <TextSetting label={ptBR.simFStop} value={form.ac.fStop} onChange={set('fStop')} />
      <TextSetting label={ptBR.simPointsPerDecade} value={form.ac.pointsPerDecade} onChange={set('pointsPerDecade')} />
    </div>
  );
}

function TextSetting({ label, value, onChange }: { label: string; value: string; onChange: (text: string) => void }) {
  return (
    <label className="field sim-field">
      {label}
      <input className="mono" value={value} title={ptBR.simSettingsHint} spellCheck={false} onChange={(event) => onChange(event.target.value)} />
    </label>
  );
}

function ChoiceSetting({
  label,
  value,
  options,
  empty,
  onChange,
}: {
  label: string;
  value: string;
  options: readonly string[];
  empty: string;
  onChange: (text: string) => void;
}) {
  return (
    <label className="field sim-field">
      {label}
      {options.length === 0 ? (
        <span className="hint">{empty}</span>
      ) : (
        <select className="mono" value={value} onChange={(event) => onChange(event.target.value)}>
          {options.map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </select>
      )}
    </label>
  );
}

function ProgressIndicator({ progress }: { progress: SimulationProgress | undefined }) {
  if (!progress) {
    return null;
  }

  const running = progress.state === 'running' || progress.state === 'scheduled';
  // Running with a core text and no fraction: the core says why it waits (the previous run is still
  // finishing). The text replaces "Simulando…".
  const waiting = progress.state === 'running' && progress.fraction === undefined && progress.display !== undefined;
  return (
    <span className={`sim-status sim-${progress.state}`} role="status">
      {progress.state === 'running' && progress.fraction !== undefined && (
        <span className="sim-bar" role="progressbar" aria-label={ptBR.simProgress} aria-valuetext={progress.display}>
          <span className="sim-bar-fill" style={{ width: `${progress.fraction * 100}%` }} />
        </span>
      )}
      <span>{waiting ? progress.display : statusText(progress.state)}</span>
      {running && !waiting && progress.display !== undefined && <span className="mono">{progress.display}</span>}
    </span>
  );
}

function statusText(state: SimulationProgress['state']): string {
  switch (state) {
    case 'scheduled':
      return ptBR.simScheduled;
    case 'running':
      return ptBR.simRunning;
    case 'done':
      return ptBR.simDone;
    case 'cancelled':
      return ptBR.simCancelled;
    case 'blocked':
      return ptBR.simBlocked;
    case 'failed':
      return ptBR.simFailed;
    case 'unavailable':
      return ptBR.simUnavailable;
  }
}

/** Memoized: the plots and tables change only when a new result arrives, not on schematic edits. */
const SimulationBody = memo(function SimulationBody({
  result,
  stale,
  showLog,
}: {
  result: SimulationResult;
  stale: boolean;
  showLog: boolean;
}) {
  const groups = useMemo(() => plotGroups(result), [result]);
  const failed = result.status !== 'done' && result.status !== 'cancelled';
  const side = stale || result.message !== undefined || result.problems.length > 0 || result.values.length > 0 || showLog;

  return (
    <div className="sim-body">
      {groups.length > 0 && (
        <div className="sim-plots">
          {groups.map((group) => (
            <PlotFigure key={group.axis.id} result={result} group={group} />
          ))}
        </div>
      )}
      {side && <SimulationSide result={result} stale={stale} failed={failed} showLog={showLog} wide={groups.length === 0} />}
    </div>
  );
});

/**
 * A plot and its legend. A checkbox per curve hides or shows it, the buttons go back to the main
 * curves or show them all, and a long legend gets a filter box. That is view state for this session only.
 */
function PlotFigure({ result, group }: { result: SimulationResult; group: PlotGroup }) {
  // UX-DC: a .dc sweep starts with the core's main curves; new curves start over from them.
  const key = curvesKey(group.series);
  const [view, setView] = useState(() => ({ key, hidden: mainOnlyHidden(group.series) }));
  const [filter, setFilter] = useState('');
  const hidden = view.key === key ? view.hidden : mainOnlyHidden(group.series);
  if (view.key !== key) {
    setView({ key, hidden });
  }

  const setHidden = (next: ReadonlySet<string>) => setView({ key, hidden: next });
  const main = hasMainCurves(group.series);
  const filtering = group.series.length > filterAbove;
  const listed = new Set(filterCurves(group.series, filtering ? filter : '').map((series) => series.id));

  return (
    <figure className="sim-plot">
      <Plot result={result} group={group} hidden={hidden} label={group.axis.label} />
      <figcaption className="sim-legend" aria-label={`${ptBR.simCurves}: ${group.axis.label}`}>
        {(main || filtering) && (
          <div className="sim-legend-tools">
            {main && (
              <button type="button" className="sim-legend-action" title={ptBR.simMainCurvesHint} onClick={() => setHidden(mainOnlyHidden(group.series))}>
                {ptBR.simMainCurves}
              </button>
            )}
            <button type="button" className="sim-legend-action" onClick={() => setHidden(new Set())}>
              {ptBR.simAllCurves}
            </button>
            {filtering && (
              <input
                type="search"
                className="sim-legend-filter"
                aria-label={ptBR.simFilterCurves}
                placeholder={ptBR.simFilterPlaceholder}
                value={filter}
                onChange={(event) => setFilter(event.target.value)}
              />
            )}
          </div>
        )}
        <ul className="sim-legend-list">
          {/* Colors follow the curve's place in the plot, so filtering or hiding never repaints a curve. */}
          {group.series.map((series, index) =>
            listed.has(series.id) ? (
              <li key={series.id}>
                <label className="sim-legend-item" title={ptBR.simToggleCurve}>
                  <input type="checkbox" checked={!hidden.has(series.id)} onChange={() => setHidden(toggleCurve(hidden, series.id))} />
                  <span className="sim-swatch" style={{ background: seriesColor(index) }} aria-hidden="true" />
                  {series.label}
                </label>
              </li>
            ) : null,
          )}
          {listed.size === 0 && <li className="sim-legend-empty">{ptBR.simNoCurveMatch}</li>}
        </ul>
      </figcaption>
    </figure>
  );
}

/** Out-of-date mark, the error, notes, single values with their source, and the raw log. */
function SimulationSide({ result, stale, failed, showLog, wide }: { result: SimulationResult; stale: boolean; failed: boolean; showLog: boolean; wide: boolean }) {
  return (
      <div className={wide ? 'sim-side sim-side-wide' : 'sim-side'}>
        {stale && (
          <p className="sim-stale" title={ptBR.simStaleHint}>
            <WarningIcon />
            {ptBR.simStale}
          </p>
        )}
        {failed && result.message !== undefined && (
          <div className="sim-banner" role="alert">
            <WarningIcon />
            <span>{result.message}</span>
          </div>
        )}
        {((!failed && result.message !== undefined) || result.problems.length > 0) && (
          <ul className="sim-notes">
            {/* UX-AC: a finished run explains in the core's words why there is no curve, or why it is flat. */}
            {!failed && result.message !== undefined && <li className="sim-note-message">{result.message}</li>}
            {result.problems.map((problem, index) => (
              <li key={`${problem.code}-${index}`}>{problem.message}</li>
            ))}
          </ul>
        )}
        {result.values.length > 0 && (
          <table className={stale ? 'sim-values table-stale' : 'sim-values'} aria-label={ptBR.simValues}>
            <tbody>
              {result.values.map((value) => (
                <tr key={`${value.resultId}-${value.source}`}>
                  <td>{value.label}</td>
                  <td>
                    <span className={`sim-source sim-source-${value.source}`}>{value.source === 'engine' ? ptBR.simEngine : ptBR.simNgspice}</span>
                  </td>
                  <td className="mono num">{value.display}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {showLog && (
          <pre className="sim-log mono" aria-label={ptBR.simLog}>
            {result.log.length === 0 ? ptBR.simEmptyLog : result.log.join('\n')}
          </pre>
        )}
      </div>
  );
}

/** The settings of the chosen analysis, as typed. Empty fields are left out, so the core names what is missing. */
export function settingsFor(form: SimulationForm, sources: readonly string[], nets: readonly string[]): Record<string, string> {
  const filled = (values: Record<string, string>) => Object.fromEntries(Object.entries(values).filter(([, text]) => text.trim() !== ''));
  switch (form.analysis) {
    case 'op':
      return {};
    case 'dc':
      return filled({ ...form.dc, source: pick(form.dc.source, sources) });
    case 'ac':
      return filled({ ...form.ac, source: pick(form.ac.source, sources), output: pickOutput(form.ac.output, nets) });
    case 'tran':
      return filled(form.tran);
  }
}

/** The voltage sources a sweep can drive, in the schematic's order. */
export function sourcesOf(components: ReadonlyMap<string, ComponentView>): string[] {
  return [...components.values()].filter((component) => sourceTypes.has(component.type)).map((component) => component.id);
}

const sourceCache = new WeakMap<ReadonlyMap<string, string>, string>();

/**
 * The source ids joined, cached on the id-to-type map: it is a new map only when a component is
 * added, removed or retyped, which is also the only time the list of sources can change.
 */
export function sourcesKey(state: Pick<EditorState, 'components' | 'componentTypes'>): string {
  let key = sourceCache.get(state.componentTypes);
  if (key === undefined) {
    key = sourcesOf(state.components).join('\n');
    sourceCache.set(state.componentTypes, key);
  }

  return key;
}

const netCache = new WeakMap<ReadonlyMap<string, WireView>, string>();

/** The net ids, sorted and joined, cached per wire map so a drag patch costs one lookup. */
export function netsKey(wires: ReadonlyMap<string, WireView>): string {
  let key = netCache.get(wires);
  if (key === undefined) {
    key = [...new Set([...wires.values()].map((wire) => wire.netId))].sort().join('\n');
    netCache.set(wires, key);
  }

  return key;
}

function pick(chosen: string, options: readonly string[]): string {
  return options.includes(chosen) ? chosen : (options[0] ?? '');
}

// The output of a filter is usually the net called OUT; otherwise the first net that is not ground.
function pickOutput(chosen: string, nets: readonly string[]): string {
  if (nets.includes(chosen)) {
    return chosen;
  }

  return nets.find((net) => net.toUpperCase() === 'OUT') ?? nets.find((net) => net !== '0' && net.toUpperCase() !== 'GND') ?? nets[0] ?? '';
}
