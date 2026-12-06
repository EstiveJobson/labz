# LABZ restart plan: milestones R1–R6

> **Status:** Draft, 2026-12-06. Language: English (repo docs).
> **Repo:** `EstiveJobson/labz`, `main` at `0252755` (only `.gitignore`, `README.md`, `CLAUDE.md`, `global.json`).
> **Builder:** Sérgio. **Process:** one branch and one reviewed PR per milestone.
> **Sources read:** `README.md`, `CLAUDE.md`, `global.json` on `main`; `archive/v0-main` (old `SPEC.md` M0–M6, REF-1, CORE/CIR/SIM/AI IDs); `spike/webview-editor` (`schemas/bridge.v1.json`, `docs/decisions/m1.5-webview-spike.md`, `ci.yml`); local `SPEC.md`, `AGENTS.md`, `prompts/`, `M1.5-spike-webview.md`.
> **Not read in full:** the spike's `SPEC.md` §13 (bridge section) was cut off by the GitHub connector. The contract below is taken from `bridge.v1.json` and the decision note instead.
> **Naming:** milestones are called **R1–R6** ("restart") so they do not collide with the archive's M0–M6 and M1.5 branches.

## 1. MVP definition

**The MVP is the smallest version Sérgio can use for a real design, with no AI and no ngspice.** It is done when he can, on his notebook:

1. Open LABZ (Windows 10/11, offline) and build a circuit by hand in the web editor from the 10 v0 component types (resistor, capacitor, inductor, diode, LED, DC source, solar panel, battery, switch, ground).
2. Edit values with units in pt-BR (`4,7 kΩ`, `100 nF`) and get pt-BR validation messages that point at the broken component.
3. See live DC results computed by the C# engine: voltage, current and power per component, power-rating warnings, power balance, and the energy cards (Wh/day, runtime and autonomy, charge current and recharge time).
4. Undo/redo, save and reopen a project (`project.labz.json`), with autosave history.
5. Reproduce REF-1 scenarios A, B and C within 1e-6 (old SPEC §9, tolerances §9.6), built by hand from a blank canvas.
6. Keep a 500-component schematic usable: **95% of drag frames ≥ 30 fps** and 95% of commands under 50 ms, measured on his notebook (Ryzen 5 5625U, Vega 7, plugged in, "Melhor desempenho").

**Where ngspice and Grok land: after the MVP (R5 and R6).**
- *Why ngspice is not in the MVP:* the engine's MNA solver already gives trustworthy DC and energy numbers, checked against hand calculations. ngspice adds a native DLL, P/Invoke, AC/transient plotting and a second set of tolerances. It is the biggest unknown that does not block daily use. It also needs the R1 contract and R3 UI to exist so its results have somewhere to go.
- *Why Grok is not in the MVP:* by rule R1 Grok only explains numbers the engine produced, so it is worth building only after the engine and UI are stable. It also needs an API key, a prompt contract, a validator and auto-layout (rule R2 of the old spec).
- *Order:* R5 and R6 are independent of each other (both need only R4). ngspice first follows the old plan and de-risks the native dependency early. Sérgio can swap them.

## 2. Milestone table

| # | Name | Branch | Size (estimate) | Ends with |
|---|---|---|---|---|
| R1 | Foundation: CI, skeleton, contract, WebView2 shell | `chore/r1-foundation` | 2–3 sessions | green CI on `windows-2025`; empty web app talks to the core |
| R2 | Core engine: units, model, validator, DC solver, energy, project file | `feat/r2-core-engine` | 4–5 sessions | REF-1 A/B/C pass at 1e-6, all in CI, no UI |
| R3 | Web editor and live results | `feat/r3-web-editor` | 5–7 sessions | **MVP functionally complete**, perf gates measured on the notebook |
| R4 | MVP release: hardening and packaging | `chore/r4-mvp-release` | 1–2 sessions | **MVP shipped**; can merge into R3 if R3 lands clean |
| R5 | ngspice (OP, DC sweep, AC, transient) | `feat/r5-ngspice` | 4–5 sessions | Spice tests green, plots in the UI |
| R6 | Grok assistant (explain, proposals, idea → schematic) | `feat/r6-grok-assistant` | 5–7 sessions | AI-1..9; old v0 scope complete |

- **MVP = R1–R4 (4 milestones, about 12–17 sessions).** Full old-v0 scope = R1–R6.
- *"Session" is an assumption:* one supervised work block of a few hours. All sizes are estimates, not measurements. The old plan put M0–M2, its smallest usable version, at about 6 weeks at 10–15 h/week. Sérgio's real constraint is college plus teaching time, not coding speed.
- R6 is the largest. If it passes about 7 sessions, split it at the natural seam: explain and proposals first, idea → schematic second. That is a decision for Sérgio.

