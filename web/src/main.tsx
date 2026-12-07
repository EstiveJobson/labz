import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '../../docs/design/tokens.css';
import './assets/fonts/fonts.css';
import '@xyflow/react/dist/base.css';
import './app.css';
import { App } from './App';
import { createBridgeClient } from './bridge/client';
import { hostWebView } from './bridge/webview';
import { EditorActions } from './editor/actions';
import { EditorStore } from './editor/store';
import { ErrorBoundary } from './ui/ErrorBoundary';

const store = new EditorStore();
const client = createBridgeClient(hostWebView(), { onRefused: store.showToast });
client.subscribe(store.apply);
const actions = new EditorActions(client, store);

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary onError={() => void client.request('reportUiError', {}).catch(() => undefined)}>
      <App client={client} editor={{ store, actions }} />
    </ErrorBoundary>
  </StrictMode>,
);
