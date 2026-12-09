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

- `core/` — C# libraries: `Labz.Core` (units, engine, project file), `Labz.Bridge` (message contract, background solve, simulation and assistant requests), `Labz.Modules.Circuits` (component library, validator, DC solver, energy, assistant proposal reading and auto-layout), `Labz.Spice` (ngspice) and `Labz.Assistant` (xAI client, prompts, number check). No WPF, WinForms or WebView2 (CORE-7).
- `host/` — `Labz.Host`, the WPF window that hosts WebView2 and relays messages.
- `web/` — React + TypeScript UI, built with Vite. `src/bridge` (contract client), `src/editor` (state store fed by core events), `src/canvas` (React Flow schematic), `src/ui` (screen, panels, menus), `src/diagnostics` (timing meters), `src/simulation` (Simulação screen), `src/assistant` (Assistente panel), `src/settings` (Configurações), `src/i18n` (pt-BR UI catalog), `src/assets/fonts` (bundled JetBrains Mono and Doto with their `OFL.txt`).
- `schemas/` — message-contract schema, fixtures, and generated TypeScript types.
- `tests/` — .NET tests.
- `tools/` — repository tooling: the CI attribution guard, the log scan (`tools/log-scan`, PKG-2) and the release package script (`tools/package`, PKG-1).
- `samples/` — sample projects, such as REF-1.
- `docs/` — the restart plan, engine notes (`docs/engine.md`), the REF-1 reference values, the design (`docs/design/`, whose `tokens.css` the web app imports), decision notes (`docs/decisions/`) and the progress note.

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

To build the release zip (after `npm run build` in `web/`):

```powershell
node tools/package/package.mjs
```

It runs a framework-dependent `dotnet publish` of `Labz.Host` for `win-x64` (the web build rides along in `wwwroot/`), adds the font licenses, ngspice and its licences, and `licenses/THIRD-PARTY-NOTICES.txt` for the npm and NuGet packages, checks the folder and writes `artifacts/LABZ-<version>-win-x64.zip`. CI does the same on every pull request and uploads the zip as an artifact. There is no installer and no auto-update.

### Source code of the bundled libraries

LABZ ships ngspice 47 (Modified BSD, with LGPL parts) and libsndfile 1.2.2 (LGPL-2.1) as unmodified DLLs that can be replaced. Their source code:

- ngspice 47: https://sourceforge.net/projects/ngspice/files/ng-spice-rework/47/ngspice-47.tar.gz/download
- libsndfile 1.2.2: https://github.com/libsndfile/libsndfile/releases/download/1.2.2/libsndfile-1.2.2.tar.xz

Written offer: for at least three years after each LABZ release, anyone who asks through an issue on the LABZ GitHub repository gets a copy of this source code from the LABZ maintainers, for no more than the cost of sending it. The licence texts ship in `licenses/ngspice/` of the zip; see `native/ngspice/README.md`.

## Using LABZ

### Install and start