## 3. Global rules (every milestone)

**Architecture (README, `CLAUDE.md`)**
- G1. The C# core is the single source of truth: units, circuit model, engine, undo history, project files, ngspice. The web UI sends intents and renders what the core returns. **The web never computes, formats or validates numbers.** It shows the `display` strings the core sends.
- G2. **CORE-7:** nothing under `core/`, and no bridge or contract assembly, references WPF, WinForms, `System.Windows` or WebView2. Only `host/` may. An architecture test enforces it from R1.
- G3. The host stays thin: it creates the window, hosts WebView2, shows file dialogs and relays messages.
- G4. **Grok-only-explains (old R1, AI-5/AI-6):** LABZ's engine does all math with formulas and solvers tested against known values. Grok (default `grok-4.3`, configurable) only reads results, explains, flags oddities and proposes changes. Numbers in Grok's replies that do not match an engine result within 0.5% are marked "não verificado". It is enforced in R6 and is never to be undone elsewhere.
- G5. Every module draws and simulates. v0 has one module (Circuits). Later modules are out of scope here.

**Contract (`schemas/`)**
- G6. Messages are `{ "v": 1, "type", "id", "replyTo?", "payload" }`. The JSON Schema in `schemas/` is the source. TypeScript types are generated from it and committed, and CI fails if they are stale. They are never hand-written.
- G7. **Additive changes** (a new message type, a new optional field) keep `v: 1` and may ride in a milestone PR. **Breaking changes** bump `v` and go in their own PR with tests (`CLAUDE.md`).
- G8. Every message type has valid and invalid fixtures. C# rejects bad input with a typed `error` event and a pt-BR message, state unchanged, no crash.

**Process (`CLAUDE.md`)**
- G9. One branch and one PR per milestone. Never commit to `main`, never force-push `main`, and do not merge your own work until the review approves it.
- G10. Commits, PR text, README and comments are in English. **No `Co-authored-by` trailer and no AI, Cursor or Claude attribution anywhere** (commits, PR body, files). R1 adds a CI guard.
- G11. Every behavior change ships with tests in the same PR. Prefer core and contract tests. UI tests protect user-visible paths but do not replace core tests.
- G12. Do not add a dependency without stating the reason in the PR ("Dependencies added" section in the PR template).
- G13. No secrets in the repo, logs or project files.
- G14. CI runs on `windows-2025`, with `global-json-file` for the SDK, from the first code PR (R1), and must be green before merge.
- G15. **UI text is pt-BR; code, docs and commits are English.** Units display with pt-BR decimals (`0.0198675 A` → `19,87 mA`).
- G16. **Performance gate:** 95% of drag frames ≥ 30 fps with a 500-component schematic, on Sérgio's notebook, plugged in, "Melhor desempenho". 60 fps is a goal, not the gate, and the spike did not pass at 60 fps (`CLAUDE.md`).
- G17. **Do not copy from `archive/v0-main` or `spike/webview-editor` without understanding why it still fits this architecture** (`CLAUDE.md`). Both are reference only. Acceptance numbers and tolerances carried from the old spec are not changed.
- G18. **Large PRs stay reviewable:** the PR description lists each acceptance ID with its evidence (test name, CI run, or "notebook: pending"). Commits are ordered logically so the reviewer can review them one by one.

**Decisions carried over from the old spec (resolved D1–D11, still valid)**
- D1: unit prefixes up to T.
- D3: the CIR-7 15 Ω case asserts only the status "excede a potência".
- D7: autosave interval 1–60 min, default 2.
- D8: charge efficiency fixed at 1.0, not saved in the project file.
- D9: peak-sun hours are a `usageProfiles` entry whose `target` is the panel id.
- D10: switches are ideal in the engine; Ron/Roff exist only in the SPICE path.
- D11: diode uses Shockley with Newton; LED uses a fixed forward-voltage drop.
- D4 (DC sweep 9–10 V monotonic and continuous), D5 ("não verificado" until recalculated) and D6 (one automatic retry) apply in R5 and R6.

