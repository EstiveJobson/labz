// Offline viewer for the static mockups in this folder.
// The .dc.html files are written for a design canvas whose runtime is also named support.js.
// This stand-in lets the same files open directly in a browser, with no network access:
// the wrapper elements stop affecting layout and the canvas script block stays inert.
(() => {
  const style = document.createElement('style');
  style.textContent = 'x-dc, helmet { display: contents; }';
  document.head.appendChild(style);
})();
