import { memo, useCallback, useState } from 'react';
import type { ProblemView, RatingView } from '../../../schemas/generated/bridge.v1';
import { useEditor, useEditorContext } from '../editor/context';
import type { EditorState, Selection, SolveResult } from '../editor/store';
import { EditorStore } from '../editor/store';
import { ptBR } from '../i18n/pt-BR';
import { CheckIcon, WarningIcon } from './icons';

type Tab = 'results' | 'problems' | 'notes';

/** Resultados, Problemas and Notas. Every number on it is a display string from the core (BRG-2). */
export function ResultsPanel() {
  const { store } = useEditorContext();
  const solve = useEditor((current) => current.solve);
  const solveStatus = useEditor((current) => current.solveStatus);
  const revision = useEditor((current) => current.revision);
  const problems = useEditor((current) => current.problems);
  const selection = useEditor((current) => current.selection);
  const componentTypes = useEditor((current) => current.componentTypes);
  const [tab, setTab] = useState<Tab>('results');
  const onSelect = useCallback((id: string) => store.select({ kind: 'component', id }), [store]);
  return (
    <ResultsView
      state={{ solve, solveStatus, revision, problems, selection, componentTypes }}
      tab={tab}
      onTab={setTab}
      onSelect={onSelect}
    />
  );
}

/** What the panel reads from the editor state. */
export type ResultsData = Pick<EditorState, 'solve' | 'solveStatus' | 'revision' | 'problems' | 'selection' | 'componentTypes'>;

/** The panel's markup from a state, without hooks, so tests can render it. */
export function ResultsView({ state, tab, onTab, onSelect }: { state: ResultsData; tab: Tab; onTab: (tab: Tab) => void; onSelect: (id: string) => void }) {
  const solve = state.solve;
  const notes = solve?.notes ?? [];
  const lastProblem = state.problems.at(-1)?.number;

  return (
    <section className="results" aria-label={ptBR.results}>
      <div className="results-main">
        <div className="tabs" role="tablist">
          <TabButton id="results" tab={tab} onTab={onTab} label={ptBR.results} />
          <TabButton id="problems" tab={tab} onTab={onTab} label={ptBR.problems} count={lastProblem} danger={state.problems.some((problem) => problem.blocking)} />
          <TabButton id="notes" tab={tab} onTab={onTab} label={ptBR.notes} count={notes.length > 0 ? notes.length : undefined} />
          <SolveIndicator state={state} />
        </div>
        {tab === 'results' && (
          <ResultsTable
            solve={solve}
            stale={!EditorStore.resultsCurrent(state)}
            selectedId={state.selection?.kind === 'component' ? state.selection.id : undefined}
            componentTypes={state.componentTypes}
            onSelect={onSelect}
          />
        )}
        {tab === 'problems' && <ProblemList problems={state.problems} selection={state.selection} onSelect={onSelect} />}
        {tab === 'notes' && <NoteList solve={solve} onSelect={onSelect} />}
      </div>
      {tab === 'results' && <EnergyCards solve={solve} />}
    </section>
  );
}

function TabButton({ id, tab, onTab, label, count, danger }: { id: Tab; tab: Tab; onTab: (tab: Tab) => void; label: string; count?: number | undefined; danger?: boolean }) {
  return (
    <button type="button" role="tab" aria-selected={tab === id} className={tab === id ? 'tab tab-on' : 'tab'} onClick={() => onTab(id)}>
      {label}
      {count !== undefined && <span className={danger ? 'mono tab-count tab-count-danger' : 'mono tab-count'}>{count}</span>}
    </button>
  );
}

function SolveIndicator({ state }: { state: ResultsData }) {
  const status = state.solveStatus;
  let text: string = ptBR.solveDone;
  let kind = 'done';
  if (status?.state === 'blocked') {
    text = ptBR.solveBlocked;
    kind = 'blocked';
  } else if (status?.state === 'failed') {
    text = ptBR.solveFailed;
    kind = 'failed';
  } else if (status?.state === 'cancelled') {
    text = ptBR.solveCancelled;
    kind = 'cancelled';
  } else if (!EditorStore.resultsCurrent(state) || status?.state === 'scheduled' || status?.state === 'running') {
    text = ptBR.solveRunning;
    kind = 'running';
  }

  if (!state.solve && !status) {
    return null;
  }

  return (
    <span className={`solve-status solve-${kind}`} role="status">
      <span className="solve-dot" aria-hidden="true" />
      {text}
    </span>
  );
}

