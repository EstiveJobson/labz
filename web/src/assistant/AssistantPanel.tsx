import { useState } from 'react';
import type { AssistantMode, AssistantSegment, DocumentView, ProposalView } from '../../../schemas/generated/bridge.v1';
import { useEditor, useEditorContext } from '../editor/context';
import type { AssistantProgress, AssistantReply, AssistantStatus, ProposalUpdate } from '../editor/store';
import { fill, ptBR } from '../i18n/pt-BR';
import { CheckIcon, WarningIcon } from '../ui/icons';

/**
 * The Assistente side panel (R6). The web only sends what was typed and renders what the core sends:
 * the reply segments are already checked against the engine, and proposals are applied by the core.
 * The web never talks to xAI and never sees the key.
 */
export function AssistantPanel({ onOpenSettings, onOpened }: { onOpenSettings: () => void; onOpened: () => void }) {
  const { actions } = useEditorContext();
  const status = useEditor((state) => state.assistantStatus);
  const progress = useEditor((state) => state.assistantProgress);
  const reply = useEditor((state) => state.assistantReply);
  const proposalUpdate = useEditor((state) => state.proposalUpdate);
  const document = useEditor((state) => state.document);
  const [mode, setMode] = useState<AssistantMode>('question');
  const [text, setText] = useState('');

  return (
    <AssistantView
      state={{ status, progress, reply, proposalUpdate, document }}
      mode={mode}
      text={text}
      onMode={setMode}
      onText={setText}
      onSend={() => {
        if (text.trim() !== '') {
          void actions.askAssistant(mode, text.trim());
        }
      }}
      onCancel={() => void actions.cancelAssistant()}
      onDecide={(proposalId, decision) => void actions.decideProposal(proposalId, decision).then(decision === 'accept' ? onOpened : undefined)}
      onExample={() => void actions.send('openProject', { example: 'REF-1' }).then(onOpened)}
      onBlank={() => void actions.send('newProject', {}).then(onOpened)}
      onOpenSettings={onOpenSettings}
    />
  );
}

export interface AssistantData {
  status: AssistantStatus | undefined;
  progress: AssistantProgress | undefined;
  reply: AssistantReply | undefined;
  proposalUpdate: ProposalUpdate | undefined;
  document: DocumentView | undefined;
}

const modes: readonly { id: AssistantMode; label: string }[] = [
  { id: 'idea', label: ptBR.modeIdea },
  { id: 'question', label: ptBR.modeQuestion },
];

