import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { createBridgeClient } from './bridge/client';
import { hostWebView } from './bridge/webview';
import './style.css';

const client = createBridgeClient(hostWebView());

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App client={client} />
  </StrictMode>,
);