**Spike learnings to reuse (from the decision note and `bridge.v1.json`)**
- Envelope and `error` codes `malformed_json`, `unknown_type`, `wrong_version`, `schema_invalid`, `invalid_action`; coordinates limited to ±100000.
- Commands `addComponent`, `moveComponent`, `deleteComponent`, `connectPins`, `deleteWire`, `requestSolve`. Events `stateChanged` (full), `statePatch` (diff), `solveResult`, `error`.
- **Diffs, not full state:** on 500 components a full `stateChanged` was 247,327 bytes and the notebook's p50 was about 50 ms. A move patch was 686 bytes (cloud VM, in-process). Edits reply with `statePatch`. The full state is only for open, new and undo/redo jumps.
- **React Flow:** `onlyRenderVisibleElements` on. During a drag, keep node object identity and `measured` sizes. The black canvas in the spike came from rebuilding all 500 nodes without `measured`. `forceColorMode="light"` with an opaque pane colour. Drag is optimistic and reverts on `error`.
- Geometry (pin positions, wire polylines) comes from the core, so the web only draws.
- The spike's CI (`ci.yml`) is the template for R1: Node from `web/.nvmrc`, `npm ci`, `check:generated`, lint, typecheck, test, build, then `dotnet restore`, build and test with `--filter "Category!=Spice"`. Re-check that the action versions it pins exist.
- WebView2 hardening from the PR #8 review: validate coordinates, never show English runtime text to the user, an unexpected error never freezes the UI, F12 and the right-click menu are inert in Release.
- The REF-1 sample `samples/REF-1-solar-led/project.labz.json` and the `project.v0.json` schema exist on the spike branch and are the starting point for R2.

## 4. Milestones

### R1: Foundation (`chore/r1-foundation`)

**Goal.** A clean repo that builds, tests and passes CI on `windows-2025`, with a hosted web app that already talks to the core through the versioned contract. No circuit features yet.

**Scope in**
- Fix `README.md` line 17 (see §6) and make the README and `CLAUDE.md` "Planned layout" match what now exists. If Sérgio agrees, reword "Keep pull requests small and focused" to "one milestone per PR, reviewable commit by commit" (see open decisions).
- Layout: `Labz.sln`, `Directory.Build.props`, central package versions, and `core/Labz.Core`, `core/Labz.Bridge`, `host/Labz.Host` (WPF, WebView2), `web/`, `schemas/`, `tests/`. The `Labz.Modules.Circuits` project is created in R2.
- `web/`: Vite + React + TypeScript strict, ESLint, Vitest, `.nvmrc`, lockfile. React Flow arrives in R3, with its reason.
- Contract: the v1 envelope with the five error codes, plus one permanent health pair `ping` → `pong` (core and contract versions). Schema, valid and invalid fixtures, generated TypeScript types, and the C# dispatcher with schema validation.
- Host: a window that loads the bundled web build through `SetVirtualHostNameToFolderMapping` (no dev server, no internet) and relays messages. Hardening: navigation locked to the virtual host, a message size cap, devtools and the context menu off in Release, and an unexpected exception never kills the window. A pt-BR screen if the WebView2 Runtime is missing.
- CI as in G14, plus a guard that fails if a commit or the PR body contains a `Co-authored-by` trailer or an AI, Cursor or Claude attribution.
- Architecture test for CORE-7.

**Scope out.** Units, circuit model, React Flow, file dialogs, any solver.

**Deliverables.** The branch above; `.github/workflows/ci.yml`; `schemas/bridge.v1.json` with fixtures; generated TS types; the architecture test; a PR template with a "Dependencies added" section; the README fix.

**Acceptance criteria**
- **FND-1.** CI runs on `windows-2025` for every pull request and push to `main`: Node setup from `web/.nvmrc`, `npm ci`, generated-files check, lint, typecheck, Vitest, web build, `dotnet restore`, build and test. It is green.
- **FND-2.** From a clean clone, the README steps produce a working build and test run, using the SDK from `global.json`.
- **CORE-7.** An architecture test fails when any project under `core/` or the bridge references WPF, WinForms, `System.Windows` or WebView2. It has a negative test proving it can fail.
- **FND-3.** Each invalid fixture is rejected by C# with the expected error code and a pt-BR message, with no state change and no crash (carries SPK-4).
- **FND-4.** `bridge.v1.json` has valid and invalid fixtures. The committed TS types equal the generated ones, and CI fails on drift (carries SPK-8).
- **FND-5.** The host loads the bundled web build from local files with no network and no dev server (carries SPK-1).
- **FND-6.** `ping` goes web → host → core and `pong` comes back to the page. A malformed message from the page produces an `error` event, and the app stays up.
- **FND-7.** Hardening: a message over the size cap is rejected (CI test). F12 and right-click do nothing in a Release build, and navigating away from the virtual host is blocked (notebook).
- **FND-8.** `README.md` line 17 is fixed. The CI guard passes, and no commit or PR text carries AI attribution.

