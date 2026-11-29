import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { installHostListener } from './bridge/client';
import strings from './i18n/strings.pt-BR.json';
import '@xyflow/react/dist/style.css';
import './style.css';

installHostListener();

document.title = strings.AppTitle;

const root = document.getElementById('root');
if (!root) {
  throw new Error('Missing root element.');
}

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
