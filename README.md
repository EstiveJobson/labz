# LABZ

LABZ is being restarted from scratch.

LABZ is a desktop circuit lab and simulator for Windows 10/11. The host requires the .NET 10 runtime and the WebView2 Runtime.

## Architecture

- A C# core on the PC (units, circuit engine, ngspice) is the single source of truth.
- A web UI (React + TypeScript, HTML/CSS) is hosted in WebView2 inside a thin WPF window.
- The UI talks to the core through a versioned message contract.

This restart adopts the web UI as the product UI. The v0 XAML editor does not return unless a future pull request decides otherwise. The M1.5 decision note on `spike/webview-editor` stays as reference, including the fps gate and the message contract, but its provisional recommendation to keep the XAML editor is superseded.

## Toolchain

- .NET 10 SDK, pinned to `10.0.100` in `global.json`, with `rollForward` set to `latestFeature` (any newer installed 10.0 feature band or patch is accepted; a newer minor or major version is not).
- Node.js, at the version in `web/.nvmrc`.
- The WebView2 Runtime, to run the app (Windows 11 includes it).
- CI runs on `windows-2025`.
- The `schemas/` folder holds the versioned message contract, fixtures, and committed generated TypeScript types, which CI checks.

## Layout

- `core/` — C# libraries: `Labz.Core` (units, engine, project file), `Labz.Bridge` (message contract) and `Labz.Modules.Circuits` (component library, validator, DC solver, energy). No WPF, WinForms or WebView2 (CORE-7).
- `host/` — `Labz.Host`, the WPF window that hosts WebView2 and relays messages.
- `web/` — React + TypeScript UI, built with Vite.
- `schemas/` — message-contract schema, fixtures, and generated TypeScript types.
- `tests/` — .NET tests.
- `tools/` — repository tooling (the CI attribution guard).
- `samples/` — sample projects, such as REF-1.
- `docs/` — the restart plan, engine notes (`docs/engine.md`), the REF-1 reference values and the progress note.

## Build and test

From a clean clone, in PowerShell at the repository root:

```powershell
cd web
npm ci
npm run check:generated
npm run lint
npm run typecheck
npm test
npm run build
cd ..
node --test "tools/**/*.test.mjs"
dotnet build -c Release
dotnet test -c Release
```

Build the web app first: the host copies `web/dist` into its output, and a Release build of the host fails without it.

To run the app:

```powershell
dotnet run --project host/Labz.Host -c Release
```

## Previous work

The previous codebase is preserved on the `archive/v0-main` branch. The WebView2 editor spike lives on `spike/webview-editor`.