**What the reviewer checks**
- *CI (automatic):* FND-1, FND-3, FND-4, CORE-7 (including the negative test), the size-cap test in FND-7, and the attribution guard in FND-8.
- *Code review:* G1–G3 (the host has no logic), the dependency list in the PR, the README diff (only line 17 plus the layout updates), the CI file against the spike template, and the contract rules G6–G8.
- *Sérgio's notebook:* FND-5, FND-6 and the Release-only part of FND-7. Steps: pull the branch, `cd web`, `npm ci`, `npm run build`, `cd ..`, `dotnet run --project host/Labz.Host -c Release`. Turn Wi-Fi off, confirm the window loads and shows the ping result, press F12, right-click, and try to navigate away.

---

### R2: Core engine (`feat/r2-core-engine`)

**Goal.** Every number the app will ever show comes from a tested core. REF-1 A, B and C reproduce within 1e-6, and projects round-trip through JSON. No UI.

**Scope in**
- **Units:** SI quantities and prefixes up to T (D1). Parsing of `"4,7 kΩ"`, `"4.7k"`, `"100 nF"`, `"20 mA"`, `"1 MΩ"`. Dimension-safe arithmetic. pt-BR formatting.
- **Circuits module** (`core/Labz.Modules.Circuits`) with the 10 component types and params from old SPEC §6.2, plus a small `IModule` contract (components, validators, calculators). The simulator slot is declared and empty until R5.
- **Validator (CIR-4):** missing ground, floating nodes, a short or loop across voltage sources, and unconnected pins. Each problem has a pt-BR message and the component ids to highlight. Ranges as in old SPEC §7.4 item 9 (1 mΩ ≤ R ≤ 1 TΩ).
- **Engine:** formula registry and a result store. Every result has `resultId`, value, unit, formula ID and input IDs (CORE-6). MNA DC solver, ideal switches (D10), Shockley diode with Newton (D11), LED fixed drop, Thevenin panel and battery.
- **Energy:** power-rating check with 50% and 100% thresholds (CIR-7), Wh/day (CIR-8), runtime and autonomy (CIR-9), charge current and recharge time (CIR-10), power balance (CIR-11), per-component V, I and P with + = absorbing (CIR-6, data only).
- **Project:** the model and its JSON, `schemas/project.v0.json`, schema versioning with migration (`schemaVersion` 0.1 as in the old spec), results not stored in the project, and the REF-1 sample in `samples/`.
- Engine calls accept a `CancellationToken` (groundwork for CORE-8).

**Scope out.** UI, bridge messages for circuits, undo/redo and autosave (R3), ngspice, Grok, E-series snapping, a single-diode PV model.

**Deliverables.** The branch above; REF-1 hand-calculation fixtures and tests (old SPEC §9, quoted unchanged); the project schema and sample; a short `docs/` note on the formula registry and the LED behavior decision below.

**Acceptance criteria**
- **CORE-1, CORE-2, CORE-3.** Unit parsing, dimension errors and pt-BR formatting as in old SPEC §11.
- **CORE-4, CORE-5.** Save/open round-trip on REF-1 gives an identical model. An unknown or newer `schemaVersion` gives a pt-BR error and no crash. An older version is migrated.
- **CORE-6.** Every engine result carries `resultId`, value, unit, formula ID and input IDs.
- **CIR-4 (core).** The validator catches all four problems on fixture circuits, with pt-BR messages and component ids.
- **CIR-5.** The MNA solver reproduces REF-1 A, B and C within 1e-6 relative error, for every current, voltage and power listed in old SPEC §9.2–9.4. Headline values: A total current 0.198675 A; B charge current 1.176471 A; C node voltage 12.097403 V.
- **CIR-7 to CIR-10.** Power rating (the 15 Ω case asserts only "excede a potência"), 14.3046 Wh/day, 17.617 h runtime and 2.936 days autonomy, and 1.176471 A with 2.975 h recharge (B) and 0.974026 A (C).
- **CIR-11.** The sum of component powers is 0 within 1e-9 W for every solved fixture.
- **ENG-1 (proposed, not in the old spec).** When a fixed-drop LED is not conducting (reverse or below Vf), the engine treats it as open and reports it, and a test covers it. The old spec says the 15 Ω equivalent is "valid while each LED is conducting" but defines no behavior outside that.
- **ENG-2.** Tolerances and expected values equal old SPEC §9 exactly. No tolerance is loosened in the diff.

