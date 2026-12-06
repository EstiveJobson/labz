import { ReactFlowProvider } from '@xyflow/react';
import { useEffect, useState } from 'react';
import { BridgeError, type BridgeClient } from './bridge/client';
import { EditorContext, type Editor as EditorHandle } from './editor/context';
import { ptBR } from './i18n/pt-BR';
import { Editor } from './ui/Editor';

type Status = { kind: 'connecting' } | { kind: 'ready'; coreVersion: string } | { kind: 'unavailable'; message: string };

/**
 * Connects to the core (ping, then the whole state, which also restores the picture after a page
 * reload) and shows the editor, or the connecting and unavailable screens from States.dc.html.
 */
export function App({ client, editor }: { client: BridgeClient; editor: EditorHandle }) {
  const [status, setStatus] = useState<Status>({ kind: 'connecting' });

  useEffect(() => {
    let active = true;
    void connectToCore(client).then((next) => active && setStatus(next));
    return () => {
      active = false;
    };
  }, [client]);

  if (status.kind === 'ready') {
    return (
      <EditorContext.Provider value={editor}>
        <ReactFlowProvider>
          <Editor coreVersion={status.coreVersion} />
        </ReactFlowProvider>
      </EditorContext.Provider>
    );
  }

  return (
    <div className="state-screen">
      <div className="state-bar">
        <span className="dot-wordmark">{ptBR.appTitle}</span>
      </div>
      {status.kind === 'connecting' ? (
        <div className="state-body" role="status">
          <span className="dots" aria-hidden="true">
            <span />
            <span />
            <span />
          </span>
          <p className="state-title">{ptBR.connecting}</p>
        </div>
      ) : (
        <div className="state-body" role="alert">
          <p className="state-title">{ptBR.bridgeUnavailableTitle}</p>
          <p className="state-text">{status.message}</p>
          <button
            type="button"
            className="button"
            onClick={() => {
              setStatus({ kind: 'connecting' });
              void connectToCore(client).then(setStatus);
            }}
          >
            {ptBR.retry}
          </button>
        </div>
      )}
    </div>
  );
}

async function connectToCore(client: BridgeClient): Promise<Status> {
  try {
    const pong = await client.ping();
    await client.request('requestState', {});
    return { kind: 'ready', coreVersion: pong.payload.coreVersion };
  } catch (error) {
    return { kind: 'unavailable', message: error instanceof BridgeError ? error.message : ptBR.invalidReply };
  }
}