/** Memoized: during a drag the revision moves on every patch, but the rows only change with a new result. */
const ResultsTable = memo(function ResultsTable({
  solve,
  stale,
  selectedId,
  componentTypes,
  onSelect,
}: {
  solve: SolveResult | undefined;
  stale: boolean;
  selectedId: string | undefined;
  componentTypes: ReadonlyMap<string, string>;
  onSelect: (id: string) => void;
}) {
  const rows = solve?.components ?? [];
  if (rows.length === 0) {
    return <p className="empty-text">{solve?.status === 'blocked' ? ptBR.suspended : ptBR.noResults}</p>;
  }

  return (
    <div className={stale ? 'table table-stale' : 'table'} role="table" aria-label={ptBR.results}>
      <div className="row row-head label" role="row">
        <span role="columnheader">{ptBR.columnComponent}</span>
        <span role="columnheader" className="num">
          {ptBR.columnVoltage}
        </span>
        <span role="columnheader" className="num">
          {ptBR.columnCurrent}
        </span>
        <span role="columnheader" className="num">
          {ptBR.columnPower}
        </span>
        <span role="columnheader">{ptBR.columnStatus}</span>
      </div>
      {rows.map((row) => (
        <div
          key={row.componentId}
          role="row"
          tabIndex={0}
          className={row.componentId === selectedId ? 'row row-selected' : 'row'}
          onClick={() => onSelect(row.componentId)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              onSelect(row.componentId);
            }
          }}
        >
          <span role="cell">
            <span className="mono strong">{row.componentId}</span> <span className="muted">{componentTypes.get(row.componentId)}</span>
          </span>
          <span role="cell" className="mono num">
            {row.voltage?.display ?? '—'}
          </span>
          <span role="cell" className="mono num">
            {row.current?.display ?? '—'}
          </span>
          <span role="cell" className="mono num">
            {row.power?.display ?? '—'}
          </span>
          <span role="cell">{row.rating ? <RatingBadge rating={row.rating} /> : <span className="muted">—</span>}</span>
        </div>
      ))}
    </div>
  );
});

export function RatingBadge({ rating }: { rating: RatingView }) {
  return (
    <span className={`rating rating-${rating.status}`}>
      {rating.status === 'ok' ? <CheckIcon /> : <WarningIcon size={10} />}
      {rating.label}
    </span>
  );
}

function EnergyCards({ solve }: { solve: SolveResult | undefined }) {
  if (!solve || (solve.cards.length === 0 && !solve.balance)) {
    return null;
  }

  return (
    <div className="cards" aria-label={ptBR.energy}>
      {solve.cards.map((card) => (
        <div key={card.id} className={card.applies ? 'card' : 'card card-off'}>
          <p className="label">{card.label}</p>
          <p className="mono card-value">{card.value}</p>
          <p className="card-hint">{card.hint}</p>
        </div>
      ))}
      {solve.balance && (
        <p className={solve.balance.closed ? 'balance' : 'balance balance-open'}>
          {solve.balance.closed ? <CheckIcon size={12} /> : <WarningIcon />}
          {solve.balance.label}
          <span className="mono balance-value">{solve.balance.display}</span>
        </p>
      )}
    </div>
  );
}

function ProblemList({ problems, selection, onSelect }: { problems: readonly ProblemView[]; selection: Selection; onSelect: (id: string) => void }) {
  if (problems.length === 0) {
    return <p className="empty-text">{ptBR.noProblems}</p>;
  }

  // A circuit-wide problem has no component and goes first (docs/design/README.md).
  const ordered = [...problems].sort((a, b) => (a.componentIds.length === 0 ? 0 : 1) - (b.componentIds.length === 0 ? 0 : 1));
  const selectedId = selection?.kind === 'component' ? selection.id : undefined;
  return (
    <ol className="problems">
      {ordered.map((problem) => (
        <li key={problem.number}>
          <button
            type="button"
            className={problem.componentIds.includes(selectedId ?? '') ? 'problem problem-current' : 'problem'}
            onClick={() => problem.componentIds[0] && onSelect(problem.componentIds[0])}
          >
            <span className={problem.blocking ? 'mono problem-number' : 'mono problem-number problem-number-soft'}>{problem.number}</span>
            <span className="problem-text">
              {problem.message}
              {problem.blocking && <span className="muted"> · {ptBR.blocksCalculation}</span>}
            </span>
            {problem.componentIds.length > 0 && (
              <span className="chips">
                {problem.componentIds.map((id) => (
                  <span key={id} className="chip mono">
                    {id}
                  </span>
                ))}
              </span>
            )}
          </button>
        </li>
      ))}
    </ol>
  );
}

function NoteList({ solve, onSelect }: { solve: SolveResult | undefined; onSelect: (id: string) => void }) {
  const notes = solve?.notes ?? [];
  if (notes.length === 0) {
    return <p className="empty-text">{ptBR.noNotes}</p>;
  }

  return (
    <ul className="problems">
      {notes.map((note, index) => (
        <li key={`${note.code}-${index}`}>
          <button type="button" className="problem note" onClick={() => note.componentIds[0] && onSelect(note.componentIds[0])}>
            <span className="problem-text">{note.message}</span>
            {note.componentIds.length > 0 && (
              <span className="chips">
                {note.componentIds.map((id) => (
                  <span key={id} className="chip mono">
                    {id}
                  </span>
                ))}
              </span>
            )}
          </button>
        </li>
      ))}
    </ul>
  );
}