**What the reviewer checks**
- *CI (automatic):* all of the above. This milestone needs no notebook.
- *Code review:* compare fixture numbers and tolerances in the diff against old SPEC §9 line by line (G17). Confirm no WPF, WebView2 or web references (CORE-7 stays green), pt-BR messages are not hard-coded in English, and the formula registry has no number without a formula ID.
- *Independent spot check:* recompute one REF-1 value by hand, for example scenario C from `1863 = 154 V`, and compare it with the test's expected value.

---

### R3: Web editor and live results (`feat/r3-web-editor`)

**Goal.** The complete manual loop in the web UI: build, edit, validate, solve, read results, undo, save and reopen. **This is the MVP functionally.** It also proves the web UI meets the performance gate.

**Scope in**
- **Contract additions (all additive, `v: 1`):** the spike commands, plus `setParam` (value with units), `rotateComponent`, `undo`, `redo`, `newProject`, `openProject` and `saveProject`, with `statePatch` replies for edits and `stateChanged` for open, new and history jumps. `solveResult` returns `display` strings and `resultId`s. The core owns the undo history.
- **Core:** undo/redo of at least 50 steps (CIR-2), debounced recalculation, drawing geometry (pins, orthogonal wire routing), autosave with the last 20 snapshots in `history/` (CORE-9, D7), and long calculations off the UI thread with cancel (CORE-8).
- **Host:** file open and save dialogs (the host asks, the core does the I/O), autosave timer, and the autosave interval setting.
- **Web:** React Flow canvas (dependency reason in the PR), library sidebar with the 10 types, property panel with unit-checked inputs, a problems panel that highlights components, a per-component V/I/P table, energy cards (Wh/dia, autonomia, corrente de carga, tempo de recarga), usage and peak-sun inputs, switch toggling, rating warnings, and the "balanço de potência ✓" indicator. Every user-visible string comes from one pt-BR catalog.
- **Performance work from day one:** the spike learnings in §3. A "Diagnóstico" menu with "Gerar esquema de teste (500 componentes)", "Medir latência" and "Mostrar quadros por segundo", as in the spike, so Sérgio can measure.

**Scope out.** Auto-layout of generated circuits (R6), ngspice and plots (R5), the Grok panel, themes, export to PNG/SVG/PDF/CSV, auto-routing polish.

**Deliverables.** The branch above; the extended schema, fixtures and generated types; the REF-1 sample opening in the UI; the diagnostics tools; performance numbers pasted into the PR (and a short `docs/decisions/` note).

**Acceptance criteria**
- **CIR-1.** All 10 types can be placed, configured with unit-checked params and saved.
- **CIR-2.** Dragging keeps wires attached. Undo/redo covers place, move, wire, delete and value edit, for at least 50 steps.
- **CIR-3.** Editing a value updates the results table within 1 s on REF-1.
- **CIR-4 (UI), CIR-6, CIR-7 to CIR-11 (UI).** Problems are highlighted with pt-BR messages. The table, warnings, energy cards and power-balance indicator show the R2 numbers, matching the engine exactly.
- **CORE-4 and CORE-5 (via the UI).** Save, close and reopen restore the same schematic (carries SPK-9a). A bad file shows a pt-BR error.
- **CORE-8, CORE-9.** Heavy work does not block the UI and can be cancelled within 1 s. Autosave works with the 1–60 min range and 20 snapshots.
- **BRG-1.** Every new message type has valid and invalid fixtures and C# rejection tests, and generated types are fresh in CI.
- **BRG-2.** The web shows only `display` strings from the core. A test fails if the canvas or tables format or compute a number.
- **BRG-3.** An invalid action is refused by C# and the canvas returns to the last core state (carries SPK-5).
- **BRG-4.** A move on a 500-component circuit is answered with a `statePatch` that contains only the moved component and its wires, never the full state.
- **PRF-1 (notebook).** Latency: 95% of command round-trips under 50 ms and none freezes the UI. Report avg, p50, p95 and max, three runs, on REF-1 and on 500 components (carries SPK-6).
- **PRF-2 (notebook).** Fluidity: with 500 components, 95% of frames during drag are ≥ 30 fps. Report avg, p5, % of frames ≥ 30 fps and worst frame, plus pan and zoom. The canvas, symbols and grid stay visible for the whole drag, with no black flash (carries SPK-7).
- **UI-1.** No user-visible English string outside the catalog. A lint or test enforces it, and the reviewer confirms by reading the UI.
- **UI-2 (notebook).** Sérgio builds REF-1 from a blank canvas, and scenarios A, B and C match old SPEC §9 within the displayed precision.

