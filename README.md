# LABZ

LABZ is being restarted from scratch.

LABZ is a desktop circuit lab and simulator for Windows 10/11. The host requires the .NET 10 runtime and the WebView2 Runtime.

## Architecture

- A C# core on the PC (units, circuit engine, ngspice) is the single source of truth.
- A web UI (React + TypeScript, HTML/CSS) is hosted in WebView2.
- The UI talks to the core through a versioned message contract.

This restart adopts the web UI as the product UI. The v0 XAML editor does not return unless a future pull request decides otherwise. The M1.5 decision note on `spike/webview-editor` stays as reference, including the fps gate and the message contract, but its provisional recommendation to keep the XAML editor is superseded.

## Toolchain

- .NET 10 SDK, pinned to `10.0.100` in `global.json` (roll forward within the same feature band).
- When CI is restored, it should run on `windows-2025`.
- Plan a `schemas/` folder for the versioned message contract, fixtures, and committed generated TypeScript types, which CI will check.

## Previous work

The previous codebase is preserved on the `archive/v0-main` branch. The WebView2 editor spike lives on `spike/webview-editor`.
