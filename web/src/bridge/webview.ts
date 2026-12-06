// The part of window.chrome.webview that the bridge uses. WebView2 injects it into the page.
export interface WebViewLike {
  postMessage(message: string): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
  removeEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
}

declare global {
  interface Window {
    chrome?: { webview?: WebViewLike };
  }
}

export function hostWebView(): WebViewLike | undefined {
  return typeof window === 'undefined' ? undefined : window.chrome?.webview;
}
