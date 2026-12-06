import { useEffect, useState } from 'react';
import { BridgeError, type BridgeClient } from './bridge/client';
import { ptBR } from './i18n/pt-BR';

type Status =
  | { kind: 'connecting' }
  | { kind: 'connected'; coreVersion: string; contractVersion: string }
  | { kind: 'failed'; message: string };

export function App({ client }: { client: BridgeClient }) {
  const [status, setStatus] = useState<Status>({ kind: 'connecting' });

  useEffect(() => {
    let active = true;
    client.ping().then(
      (pong) => {
        if (active) {
          setStatus({
            kind: 'connected',
            coreVersion: pong.payload.coreVersion,
            contractVersion: String(pong.payload.contractVersion),
          });
        }
      },
      (error: unknown) => {
        if (active) {
          setStatus({ kind: 'failed', message: error instanceof BridgeError ? error.message : ptBR.invalidReply });
        }
      },
    );
    return () => {
      active = false;
    };
  }, [client]);

  return (
    <main className="shell">
      <header>
        <h1>{ptBR.appTitle}</h1>
        <p>{ptBR.appSubtitle}</p>
      </header>
      <section className={`status status-${status.kind}`} aria-live="polite" data-testid="core-status">
        {status.kind === 'connecting' && <p>{ptBR.connecting}</p>}
        {status.kind === 'connected' && (
          <>
            <p className="status-title">{ptBR.connectedLabel}</p>
            <dl>
              <dt>{ptBR.coreVersionLabel}</dt>
              <dd>{status.coreVersion}</dd>
              <dt>{ptBR.contractVersionLabel}</dt>
              <dd>{status.contractVersion}</dd>
            </dl>
          </>
        )}
        {status.kind === 'failed' && (
          <>
            <p className="status-title">{ptBR.failedLabel}</p>
            <p>{status.message}</p>
          </>
        )}
      </section>
    </main>
  );
}