1. Install the .NET 10 Desktop Runtime (x64) from Microsoft. The SDK is not needed. Windows 11 already has the WebView2 Runtime; on Windows 10, LABZ shows where to get it if it is missing.
2. Download `LABZ-<version>-win-x64.zip` (from the CI run's artifacts), unzip it anywhere, and run `Labz.Host.exe` in the unzipped folder.

The version is at the bottom of the Diagnóstico menu.

### Draw, edit and read results

- Start from the blank schematic or from **Abrir exemplo REF-1** (also in the Projeto menu).
- Drag a component from the palette to the schematic, or click it to place it in the middle of the view. Connect two pins by dragging from one to the other.
- Click a component to see and edit its values in the properties panel. Type the value with its unit, such as `4,7 kΩ` or `100 nF` (decimal comma); Enter applies it and Esc puts back the current value. A value LABZ cannot accept is refused with a message, and nothing changes.
- Results update by themselves after each change. Resultados has the table per component, the energy cards and the power balance. Problemas lists what blocks the calculation, numbered as on the schematic. Notas explains how the results were computed.
- Hours of use per day, peak sun hours and the autosave interval are in the properties panel when nothing is selected.

### Simulação (ngspice)

The **Simulação** button in the top bar replaces the results panel with the simulation screen; the schematic stays visible above it.

- Choose the analysis: **Ponto de operação** (`.op`), **Varredura CC** (`.dc`, sweeps a voltage source), **Resposta em frequência** (`.ac`, Bode plot of one node) or **Transitório** (`.tran`, starting from rest).
- Type the settings with units (`10 mV`, `1 ms`, `100 kHz`) and click **Simular**. A setting LABZ cannot accept is refused with a message, and nothing runs.
- ngspice runs in the background with a progress bar. **Cancelar** stops it within a second. A simulation never changes the project.
- Each value axis gets its own plot over the same x axis (gain above phase for `.ac`). Click a curve in the legend to hide or show it. `.op` lists each value from ngspice next to the engine's, tagged **ngspice** and **motor**. A result older than the circuit on screen is marked **desatualizado**.
- **Ver log do ngspice** shows ngspice's raw output. A failed run reads "Erro na simulação: …". If `ngspice.dll` is missing, the simulation screen says so and the rest of LABZ keeps working.

See `docs/ngspice.md` for how it works, the licences and the LED model.

### Assistente (Grok)

The **Assistente** button in the top bar replaces the properties panel with the assistant. It needs an xAI key (see Configurações) and the internet; without them it says so in Portuguese, and drawing, results and simulation keep working.

- **Ideia → circuito**: describe the circuit you want. Grok proposes the parts and values, LABZ checks the proposal in full (refusing it with the reasons if anything is wrong, after one automatic retry) and lays it out. **Aceitar** opens it as a new project; values are checked once the engine calculates them.
- **Pergunta sobre o projeto**: ask about the open project. LABZ sends Grok the engine's results, and Grok explains them without computing anything. Every number in the answer is checked against the engine: a match shows the result it came from, and a number that matches nothing is marked **não verificado**.
- A proposed change shows each value as before → after. **Aceitar** applies it as one step (Ctrl+Z undoes it) and the engine recalculates; **Recusar** leaves the project as it was. The project history marks what came from the assistant as **Grok**.
- **Cancelar** stops a request in progress. If the assistant is unavailable while you describe an idea, start from **Começar pelo exemplo REF-1** or **Projeto em branco**.

See `docs/assistant.md` for the prompts, the model, prices and how the key is kept.

### Configurações

The **Configurações** button in the top bar holds:

- **Chave da xAI**: paste the key and click **Gravar chave**. It is protected for your Windows account (DPAPI) in `%LOCALAPPDATA%\LABZ\assistant.credential`, never shown again, and never written to logs or project files. Without a stored key, LABZ uses the `XAI_API_KEY` environment variable. **Apagar chave gravada** removes the stored key.
- **Modelo**: `grok-4.3` (default) or `grok-4.7` for complex cases.
- **Cópia automática**: the autosave interval, also in the properties panel.

### Keys

| Key | What it does |
| --- | --- |
| Ctrl+S | Save (the first time, it asks where) |
| Ctrl+Z | Undo |
| Ctrl+Y or Ctrl+Shift+Z | Redo |
| Delete or Backspace | Delete the selected component or wire |
| R | Rotate the selected component |
| Esc | Clear the selection |

In a text field, Ctrl+Z, Ctrl+Y, Delete and Backspace work on the text instead.

### Files, autosave and logs

- Projects are `.labz.json` files. Use Projeto → Salvar, Salvar como… and Abrir projeto….
- Autosave keeps copies every few minutes (2 by default, from 1 to 60). A saved project keeps them in a `history` folder next to it; a project that was never saved keeps them in `%LOCALAPPDATA%\LABZ\unsaved\<project id>\history`. The newest 20 copies of each project are kept. A copy is a normal project file: open it with Abrir projeto… and save it under a new name.
- After an unexpected error, LABZ shows a message in Portuguese and writes one more copy at once. If the interface itself fails, **Recarregar a interface** brings back the project as it was.
- LABZ keeps a log in `%LOCALAPPDATA%\LABZ\logs` (one file a day, the last 7 days). It holds only event codes and error stack traces: no project content, values, file names or secrets.

## Editor

The window has a top bar (project name and save state, undo and redo, the REF-1 scenario switch, the Simulação, Assistente and Configurações buttons, and the Projeto and Diagnóstico menus), the component palette, the schematic, the results panel (Resultados, Problemas, Notas) or the Simulação screen, and the properties panel or the Assistente panel.

- Drag a palette tile to the schematic, or click it to place the component in the middle of the view. Connect pins by dragging from one pin to another.
- Select a component to edit its values. Type a value with its unit (`4,7 kΩ`, `100 nF`); Enter applies it and Esc puts back the current value. The core parses, checks and formats every value; the web shows only the core's display strings.
- Delete removes the selection, R rotates it and Esc clears it. Moving, editing and deleting can be undone (Ctrl+Z, Ctrl+Y); Ctrl+S saves.
- Results update in the background after each edit. Blocking problems suspend the calculation and are listed, numbered, in Problemas and on the schematic.
- Drag the border of any panel to resize it; the size is remembered (in the WebView2 profile's local storage, never in the project). Double-click a border to reset it; with a border focused, the arrow keys move it (Shift for bigger steps) and Home resets it. The schematic always keeps at least 320 × 200 px.

### Diagnóstico menu

Used for the R3 performance checks (PRF-1, PRF-2; see `docs/decisions/r3-performance.md`):

- **Gerar esquema de teste (500 componentes)** replaces the project with a generated 500-component schematic.
- **Medir latência** sends 100 moves of one component and shows the core's summary of the round trips (average, p50, p95, maximum, share under 50 ms).
- **Mostrar quadros por segundo** records frame times while you drag, pan or zoom and shows the core's summary (average, p5, share of frames at 30 fps or more, worst frame).
- **Simular erro na interface** makes the interface fail on purpose, to check the error screen and the emergency autosave copy (PKG-3).

## Previous work

The previous codebase is preserved on the `archive/v0-main` branch. The WebView2 editor spike lives on `spike/webview-editor`.
