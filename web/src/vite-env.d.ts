/// <reference types="vite/client" />

interface LabzWebViewEvent {
  data: unknown;
}

interface LabzWebView {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', handler: (event: LabzWebViewEvent) => void): void;
}

declare global {
  interface Window {
    chrome?: { webview?: LabzWebView };
    __labzQueue: unknown[];
    __labzOnMessage: ((data: unknown) => void) | null;
  }
}

export {};
