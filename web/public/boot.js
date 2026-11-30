window.__labzQueue = [];
window.__labzOnMessage = null;
if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener('message', function (event) {
    if (window.__labzOnMessage) {
      window.__labzOnMessage(event.data);
    } else {
      window.__labzQueue.push(event.data);
    }
  });
}