/** The panel's markup from a state, without hooks of the store, so tests can render it. */
export function AssistantView({
  state,
  mode,
  text,
  onMode,
  onText,
  onSend,
  onCancel,
  onDecide,
  onExample,
  onBlank,
  onOpenSettings,
}: {
  state: AssistantData;
  mode: AssistantMode;
  text: string;
  onMode: (mode: AssistantMode) => void;
  onText: (text: string) => void;
  onSend: () => void;
  onCancel: () => void;
  onDecide: (proposalId: number, decision: 'accept' | 'reject') => void;
  onExample: () => void;
  onBlank: () => void;
  onOpenSettings: () => void;
}) {
  const { status, progress, reply } = state;
  const busy = progress?.state === 'scheduled' || progress?.state === 'running';
  const stopped = progress?.state === 'failed' || progress?.state === 'unavailable';
  const noKey = status !== undefined && !status.available;

  return (
    <aside className="properties assistant" aria-label={ptBR.assistantTitle}>
      <div className="assistant-head">
        <p className="label">{ptBR.assistantTitle}</p>
        <button type="button" className="text-button" onClick={onOpenSettings}>
          {ptBR.openSettings}
        </button>
      </div>
      {status && (
        <p className={status.available ? 'hint' : 'assistant-status assistant-off'} role="status">
          {status.message}
        </p>
      )}
      <div className="segmented" role="radiogroup" aria-label={ptBR.assistantMode}>
        {modes.map((item) => (
          <button
            key={item.id}
            type="button"
            role="radio"
            aria-checked={mode === item.id}
            className={mode === item.id ? 'segment segment-on' : 'segment'}
            onClick={() => onMode(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>
      <label className="field">
        {ptBR.assistantText}
        <textarea
          className="assistant-text"
          rows={4}
          maxLength={2000}
          value={text}
          placeholder={mode === 'idea' ? ptBR.ideaPlaceholder : ptBR.questionPlaceholder}
          onChange={(event) => onText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
              event.preventDefault();
              onSend();
            }
          }}
        />
      </label>
      <div className="actions-row">
        <button type="button" className="button button-primary" disabled={busy || text.trim() === ''} onClick={onSend}>
          {ptBR.send}
        </button>
        {busy && (
          <button type="button" className="button" onClick={onCancel}>
            {ptBR.cancelAssistant}
          </button>
        )}
      </div>
      <p className="hint">{ptBR.assistantHint}</p>

      {busy && (
        <p className="hint" role="status">
          {progress.state === 'scheduled' ? ptBR.assistantScheduled : ptBR.assistantRunning}
        </p>
      )}
      {progress?.message && !busy && (
        <div className={stopped ? 'assistant-status assistant-off' : 'hint'} role={stopped ? 'alert' : 'status'}>
          {stopped && <WarningIcon />}
          <span>{progress.message}</span>
        </div>
      )}
      {stopped && progress.mode === 'idea' && (
        <div className="actions-row">
          <button type="button" className="button" onClick={onExample}>
            {ptBR.fallbackExample}
          </button>
          <button type="button" className="button" onClick={onBlank}>
            {ptBR.fallbackBlank}
          </button>
        </div>
      )}
      {stopped && noKey && (
        <button type="button" className="button" onClick={onOpenSettings}>
          {ptBR.openSettings}
        </button>
      )}

      {reply && <Reply reply={reply} update={state.proposalUpdate} onDecide={onDecide} />}
      <History document={state.document} />
    </aside>
  );
}

function Reply({
  reply,
  update,
  onDecide,
}: {
  reply: AssistantReply;
  update: ProposalUpdate | undefined;
  onDecide: (proposalId: number, decision: 'accept' | 'reject') => void;
}) {
  return (
    <section className="stack assistant-reply" aria-live="polite">
      {reply.segments.length > 0 && (
        <p className="assistant-answer">
          {reply.segments.map((segment, index) => (
            <Segment key={index} segment={segment} />
          ))}
        </p>
      )}
      {reply.rejection && (
        <div className="stack">
          <p className="label">{ptBR.refusedReasons}</p>
          <ul className="assistant-list">
            {reply.rejection.reasons.map((reason, index) => (
              <li key={index}>{reason}</li>
            ))}
          </ul>
        </div>
      )}
      {reply.proposal && <Proposal proposal={reply.proposal} update={update} onDecide={onDecide} />}
    </section>
  );
}

/** A number that matches no engine result is flagged with an icon and the words, never with colour alone (AI-6). */
function Segment({ segment }: { segment: AssistantSegment }) {
  if (segment.verified === false) {
    return (
      <mark className="unverified" title={ptBR.unverifiedHint}>
        {segment.text}
        <span className="unverified-badge">
          <WarningIcon size={10} />
          {ptBR.unverified}
        </span>
      </mark>
    );
  }

  if (segment.verified === true) {
    return (
      <span className="verified mono" title={fill(ptBR.verifiedHint, { resultId: segment.resultId ?? '' })}>
        {segment.text}
      </span>
    );
  }

  return <>{segment.text}</>;
}

function Proposal({
  proposal,
  update,
  onDecide,
}: {
  proposal: ProposalView;
  update: ProposalUpdate | undefined;
  onDecide: (proposalId: number, decision: 'accept' | 'reject') => void;
}) {
  const decided = update?.proposalId === proposal.proposalId ? update : undefined;

  return (
    <article className="proposal" aria-label={proposal.kind === 'circuit' ? ptBR.proposalCircuit : ptBR.proposalChange}>
      <p className="label">{proposal.kind === 'circuit' ? ptBR.proposalCircuit : ptBR.proposalChange}</p>
      <p className="proposal-note">
        <WarningIcon size={10} />
        {ptBR.proposalNotVerified}
      </p>
      {proposal.summary !== '' && <p className="proposal-summary">{proposal.summary}</p>}
      {proposal.assumptions.length > 0 && (
        <div className="stack">
          <p className="label">{ptBR.assumptions}</p>
          <ul className="assistant-list">
            {proposal.assumptions.map((assumption, index) => (
              <li key={index}>{assumption}</li>
            ))}
          </ul>
        </div>
      )}
      <ul className="proposal-items">
        {proposal.items.map((item, index) => (
          <li key={index} className="proposal-item">
            <span className="mono proposal-label">{item.label}</span>
            {item.to !== undefined && (
              <span className="mono proposal-diff">
                <span className="proposal-from">{item.from}</span>
                <span aria-hidden="true"> → </span>
                <span className="proposal-to">{item.to}</span>
              </span>
            )}
            {item.detail && <span className="proposal-detail">{item.detail}</span>}
          </li>
        ))}
      </ul>
      {decided ? (
        <p className={decided.status === 'stale' ? 'assistant-status assistant-off' : 'hint'} role="status">
          {decided.status === 'accepted' && <CheckIcon />}
          {decided.status === 'stale' && <WarningIcon />}
          {decided.message ?? (decided.status === 'accepted' ? ptBR.proposalAccepted : ptBR.proposalRejected)}
        </p>
      ) : (
        <div className="actions-row">
          <button type="button" className="button button-primary" onClick={() => onDecide(proposal.proposalId, 'accept')}>
            {ptBR.accept}
          </button>
          <button type="button" className="button" onClick={() => onDecide(proposal.proposalId, 'reject')}>
            {ptBR.reject}
          </button>
        </div>
      )}
    </article>
  );
}

/** The project history from the core, newest first; entries the assistant made are marked Grok (AI-7). */
function History({ document }: { document: DocumentView | undefined }) {
  const entries = document?.history ?? [];
  return (
    <section className="stack">
      <p className="label">{ptBR.historyTitle}</p>
      {entries.length === 0 ? (
        <p className="hint">{ptBR.noHistory}</p>
      ) : (
        <ol className="assistant-history">
          {entries.map((entry, index) => (
            <li key={index}>
              <span className={entry.source === 'grok' ? 'history-source history-grok' : 'history-source'}>
                {entry.source === 'grok' ? ptBR.sourceGrok : ptBR.sourceUser}
              </span>
              <span className="mono history-at">{entry.at}</span>
              <span className="history-change">{entry.change}</span>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