**What the reviewer checks**
- *CI (automatic):* CIR-1 to CIR-3 at core level, CORE-8 and CORE-9 logic, BRG-1, BRG-2, BRG-4 and the core parts of BRG-3, and the web unit tests (identity and `measured` preserved during drag, `onlyRenderVisibleElements` on).
- *Code review:* G1 (no logic or state in `web/`), the contract diff (additive only, G7), React Flow dependency reason, no heavy work on the UI thread, and the pt-BR catalog.
- *Sérgio's notebook (cannot run in CI):* PRF-1, PRF-2, UI-1 by eye, UI-2, and the visual parts of CIR-2 (wires stay attached while dragging). Plugged in, "Melhor desempenho", other heavy apps closed, display scaling noted. If PRF-2 fails, the two spike mitigations are already in, so the next step is Sérgio's decision (see open decisions), not an automatic fallback.

---

### R4: MVP release: hardening and packaging (`chore/r4-mvp-release`)

**Goal.** Turn the R3 build into something Sérgio can install and use daily. **MVP shipped.**

**Scope in.** `dotnet publish` plus the bundled web build into one folder or zip, with a CI artifact. A local log file (no secrets, no user data). pt-BR crash and error screens. Keyboard shortcuts (Ctrl+S, Ctrl+Z, Ctrl+Y). A version display. Fixes for what the R3 bug bash found. A short user guide in the README. A Windows regression checklist.

**Scope out.** New features, ngspice, Grok, an installer, auto-update.

**Deliverables.** The branch above; the publish workflow and artifact; the checklist in `docs/`; the user guide.

**Acceptance criteria**
- **PKG-1.** CI builds a publish artifact from a clean checkout. The artifact runs on a machine with the .NET 10 runtime and WebView2 Runtime only (no SDK).
- **PKG-2.** Logs contain no secrets, and a test or scan checks it.
- **PKG-3.** An unexpected error shows a pt-BR screen and does not lose the project (autosave snapshot present).
- **MVP-1 (notebook).** Sérgio designs one circuit of his own from a blank canvas, saves, reopens, and reads the results without help.
- **MVP-2 (notebook).** PRF-1, PRF-2 and UI-2 are repeated on the published build and still pass.
- **MVP-3.** No open bug that loses data or blocks a core flow.

**What the reviewer checks**
- *CI (automatic):* PKG-1 (artifact exists and unzips), PKG-2, and everything from R1–R3 still green.
- *Code review:* the log content, the publish settings against the README, and no new feature sneaking in.
- *Sérgio's notebook:* MVP-1, MVP-2, and PKG-1 on the artifact. A second Windows PC is a bonus if he has one.

---

### R5: ngspice (`feat/r5-ngspice`)

**Goal.** Embedded ngspice gives OP, DC sweep, AC and transient results, cross-checked against hand calculations and shown as plots.

**Scope in.** Netlist generation with golden files. `ngspice.dll` (x64) loaded by P/Invoke from `native/ngspice/x64` with its BSD-3 notice. Analyses `.op`, `.dc`, `.ac` and `.tran`. Background runs with progress and cancel. ngspice errors captured with pt-BR context and the raw log available. The LED model fitted so `If = 20 mA` gives `Vf = 3.00 V`. A web Simulação screen with a plot library (choice and dependency reason in the PR; the old ScottPlot was WPF-only and does not apply). Contract additions: `requestSimulation`, `simulationProgress`, `simulationResult`, `cancelSimulation`. Results carry `resultId` and a source tag (engine or ngspice).

**Scope out.** Grok, vendor SPICE model import, parameter sweep wizard, PV and battery state-of-charge models.

**Acceptance criteria** (old SPEC §11, tolerances §9.6)
- **SIM-1.** The REF-1 netlist matches a committed golden file with no time-dependent noise.
- **SIM-2.** `ngspice.dll` loads. If missing, the app shows a pt-BR error and the engine features keep working.
- **SIM-3.** `.op` on REF-1: A and C within 3%, B within 0.5%.
- **SIM-4.** `.tran` on the RC reference: V_C(1 s) = 7.5854 V and V_C(5 s) = 11.919 V, within 0.5%, with time step ≤ τ/1000.
- **SIM-5.** `.ac` on the RC low-pass: fc = 1591.55 Hz within 0.5%, −3.01 dB ± 0.05 dB and −45° ± 0.5° at fc, with a Bode plot.
- **SIM-6.** `.dc` sweep of BAT1 from 9 to 13 V in REF-1 A matches (V − 9)/15.1 within 3% for V ≥ 10 V, and is monotonic and continuous from 9 to 10 V (D4). The curve is plotted.
- **SIM-7.** Runs are in the background with progress and cancel. A cancelled run leaves the UI responsive and the project unchanged.
- **SIM-8.** Errors and warnings show as "Erro na simulação: …" with the raw log available.
- **SIM-9.** The fitted LED model is a unit test: `Vf = 3.00 V ± 0.02 V` at 20 mA.
- **BRG-5.** New messages have fixtures, and the plot view shows only core data. The PRF-1 and PRF-2 gates still pass with the plot view present.

