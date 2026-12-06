# LABZ

LABZ is being restarted from scratch.

## Architecture

- A C# core on the PC (units, circuit engine, ngspice) is the single source of truth.
- A web UI (React + TypeScript, HTML/CSS) is hosted in WebView2.
- The UI talks to the core through a versioned message contract.

## Previous work

The previous codebase is preserved on the `archive/v0-main` branch. The WebView2 editor spike lives on `spike/webview-editor`.