**What the reviewer checks**
- *CI (automatic):* SIM-1 to SIM-6 and SIM-8, SIM-9 as tests (on `windows-2025` the `Spice` category can finally run in CI; see open decisions), plus BRG-5 fixtures.
- *Code review:* the ngspice licence notice, P/Invoke safety (marshalling, no crash on a bad netlist), tolerances unchanged, and cancel handling.
- *Sérgio's notebook:* SIM-7 (cancel feels responsive on a long transient), the look of the plots, and PRF-1 and PRF-2 repeated.

---

### R6: Grok assistant (`feat/r6-grok-assistant`)

**Goal.** Grok turns an idea into a proposal the user can review, explains engine results, and proposes changes the engine recalculates. Grok never computes. This also delivers old rule R2 (the app lays out the schematic itself).

**Scope in.** xAI client in the core (never in the web), key from Configurações (Windows DPAPI) or `XAI_API_KEY`, and a model setting (default `grok-4.3`; re-check model ids and prices when R6 starts, since the old spec's numbers date from October). Schemas `circuit-proposal.v0` and `change-proposal.v0` with full-reject validation (old SPEC §7.4) and one automatic retry (D6). Auto-layout in the core. Explain requests carry engine results with `resultId`s, and the system prompt forbids computing numbers. The 0.5% number check marks "não verificado". Accept/reject diff cards, history with source `grok`, and recalculation after accept (D5). Offline and no-credit behavior in pt-BR. Web Assistente panel and Configurações screen.

**Scope out.** Any Grok-computed value, partial application of a proposal, other modules.

**Acceptance criteria** (old SPEC §11)
- **AI-1.** The key never appears in the repo, logs or project files. A test scans them.
- **AI-2, AI-3.** Idea → proposal is validated against the schema. Valid proposals produce a schematic. Unknown types, bad units, dangling pins, no ground or out-of-range values are rejected in full, with reasons, using 10 or more malformed fixtures and no live API.
- **AI-4.** Auto-layout has no overlapping symbols and the wires connect the correct pins (REF-1 plus 3 fixture proposals).
- **AI-5.** A snapshot test of the explain payload shows engine results with `resultId`s and the "never compute" system prompt.
- **AI-6.** A mocked reply with a number that matches no engine result within 0.5% is marked "não verificado".
- **AI-7.** A change proposal shows a diff card. Accept applies it, records history (source: grok) and triggers recalculation. Reject leaves the project untouched.
- **AI-8.** No key, no network, 401/402/429 or a timeout shows a pt-BR status, and design, calculation and simulation keep working.
- **AI-9 (notebook, manual).** The text "um painel solar de 18 V carregando uma bateria de 12 V que alimenta uma fita de LEDs com resistor" gives a schematic equivalent to REF-1, and after editing values only it passes CIR-5 and SIM-3.
- **BRG-6.** Contract additions have fixtures, and the web never receives the API key.

**What the reviewer checks**
- *CI (automatic):* AI-1 to AI-8 and BRG-6, using mocks and fixtures. CI never calls the live API.
- *Code review:* the system prompt text, that the explain path sends only engine results, that nothing in `web/` calls xAI, and that proposals are never partially applied.
- *Sérgio's notebook (needs his API key and internet):* AI-9, one real explain flow, and the offline mode (Wi-Fi off). The reviewer does not handle the key.

## 5. Decisions still open

1. **Host shell: WPF or WinForms.** `CLAUDE.md` allows either. This plan assumes **WPF** (the spike and the old app used it). Sérgio to confirm in R1.
2. **PR size rule.** `CLAUDE.md` says "Keep pull requests small and focused", while this plan uses fewer, bigger milestones. Proposed fix in R1: "one milestone per PR, reviewable commit by commit".
3. **Milestone names.** The plan uses R1–R6 to avoid clashing with the archive's M0–M6. Rename if Sérgio prefers.
4. **pt-BR message source.** The spike sent pt-BR messages and formatted numbers from C#. The old spec said strings in `.resx`. Proposed: core messages and number formatting stay in C# (`.resx`), and the web catalog covers only UI chrome. Not final.
5. **Where the spec lives.** `main` has no `SPEC.md`. REF-1 values (§9) and the CORE/CIR/SIM/AI criteria need a home. Proposed: `docs/` files, with the plan and acceptance IDs kept there, created in R1 or R2.
6. **Project file format.** Reuse `schemaVersion 0.1` and `project.v0.json` from the spike, or start a fresh version. This plan assumes reuse, since REF-1 already round-trips.
7. **SPK-7 evidence.** The decision note says the first drag test failed (avg 25 fps, p5 12 fps, 50% of frames ≥ 30 fps), and that the retest and SPK-10 were still pending. I found no recorded retest result. R3's PRF-2 is therefore the first gate on new code. If it fails after the spike mitigations, the next step (profile further, simplify the canvas, or reconsider the web UI) has no owner yet.
8. **LED outside conduction.** The old spec defines no engine behavior there (proposed ENG-1).
9. **Packaging.** Framework-dependent (README: needs the .NET 10 runtime) or self-contained, and whether Windows 10 must be tested.
10. **Run `Spice` tests in CI.** The old CI filtered them out. On `windows-2025` with a committed `ngspice.dll` they can run. Proposed: run them.
11. **R5/R6 order and R6 split.** See §2.
12. **Plot library** for R5, chosen in that PR with its reason.
13. **Next module after circuits** (thermal or mechanics): still open from the old spec (§12.1). Out of scope here.
14. **Whether R4 merges into R3.** Decide after R3 review.

## 6. README line 17 and conflicts found

**README.md line 17 on `main` (verified):**
```
- .NET 10 SDK, pinned to `10.0.100` in `global.json` (roll forward within the same feature band).
```
**`global.json` on `main` (verified):**
```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature"
  }
}
```
`CLAUDE.md` already says "with `rollForward` set to `latestFeature`". Microsoft's docs describe this exact file as selecting "10.0.100 or any later feature band or patch for 10.0". So README line 17 is wrong: `latestFeature` is not limited to the same feature band.

**Proposed replacement for line 17:**
```
- .NET 10 SDK, pinned to `10.0.100` in `global.json`, with `rollForward` set to `latestFeature` (any newer installed 10.0 feature band or patch is accepted; a newer minor or major version is not).
```

**Conflicts and gaps between `README.md` / `CLAUDE.md` and the old spec**
1. README line 17 contradicts `global.json` and `CLAUDE.md` (above).
2. **PR size:** `CLAUDE.md` "Keep pull requests small and focused" versus one PR per big milestone.
3. **Stack:** old spec is WPF canvas, MVVM, ScottPlot, `.resx`, `Labz.Core.Drawing` rendered in WPF. The restart is a React UI in WebView2. The old milestones M2 (XAML editor), the old SPK-9b (XAML compatibility) and SPK-10 (Grok 4.7 adds a message type) no longer apply.
4. **Folders and names:** old `src/Labz.*` and `tests/` per project versus `core/`, `host/`, `web/`, `schemas/`, `tests/`.
5. **CORE-7 grew:** old wording covers engine assemblies and WPF only. New wording covers everything under `core/` and any bridge assembly, and adds WinForms and WebView2.
6. **Old rule R2 (auto-generated schematic)** is in `AGENTS.md`, but the MVP is manual drawing. It lands in R6. `CLAUDE.md` does not mention it.
7. **Old rule R4** says strings in `.resx`. The web UI needs a catalog (open decision 4).
8. **`CLAUDE.md` calls the restart "WPF or WinForms"**; the old spec and spike use WPF.
9. **Perf wording:** `CLAUDE.md` says "ideally near 60 fps", the gate is 95% of frames ≥ 30 fps. The old spec's CIR-3 (table updates within 1 s) is kept as a separate criterion.
10. **Spike status:** the decision note says the recommendation is provisional and SPK-7 retest and SPK-10 are pending. `CLAUDE.md` calls it superseded and adopts the web UI anyway. I found no recorded retest result.
11. **Old repo facts that are stale:** local path `C:\Users\Serginho\LABZ` and "will be pushed to GitHub later"; `AGENTS.md` and `SPEC.md` at the root (they are not on `main`).
12. **Old spec gap:** LED fixed-drop behavior when not conducting is not defined (ENG-1).
