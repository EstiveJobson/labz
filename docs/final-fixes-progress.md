# Deferred fixes from Parts 2–4: progress

Branch `fix/deferred-p2-p4`, from `main` at d873e44 (Parts 1–4 merged). One draft pull request to `main`: "Deferred fixes from Parts 2-4 (P2, UX, P3)". Items come from the independent reviews of PR #15, #16 and #17, plus Sérgio's UX requests. Every item has an ID; the ID is in its commits and in the PR table.

A new session continues from this file: read the rules, find the first item that is not `done`, and go on from there.

## Rules (never break these)

- Work only on `fix/deferred-p2-p4`. Never commit to `main`, never merge, never force-push, never amend or rebase pushed commits (add a new commit).
- Small commits, one logical change each, English messages with the item ID, for example `fix(spice): never unload a running ngspice library (PR16-P2-crash)`.
- No `Co-authored-by` trailers and no AI or tool attribution anywhere. Before every push: `git log origin/main..HEAD --format=%B`.
- Never print, log, echo or commit a secret, including the xAI key and `XAI_API_KEY`. Tests use fake keys built at run time and fake HTTP handlers. Never call the real xAI API.
- Repo text is English; user-facing app text is natural pt-BR.
- Bridge contract stays `v: 1` and changes are additive (schema, fixtures and generated TypeScript types updated; `npm run check:generated` green).
- CORE-7: only `host/` references WPF, WinForms or WebView2.
- The core is the single source of truth (BRG-2). Panel sizes are the only UI-only state the web keeps.
- No new dependency unless there is no reasonable alternative, with the reason in the PR body.
- Each item comes with tests that fail without the fix (revert the fix for a moment to check).
- Local checks before every push, the same as CI: `cd web; npm ci; npm run check:generated; npm run lint; npm run typecheck; npm test; npm run build; cd ..; node --test "tools/**/*.test.mjs"; dotnet build -c Release; dotnet test -c Release; node tools/package/package.mjs`.

## Phases and checkpoints

At the end of each phase: run the full local checks, update this file, commit, push, update the PR body.

0. Setup (branch, baseline, this file).
1. P2 correctness and safety. Then open the draft PR.
2. Release, legal and tooling P3s.
3. Sérgio's UX requests.
4. Editor and display P3s.
5. Test hardening and the assistant P3s.
6. Wrap-up: docs, green CI on windows-2025, PR table with real evidence, ready for review (not merged).

## Status

| ID | Phase | Status | Commit |
| --- | --- | --- | --- |
| PR16-P2-crash | 1 | done | 977bc91, 51fc162 |
| PR15-P2-1 | 1 | done | 84dc4a3, 14c4e72 |
| PR15-P2-2 | 1 | done | 87d8fdb |
| PR15-P2-3 | 1 | done | 4a2a063 |
| PR17-P2-1 | 1 | done | 01f00a3, a068bec |
| PR16-P3-1 | 2 | done | fd30ccc |
| PR15-P3-8 | 2 | done | 40a24f7 |
| PR15-P3-6 | 2 | done | efde0b3 |
| PR15-P3-7 | 2 | done | 5c4b8a9 |
| PR17-P1-1b | 2 | done | cec5f4c |
| PR15-P3-12 | 2 | already fixed on main; test added | 675ea68 |
| UX-RESIZE | 3 | done | 0cb535d |
| UX-AC | 3 | done | cff6620 |
| UX-DC | 3 | done | cbaf1e4, 640238c |
| PR15-P3-1 | 4 | done | eb9f494 |
| PR15-P3-2 | 4 | done | b52bb85 |
| PR15-P3-3 | 4 | done | 855e522 |
| PR15-P3-4 | 4 | done | 7b92f0c |
| PR15-P3-9 | 4 | done | c49ef03, 91e3ea4 |
| PR15-P3-10 | 4 | done | 794787d |
| PR15-P3-11 | 4 | done | 123f9ef |
| PR17-P3-7 | 4 | done | 9e85f45 |
| PR15-P3-5 | 5 | done | 932f066 |
| PR15-P3-13 | 5 | done | aeead2a |
| PR16-P3-2 | 5 | done | 921b481 |
| PR16-P3-3 | 5 | done | f3c45f1 |
| PR16-P3-4 | 5 | done | 51b10f5 |
| PR16-P3-5 | 5 | done | fbd753f, c8b1492 |
| PR16-P3-6 | 5 (done with PR15-P2-1) | done | 14c4e72 |
| PR17-P3-1 | 5 | done | c4e812f |
| PR17-P3-2 | 5 | done | 824aecd |
| PR17-P3-3 | 5 | done | b39a52d |
| PR17-P3-4 | 5 | done | 0682851 |
| PR17-P3-5 | 5 | done | 5b262bd |
| PR17-P3-6 | 5 | done | d84732c |

## Baseline (Phase 0)

First full local run on 2026-12-08 at d873e44 (Windows 11, .NET SDK 10.0.404, Node 26.14.0, `core.autocrlf=true`): all green. Web 152 tests (15 files), tools 66 tests, .NET 733 tests (all suites, including Category=Spice), `node tools/package/package.mjs` built `LABZ-0.1.0-win-x64.zip`. No flaky test seen in this run; `SolveTests.An_edit_on_ref1_publishes_new_results_within_a_second` is known to flake under CPU load (PR16-P3-5).

## Items

Line numbers come from the reviews and may have moved.

### Phase 1: P2 correctness and safety

#### PR16-P2-crash (top priority): cancelling a slow analysis crashes the app
- Where: `core/Labz.Spice/NgspiceSession.cs`. `Run()` (~l.93) calls `Broken(run, Cancelled, HaltTimeout)` on halt timeout; `Broken()` (~l.148-153) sets `s_library = null` and calls `library.Free()`; `Wait()` (~l.121-125) does `bg_halt` then `Finished.Wait(HaltTimeout)`. A `.op` ignores `bg_halt`, and "newest request wins" (pressing Simular again) takes the same path. With the ngspice thread still running, FreeLibrary kills the process (access violation on Windows).
- Fix:
  1. Never call `Free()` while `ngSpice_running()` is true or the run's thread has not finished. On halt timeout return `Cancelled` with `HaltTimeout`, keep the library loaded, and mark the session "busy until the previous run ends".
  2. The next `Run()`, inside the existing Gate, waits for the previous run to finish (`run.Finished` or `!Running()`), with no fixed deadline, and honours its own cancellation token. If that token is cancelled while waiting, return Cancelled without starting.
  3. `Free()` only on the `Exited` (ControlledExit) path. On `Dispose` or app exit with a run still going, wait a bounded time and then skip `Free()` (the process is ending anyway); never free under a running thread.
  4. The UI stays responsive and shows a pt-BR status while the previous run is still finishing: "Aguardando a simulação anterior terminar…". Reuse the existing `SimulationProgressPayload.Display`/`State`; if a new field is needed, add it as an optional field (additive), with schema, fixture and generated types.
  5. A test hook (an internal static or constructor option) to shorten `HaltTimeout`, so tests do not wait 1 s.
- Tests: `[Trait("Category","Spice")] A_halt_timeout_never_unloads_a_running_library` (a large `.op` of about 30,000 diode+resistor branches or an equivalent slow netlist; HaltTimeout shortened; cancel at about 100 ms; assert the process stays alive, status is Cancelled/HaltTimeout, and the next run is Done). A bridge test: a second Simular during a long `.op` does not crash, shows the pt-BR waiting status and publishes only the newest result. A web test that the waiting status text is shown. The test netlist generation is deterministic and the test finishes in well under a minute on windows-2025.

#### PR15-P2-1: net "0" works as a hidden ground in the editor
- Where: `core/Labz.Modules.Circuits/Model/CircuitGraph.cs` (~l.7, 12, 25, 61: `GroundNetId = "0"`, `HasGround` counts a net named "0"), `Editing/CircuitEditor.cs` (~l.178 DeleteComponent, ~l.296-309 DeleteWire net split), `Editing/TestSchematic.cs` (~l.38), `samples/REF-1-solar-led/project.labz.json`, and the assistant readers that mention "0".
- Repro: in REF-1 delete the wire BAT1.- to GND.g: the LEDs stay lit, BAT1 is unchanged (11,98 V, -198,7 mA) and no problem is shown. Delete the GND component: no "não tem terra". The ngspice run does the same, because the NetlistWriter reuses the graph's ground.
- Fix: in the editor, ground comes ONLY from the Terra (GND) component. Remove the "net named 0 is ground" rule from `CircuitGraph` (`HasGround` and the ground merge use ground pins only). When a project is loaded, a net with the id "0" is renamed to a fresh id (`NextId("N", ...)`) so old files still open; if such a file has no GND component it correctly shows the no-ground problem. Rename the "0" net in REF-1 and `TestSchematic.cs`. The SPICE node "0" that the NetlistWriter writes for the ground node stays as is. The validator must also report a connected group of components with no path to a ground pin (for example after deleting the wire to GND), as a blocking problem that suspends the calculation. Goldens and fixtures only change where a net id is renamed: any change in a number is a bug.
- Tests (EditorBridgeTests and Circuits tests): (a) deleting GND from REF-1 gives `MissingGround` and solve `blocked` ("Cálculo suspenso"); (b) deleting the wire GND.g-BAT1.- gives a blocking no-ground-reference problem and `blocked`; (c) a file with a net "0" and a GND opens with the net renamed and the same results; (d) the R2 fixtures stay equal; (e) web: the banner "não tem terra" and the suspended chip show for state (a). Also add the Spice test of PR16-P3-6 after this fix.

#### PR15-P2-2: a dimensionless parameter shows an SI prefix ("Profundidade de descarga útil: 500 m")
- Where: `core/Labz.Bridge/StateProjector.cs`, `QuantityDisplay` (~l.130-145), called for `ParameterKind.Quantity` also when the unit is dimensionless.
- Fix: when `parameter.Unit.Dimension == Dimension.None`, show `QuantityFormatter.FormatNumber(value)` ("0,5"). Typing `0,5` must also show "0,5" again after the round trip.
- Tests: BAT1 `usableDepthOfDischarge` displays "0,5" in REF-1; round trip after `setParam`; a non-dimensionless quantity (for example "250 mW") still shows its prefix.

#### PR15-P2-3: the release zip has no third-party license notices
- Where: `tools/package/package.mjs` (~l.57-59 copies only the font OFL files) and `tools/package/check-package.mjs` (~l.19-20 required list).
- Fix: generate `licenses/THIRD-PARTY-NOTICES.txt` in package.mjs, with no new dependency: the LICENSE files of the production npm dependencies (`npm ls --omit=dev --all --parseable`, plus the bundled ones: React, react-dom, scheduler, @xyflow/react, @xyflow/system, zustand, classcat, d3-*, and uPlot), and the license files of the NuGet packages listed in `Labz.Host.deps.json` (JsonSchema.Net, Json.More, JsonPointer.Net, Humanizer, Microsoft.Web.WebView2 and others), read from the NuGet cache. Each entry has the package name, version, license id and the full text. The packaging fails if one license text cannot be found.
- Tests: `check-package` requires the file and that it names React, @xyflow, d3, zustand, uPlot, JsonSchema.Net, Humanizer and WebView2; a `check-package.test.mjs` case where the file is missing or empty fails.

#### PR17-P2-1: an old Grok proposal is still accepted after switching project or changing the topology
- Where: `core/Labz.Bridge/BridgeDispatcher.cs` `DecideProposal` (~l.403-444), `core/Labz.Modules.Circuits/Assistant/ChangeProposalReader.cs` (stale check compares only the `from` value), `core/Labz.Bridge/AssistantService.cs` (`_pending` is not cleared on new/open), `web/src/editor/store.ts` (`applyState` does not clear `assistantReply`).
- Repro: on REF-1 ask a question (R1 150 -> 180 Ω), run newProject then openProject REF-1, then Aceitar: "accepted" on the new project. The same after deleting R3 and changing R2.
- Fix: store in `PendingProposal` the `ProjectDocument.Id` and a canonical hash of the circuit without layout, both taken from the snapshot that was sent to Grok. In `DecideProposal`, if the project id or the hash changed, answer `proposalUpdated` with status `stale` and the pt-BR reason `Strings.ProposalStale("o projeto mudou desde a pergunta")`, applying nothing. Clear `_pending` on load, newProject and openProject. In the web, clear `assistantReply` and the proposal update when a `stateChanged` carries another `document.id`.
- Tests: `A_change_after_opening_another_project_is_stale`; `A_change_after_a_topology_edit_is_stale`; a web test "a new project clears the proposal card". Moving a component (layout only) must NOT make a proposal stale.

### Phase 2: release, legal and tooling P3s

#### PR16-P3-1: licences for libomp and LGPL source
libomp140 (LLVM OpenMP, Apache-2.0 with LLVM exception) ships with no licence text; libsndfile (LGPL-2.1) and the KLU/numparam parts of ngspice (LGPL) have no source link or offer. Add `native/ngspice/licenses/llvm-openmp-LICENSE.txt` (Apache-2.0 text plus the LLVM exception), a "Source code" section in `native/ngspice/README.md` and the root README with the exact ngspice 47 and libsndfile 1.2.2 source tarball URLs and a one-sentence written offer, and make `check-package.mjs` require the new files in the zip (uPlot is covered by PR15-P2-3). Test: check-package fails when `llvm-openmp-LICENSE.txt` is missing.

#### PR15-P3-8: zip traceability and size
The zip version points to the PR merge commit, not the PR head. In ci.yml use `actions/checkout` with `ref: ${{ github.event.pull_request.head.sha || github.sha }}` (or `-p:SourceRevisionId`). In package.mjs drop `Microsoft.Web.WebView2.*.xml` (~820 kB), the WinForms dll and any duplicated WebView2Loader.dll that is not needed at runtime (verify the app still starts: keep the loader that WebView2 loads). `check-package` forbids `*.xml` and checks that the version shown inside the zip matches the zip file name. Tests in check-package.test.mjs.

#### PR15-P3-6: CORE-7 only evaluated in Debug
`<UseWPF Condition="'$(Configuration)'=='Release'">true</UseWPF>` and a Release-only WebView2 PackageReference slip through. In `tests/Labz.Architecture.Tests/EvaluatedProjectRules.cs` (~l.31-42) also evaluate with `-p:Configuration=Release`. Negative tests for both cases.

#### PR15-P3-7: attribution guard gaps
`tools/attribution-guard/check-attribution.mjs` (~l.18-46) lets through a set of tool trailers and phrases (a "Made-with" trailer naming an editor tool, "Generated-by"/"Generated-with" trailers naming an assistant, "AI" + "generated", "<assistant>-generated code", "with help from <assistant>", and pt-BR forms built from the verbs fazer, gerar, desenvolver and assistir followed by a tool or "IA"). The review's exact strings are rebuilt from pieces in `check-attribution.test.mjs`. Add: a generic trailer rule `^\s*[\w-]+-(?:by|with)\s*:.*TOOLS`; `\b(?:ASSISTED_TOOLS)[\s-]generated\b`; pt-BR verbs `feit|desenvolvid|assistid|produzid`; "com (o )?(auxílio|ajuda) d[oa]". One test per case, and one test per case that normal text still passes (for example the uPlot `cursor: { show: false }` option). Do not write the forbidden strings into any committed file outside the guard's own tests; build them in the tests from pieces if the guard scans test files.

#### PR17-P1-1b: line-ending hardening
The CRLF golden failure was fixed on main (`AssistantPrompts.Lf`, test `ExplainAndRetryTests`). Add the missing root cause fix: `.gitattributes` gets `* text=auto eol=lf`, `*.cs text eol=lf`, `*.json text eol=lf` (keep `*.dll binary`), and renormalize only if `git add --renormalize .` shows a clean, expected diff. Confirm the golden test passes on Windows with `core.autocrlf=true`.

#### PR15-P3-12: tool name in docs
Reword the tool-named agent identity mention in docs/progress.md (and any other doc) to "agent identity attribution case". Do not rewrite existing commits or merged PR text.

### Phase 3: Sérgio's UX requests

#### UX-RESIZE: every panel resizes by dragging its border
- Panels today: the left component library (`.palette`, 232 px, `web/src/ui/Palette.tsx`), the right slot (`PropertiesPanel` or `AssistantPanel`, `.properties`, 304 px), and the bottom dock (`ResultsPanel` with Resultados/Problemas/Notas, or `SimulationPanel`, `.results`/`.simulation`, in `web/src/ui/Editor.tsx` `.workspace`/`.main`). The Problemas panel is a tab of the bottom dock, so it resizes with it. Any panel added later must use the same mechanism: add a one-line rule to CLAUDE.md ("every panel uses the shared splitter").
- Build one reusable piece: a pure module `web/src/ui/layout.ts` (clamp, defaults, storage read/write with an injected Storage, versioned key `labz.layout.v1`, validation that ignores corrupted data) and a `Splitter` component (`role="separator"`, `aria-orientation`, `aria-valuenow/min/max`, `aria-label` in pt-BR such as "Redimensionar o painel de componentes"). Behaviour:
  - Drag the border with the mouse or touch (pointer capture, `touch-action: none`, cursor `col-resize` or `row-resize`, no text selection while dragging, a visible 6-8 px hit area with a highlight on hover and drag; the visible hairline stays thin).
  - Min and max sizes: left 180-420 px (default 232); right 260-560 px (default 304); bottom dock 120 px to 70% of the window height (default as today: the Resultados panel's natural height and 62% for Simulação; each of the two docks has its own remembered size). The schematic area keeps at least 320 px of width and 200 px of height: when the window gets smaller, the sizes are clamped again so the schematic never disappears.
  - Remember the size across sessions in `localStorage` under `labz.layout.v1` (the WebView2 user data folder is persistent; check that the CSP and the virtual host allow it and that nothing in the app clears it). Read it defensively: a missing, corrupted or out-of-range value falls back to the default or is clamped. Layout is UI-only state; it never goes to the core.
  - Double-click on a border resets that panel to its default size (and forgets the stored value).
  - Keyboard: with the separator focused, arrow keys move it by 16 px (Shift: 64 px), Home resets it.
  - The schematic takes the remaining space. React Flow keeps working while panels change (no blank canvas, no lost selection). After a drag ends, refit the schematic only if the user has not zoomed or panned since the last fit; never refit during the drag.
- Tests (Vitest, node environment, logic in the pure module): clamp at min and max for each panel and for a small window; persistence round trip; corrupted and out-of-range storage; reset to default; keyboard steps; the separator's ARIA values in `renderToStaticMarkup`. If a real pointer test is worth it, a jsdom devDependency is allowed for that one test file with the reason in the PR body; otherwise test the drag math as pure functions. Add a "Painéis redimensionáveis" section to docs/regression-checklist.md.

#### UX-AC: a `.ac` with nothing to show gets a pt-BR explanation, not a noise plot
- Repro (REF-1 scenario A, S1 open): source PV1, output N10AB: gain flat near -250 dB and phase 0°, with an axis of -220..-280 dB. Numerically correct (PV1 is disconnected and REF-1 has no C or L), but useless.
- Where: `core/Labz.Modules.Circuits/Spice/CircuitSimulator.cs` (the `.ac` run and results) and `core/Labz.Bridge/SimulationProjector.cs`. `SimulationResultPayload.Message` and `Problems` already exist and can carry the text; if a field is needed, make it optional.
- Fix, decided in the core, never in the web:
  1. The chosen AC source is disconnected from the output (for example S1 open, so the source's positive terminal has no conducting path to the rest of the circuit, treating open switches as breaks and ignoring the ground return), or every gain in the sweep is below -200 dB: the run ends Done, with no plot, and the message "A fonte {nome} está desligada do circuito (por exemplo, por uma chave aberta), então nada chega à saída. Feche o caminho e simule de novo."
  2. The circuit has no capacitor and no inductor: the message "O circuito não tem capacitor nem indutor, então a resposta é plana em todas as frequências. Adicione um C ou um L para ver uma curva." Keep the flat plot only when the source is connected, with a y-axis that has a sane minimum span (at least 6 dB; never zoom into numerical noise). When both conditions apply, show the disconnected-source message.
  3. The web shows the message in the Simulação panel in place of the empty plot, in the same style as the other notes, and still lists the log.
- Tests: Spice/Circuits golden-free tests on REF-1 scenario A (S1 open) -> message 1 and no series; REF-1 scenario B with `.ac` -> message 2 plus a flat plot with a span of at least 6 dB; `rc-ac` still plots a Bode curve with `fc`, -3,01 dB and -45° (SIM-5 unchanged); a web test that the message replaces the plot.

#### UX-DC: `.dc` plots ~40 traces; default to the key signals and let the user pick the others
- Repro: `.dc` on REF-1 plots every node voltage and every branch current; the legend is unreadable.
- Where: `core/Labz.Bridge/SimulationProjector.cs` (`SimulationSeriesView`, ~l.78-129) and `web/src/simulation/SimulationPanel.tsx`, `Plot.tsx`, `plotOptions.ts`.
- Fix: the core marks the default series with an additive optional boolean `default` on `SimulationSeriesView` (schema, fixtures, generated types). Defaults: the swept source's voltage and current, every battery and solar panel's terminal voltage and current, the first LED branch (its current and its anode voltage) and the load (the highest-power resistor or the LED rail), capped at 6 series per axis group. The web plots only the default series at first and shows a legend with a checkbox per series (pt-BR labels, colours stable per series), "Só os principais" and "Mostrar todos" buttons, and a filter box when there are more than 8 series. The choice lives in the panel state for the session only. The row/column data in the message is unchanged.
- Tests: the core marks 4-6 defaults per axis group on REF-1 and includes the swept source and the battery; every other series is still present; `.ac` and `.tran` still plot everything they plotted before; a web test that the legend lists all series, only the defaults are plotted at first, and "Mostrar todos" plots all.

### Phase 4: editor and display P3s

#### PR15-P3-1: exponents in `FormatNumber`/`FormatPercent`
`core/Labz.Core/Units/QuantityFormatter.cs` (~l.100): `ToString("G4")` switches to exponent notation from 10^4 ("5,921E+06 %", `FormatNumber(12345)` -> "1,234E+04", `FormatNumber(99999)` -> "1E+05"). Below 1e15 round to N significant digits and format with no exponent; above it use the existing `Scientific`. Tests: `FormatPercent(592.1)` -> "59210 %", `FormatNumber(12345)` -> "12345", `FormatNumber(99999)` -> "99999" or "100000" in pt-BR format, `FormatNumber(999,95e12)` consistent with `Format`.

#### PR15-P3-2: numeric noise in the power balance line
`core/Labz.Bridge/SolveProjector.cs` (~l.50-57) shows "3,428E-15 W". When closed show the supplied power or "≈ 0 W"; when open, show the leftover. Treat values below a documented epsilon as 0. Tests with +/-3.4e-15 W and a real open balance.

#### PR15-P3-3: the first fit on REF-1 cuts the last row
`web/src/ui/Editor.tsx` (`fitRequest`, ~l.42) and `canvas/Schematic.tsx`: run `fitView` after `useNodesInitialized()` and after the panel layout is known (also covers UX-RESIZE). Test with the FlowModel or a pure function that the fit bounds include every node.

#### PR15-P3-4: a blank project opens with the blocking "não tem terra"
`core/Labz.Modules.Circuits/Validation/CircuitValidator.cs` (~l.28): skip `MissingGround` when there are no components. Test: empty model has no problems; one resistor still has `MissingGround`.

#### PR15-P3-9: pt-BR wording
(1) Replace "histórico de autosave" with natural pt-BR such as "cópias automáticas" in `core/Labz.Bridge/Strings.resx` (`ActionFailedSnapshot`) and `host/Labz.Host/Strings.resx` (`CrashContinueSaved`, `CrashClosingSaved`). (2) "Valor inválido em R1.resistência" (`core/Labz.Modules.Circuits/Strings.resx` ~l.57 and the other `{0}.{1}` messages): word it as "na resistência de R1". (3) A 5000-digit value gets the generic "A mensagem não segue o contrato da interface.": give a field-level message ("O valor é longo demais.") before the contract check. (4) `web/src/i18n/ui1.test.ts` also scans the core and host `.resx` files for English words. Tests for each.

#### PR15-P3-10: light flash on open
`host/Labz.Host/MainWindow.xaml` (~l.9, `#F4F7FB`) and `MainWindow.xaml.cs` (~l.88, `DefaultBackgroundColor`): use the black theme colour from `docs/design/tokens.css`. CORE-7 is not affected (host only). Test what can be tested (a constant shared by both places); the rest is a manual check.

#### PR15-P3-11: scenario selector
`web/src/ui/TopBar.tsx` (~l.39-40) sends two `setParam`, so one click is two undo steps and can leave a half state if the second fails. Make it ONE step (an additive atomic message or batch that sets S1 and S2 together), and show "Noite/Dia" only for REF-1 or when its switches really are the scenario switches (`web/src/ui/scenario.ts` ~l.28 matches any circuit that has S1 and S2). Tests: one undo restores both switches; a circuit with S1 and S2 that is not REF-1 does not show the selector.

#### PR17-P3-7: pt-BR consistency
"Chave gravada" vs "Chave salva": pick one wording across Settings and assistant messages.

### Phase 5: test hardening and the assistant P3s

#### PR15-P3-5: tests that miss regressions
(a) `BridgeDispatcher.Patch` (~l.570-578): a merge of two large nets gives a patch above 64 KiB that is answered as a split `stateChanged`. (b) `SolveService` (~l.53, ~l.112-115): one test that the previous solve's token is cancelled, and one that a result for an old revision is not published, each failing alone when its guard is removed. (c) `web/src/bridge/client.ts` (~l.128-131): `request()` with a 70 kB payload rejects with `too_large` and never calls `postMessage`.

#### PR15-P3-13 (optional, only if small): automate checks done by hand
No external harness; use the repo's own tests. UI-2: build REF-1 from scratch through the bridge and compare scenarios A, B and C with the sample. CIR-2: wire end points equal pin positions while a component is dragged (pure FlowModel test). PRF-1: a smoke test that generates the 500-component test schematic and checks it with a very generous time budget (a smoke test, not a gate). "Removing the ground shows the banner" is covered by PR15-P2-1.

#### PR16-P3-2: SIM-8 warnings are untested
`core/Labz.Spice/NgspiceSession.cs` `ActiveRun.Line()` (~l.216 `Warnings.Add`). A Spice test with a netlist that makes ngspice warn without failing (for example a `.tran` with `tstep` larger than `tstop/50`, or an unknown `.option`): status Done, a non-blocking `simulation_warning` note with the pt-BR `SimWarnings(n)` text, and the `Warning` line in the log. Removing `Warnings.Add` must make it fail.

#### PR16-P3-3: surviving mutants
(I01) `CircuitSimulator.LogInterpolate` (~l.311): run SIM-5 also at 5 points per decade, and a 2-point unit test (10 Hz -> 0, 1 kHz -> 2 gives exactly 1,0 at 100 Hz). (P01) `SimulationProjector.MaxRows` (2001): the thinning test uses the literal 2001. (G01) `NgspiceSession.MaxLogLines` (5000): a run with more than 5000 log lines gives `Log.Count == 5000`. (G04) `destroy all` (~l.66): `Two_runs_in_a_row_do_not_mix_their_plots` also asserts that the second run does not expose vectors of the first, using different node names. (W04) `web/src/simulation/plotOptions.test.ts`: call `values` with a split that has no label from the core and expect `''`.

#### PR16-P3-4: newest request wins is not proven to cancel the old run
`core/Labz.Bridge/SimulationService.cs` (~l.58, `_current?.Source.Cancel()`). A test with a fake simulator that only ends when its token is cancelled: request 1's token is cancelled within 1 s of request 2, and only request 2 publishes. Removing the line must fail it.

#### PR16-P3-5: flaky timing test
`tests/Labz.Bridge.Tests/SolveTests.cs` `An_edit_on_ref1_publishes_new_results_within_a_second` (~l.121) failed under CPU load in #16 and again in #17. Wait for the `done` event with a longer deadline (5 s) and measure the latency separately and report it, or mark it `Category=Timing` and keep it out of the gate. It must not be able to fail CI for timing alone.

#### PR16-P3-6: Spice test "REF-1 without GND is Blocked"
After PR15-P2-1: delete the GND component, run `.op`, expect the simulation status Blocked and no ngspice run (the same for a deleted ground wire).

#### PR17-P3-1: surviving mutants of the assistant
NumberCheck tolerance: values at x1,0049, x1,0051, x0,9951, x0,9949 and exactly x1,005 (`NumberCheckTests.Numbers_are_compared_within_half_a_percent`), a negative "−198,7 mA" and "198,7 mA" against a negative `BAT1.I` (both verified), and "de 3 a 5 V" (the "a" is not a unit). Newest-request-wins for the assistant: `The_newest_request_wins_and_cancels_the_older_http_call` with `FakeXai.Hang()` then `Reply()`, a handler that records `token.IsCancellationRequested`, only the newest `requestId` publishes `assistantReply`. The cancel test uses a very long timeout (1 h) and asserts that the handler's token was cancelled. A reply of 200 components with long `role` strings stays within 64 KiB with trimmed items (`Fit`). After "reject", "accept" of the same proposal id answers `stale`. Web: `SettingsDialog.test.tsx` types a key, saves, and expects the field to be empty.

#### PR17-P3-2: the key is not validated when saved
`core/Labz.Bridge/AssistantService.cs` `ApplySettings` (~l.84) and `CredentialStore.Save`. A key with a line break is saved and then every request fails with "O assistente falhou inesperadamente"; a key with "é" gives a misleading "sem conexão". Accept only visible ASCII (0x21-0x7E), refuse the rest with `EditException(Strings.AssistantKeyInvalid)`, pt-BR: "A chave tem caracteres inválidos. Cole só a chave da xAI.", and save nothing. Tests for both cases, with fake keys built at run time, and that nothing was written.

#### PR17-P3-3: unknown unit is compared as a bare number
`core/Labz.Assistant/NumberCheck.cs` (`IsUnit` false falls to `MatchBare`, ~l.43-52): "12 kg" and "12 V/h" come out verified as `BAT1.nominalVoltage`. When the number is attached to a word that is not a unit, compare as a bare number only if the word is in a small list of count words (LEDs, vezes, ramos, componentes, resistores...); otherwise `Verified=false`. Tests: "12 kg", "12 V/h" and "12 xyz" are not verified; "12 LEDs" and "3 vezes" keep working.

#### PR17-P3-4: the "grok" history entry survives Undo
`BridgeDispatcher.DecideProposal` -> `AssistantHistory.RecordChanges` (`core/Labz.Modules.Circuits/Assistant/AssistantHistory.cs`): after accepting R1 150 -> 180 Ω and one Undo, the history in the project file still says 180 Ω. Add the history to the undo snapshot (preferred) or record a "desfeito" entry with source `user`. Test: accept, undo, and check the history and the saved file.

#### PR17-P3-5: AutoLayout wires cross symbols and the drawing is huge
`core/Labz.Modules.Circuits/Drawing/AutoLayout.cs` and `WireRouter.cs`: a series of 198 R has 197 wire segments through other symbols and is 31,840 px wide (99 grounds: 15,820 px wide; 198 in parallel: 31,820 px tall). Wrap columns and rows into bands (at most 8 columns, then a new band), route wires through the channels between cells, and keep 0 overlaps. Tests: no wire segment crosses the box of a symbol that is not one of its two ends, for REF-1 and the 4 proposal fixtures and for the 198-R series; width and height stay under a sane bound (for example 4000 px for 198 components).

#### PR17-P3-6: mask the key in the reply text
`core/Labz.Bridge/AssistantService.cs` `Segments` and `RejectionView`: before publishing, replace any occurrence of the key in use with "••••". Test with an echo server (a fake handler that returns the key) using a fake key built at run time: it never reaches the web, files or logs.

## Manual checks for Sérgio (pt-BR)

These need Sérgio's Windows notebook and, for some, his real xAI key, so they are not code tasks.

MANUAL CHECKS FOR SÉRGIO (pt-BR)
1. Atualize e rode: `cd $HOME\Desktop\labz; git fetch; git checkout fix/deferred-p2-p4; git pull; cd web; npm ci; npm run build; cd ..; dotnet run --project host/Labz.Host -c Release`
2. Painéis: arraste a borda da biblioteca (esquerda), das propriedades (direita) e do painel de baixo. Eles não podem passar do mínimo nem do máximo. Dê dois cliques na borda para voltar ao tamanho padrão. Feche o LABZ, abra de novo e veja se os tamanhos foram lembrados. Encolha a janela e confira que o esquema continua visível.
3. Abra o exemplo REF-1 no cenário Noite (S1 aberta), rode o `.ac` e veja a explicação em português em vez do gráfico de ruído. Depois rode o `.ac` no cenário Dia e veja a explicação do circuito sem C nem L.
4. Rode o `.dc` no REF-1: devem aparecer só os sinais principais, e você deve conseguir marcar os outros na legenda.
5. Cancelamento: gere o esquema de 500 componentes, rode um `.op` e clique em Simular de novo no meio. O app não pode fechar sozinho, e deve aparecer "Aguardando a simulação anterior terminar…".
6. Terra: no REF-1, apague o fio entre BAT1 e o Terra (e depois o próprio Terra). Deve aparecer o aviso de que não tem terra e o cálculo deve ficar suspenso. Um projeto novo em branco não deve abrir com erro vermelho.
7. Ao abrir o app, não pode piscar um fundo claro antes do tema preto.
8. Seleção Noite/Dia: um clique é um único Ctrl+Z para voltar.
9. (Com a sua chave xAI) AI-9: peça a ideia do circuito de referência e veja se sai um esquema equivalente ao REF-1.
10. (Com a chave) Uma explicação real: os números devem vir do motor e acima de 0,5% de diferença deve aparecer "não verificado".
11. (Com a chave) Aceite uma proposta e recuse outra. Depois de aceitar, um Ctrl+Z desfaz tudo. Abra outro projeto e veja o card da proposta sumir.
12. Sem internet e também sem chave: o app deve continuar funcionando e avisar em português.
13. Grave a chave em Configurações e confira que ela não aparece nos logs, no `settings.json`, no arquivo do projeto, nem no repositório, e que o WebView2 não oferece "salvar senha". Teste também colar uma chave com espaço ou acento: deve ser recusada.
14. PRF-1 e PRF-2 (fps real) de novo, com os gráficos abertos, e SIM-2 renomeando o `ngspice.dll` para ver a mensagem em português.
15. Abra o zip gerado e confira que existem `licenses/THIRD-PARTY-NOTICES.txt` e a licença do libomp.

## Continue session

To continue in a new session, paste:

> Continue the deferred fixes on branch `fix/deferred-p2-p4` of LABZ. Read CLAUDE.md and `docs/final-fixes-progress.md` first; follow its rules, pick the first item whose status is not `done`, and keep going phase by phase. Update the progress file and the draft PR at every checkpoint.

## Checkpoint notes

### Phase 1 (P2)

- PR16-P2-crash: a halt timeout no longer frees ngspice; the run lingers, the next run waits with "Aguardando a simulação anterior terminar…" and starts once the old thread ends. `bg_halt` blocks until the background thread stops (an `.op` ignores it), so it is sent from a helper task. The app exit halts and waits up to 2 s, and never frees the library under a running thread. Tests: `NgspiceSessionTests.A_halt_timeout_never_unloads_a_running_library` (red: the test host crashed with 0xC0000005), `SimulationNgspiceTests.A_second_simulation_during_a_long_op_waits_and_only_the_newest_publishes`, web "shows the core waiting status while the previous simulation finishes".
- PR15-P2-1: ground comes only from Terra pins; a net named "0" in an older file is renamed on load and in an accepted idea. REF-1 and the test schematic use `N_GND`; the only golden change is that net id (`explain-ref1.json`, values unchanged). A new blocking check reports a source whose loop reaches the Terra only through LEDs, diodes or open switches (deleting the BAT1-Terra wire on REF-1). Tests: `GroundTests` (5, one Spice), `GroundNetsTests`, four `ValidatorTests`, web `ProblemBanner.test.tsx`.
- PR15-P2-2: a dimensionless value shows as a plain number ("0,5"), also after an edit. Test: `EditorBridgeTests.A_dimensionless_value_shows_as_a_plain_number_also_after_an_edit`.
- PR15-P2-3: `licenses/THIRD-PARTY-NOTICES.txt` with 24 npm and 5 NuGet packages; packaging fails on a missing text; `check-package` requires the file and the eight names. Tests: `check-package.test.mjs`, `notices.test.mjs`. No dependency added.
- PR17-P2-1: change proposals keep the project id and a layout-free circuit fingerprint; loading forgets pending proposals; the web drops the card on another document id. The view had no project id, so `DocumentView` gained an optional `id` (additive, `v` stays 1). The stale reason reads "o circuito foi alterado ou outro projeto foi aberto depois da pergunta." in place of the suggested "o projeto mudou desde a pergunta", which would repeat the "o projeto mudou" of the surrounding sentence. Tests: `AssistantBridgeTests.A_change_after_opening_another_project_is_stale`, `A_change_after_a_topology_edit_is_stale`, `A_change_after_moving_parts_is_still_accepted`, `CircuitFingerprintTests`, web "a new project clears the proposal card".

Checkpoint 1 local run (2026-12-08, at a068bec): all green. Web 157 tests (16 files), tools 69, .NET 756 (Spice included), package built with `licenses/THIRD-PARTY-NOTICES.txt`.

### Phase 2 (release, legal and tooling)

- PR16-P3-1: `native/ngspice/licenses/llvm-openmp-LICENSE.txt` (Apache-2.0 with LLVM Exceptions) ships in `licenses/ngspice/`; `check-package` requires it. Source code section and written offer in `native/ngspice/README.md` and the root README, with the ngspice 47 and libsndfile 1.2.2 tarball URLs (both answered 200 to a HEAD request on 2026-12-08). The Apache-2.0 terms come from the copy TypeScript ships in `web/node_modules`; the LLVM exception paragraphs were written in from the LLVM licence. Worth comparing once with https://llvm.org/LICENSE.txt. Test: `check-package.test.mjs` "the libomp licence must ship…".
- PR15-P3-8: CI checks out the PR head. `package.mjs` drops `Microsoft.Web.WebView2.*.xml`, the WinForms dll and `runtimes/win-x64/native/WebView2Loader.dll`. Checked by starting trimmed copies: only the loader next to the exe is used (without it, `DllNotFoundException`). The packaged app starts. `check-package` forbids `*.xml`, the WinForms dll and a nested loader, and checks the Labz.Host version against the folder name. Tests: three new cases in `check-package.test.mjs`.
- PR15-P3-6: CORE-7 evaluates every core project in Debug and Release. Tests: `A_release_only_UseWPF_is_caught`, `A_release_only_WebView2_package_reference_is_caught` (red with Debug only).
- PR15-P3-7: new guard rules for tool trailers, "-generated", "with help from" and the pt-BR verbs and "auxílio". Each review case has a look-alike that passes. The old guard failed 11 of the new tests. No false positive in the last 400 commits: the only hits are 6 old commits the existing rules already flagged.
- PR17-P1-1b: `.gitattributes` with `* text=auto eol=lf`, `*.cs`/`*.json` LF, binaries. `git add --renormalize .` changed nothing. A fresh clone with `core.autocrlf=true` checks out no CRLF file and passes the Assistant golden tests (39) and `AssistantBridgeTests` (24).
- PR15-P3-12: already fixed on main (no doc names a tool agent). Added the test that scans every committed Markdown file.

Checkpoint 2 local run (2026-12-08, at 675ea68): all green. Web 157 tests, tools 96, .NET 758 (Spice included), package built without `*.xml`, the WinForms dll or the nested loader.

### Phase 3 (Sérgio's UX requests)

- UX-RESIZE: every panel border (Componentes, Propriedades/Assistente, Diagnóstico/Simulação) is a shared `Splitter` (`role="separator"`, pt-BR labels, arrow keys, Home and double-click reset). Sizes are clamped so the schematic keeps at least 320×200 px, stored under `labz.layout.v1` in `localStorage` (the only UI-only state), and re-clamped when the window shrinks. The schematic refits after a resize only when the view was not zoomed or panned since the last fit. CLAUDE.md now says every panel uses the shared splitter. Tests: `layout.test.ts`, `Splitter.test.tsx` (the CSS-variable test fails on the old fixed widths). Not checked live here; it is on the regression checklist.
- UX-AC: the core decides what an `.ac` shows. A source cut off from the output (open switch; the walk never crosses the Terra), or a gain below −200 dB everywhere, gives no plot and "A fonte {nome} está desligada do circuito…". A circuit with no C or L keeps the flat plot with "O circuito não tem capacitor nem indutor…", and the axis spans at least 6 dB (10° for phase). Tests: Spice REF-1 A (PV1→N10AB) and B (PV1→N_BAT), `AcVerdictTests`, `A_flat_ac_response_gets_a_sane_axis_span_and_its_message`, web "shows the core explanation in place of an empty .ac plot"; the SIM-5 RC test is unchanged and asserts no message.
- UX-DC: series gained an optional `default` flag (additive, `v` stays 1). `DcDefaults` marks at most 6 curves per axis on a `.dc` sweep: the swept source, each battery and panel, the first LED, and the highest-power resistor with its rail. On REF-1 A swept on BAT1 that is 4 to 6 per axis, including `node.N_BAT.V`, `BAT1.I`, `PV1.I` and `node.N_LOAD.V`; every curve is still sent. The legend has a checkbox per curve, "Só os principais", "Mostrar todos", and a filter box above 8 curves; colours stay tied to each curve. The button text keeps the requested "Só os principais" wording. Tests: `DcDefaultsTests` (cap of 6, highest power rather than highest current), Spice `Dc_sweep_of_ref1_marks_four_to_six_main_curves_per_axis_and_keeps_every_curve` (red with the marking off), `.ac`/`.tran` tests assert nothing is marked, `Main_dc_curves_are_marked_default_and_the_others_leave_the_field_out`, web `legend.test.ts` and two panel tests (red with no defaults).

Checkpoint 3 local run (2026-12-08, at 640238c): all green. Web 176 tests (19 files), tools 96, .NET 773 (Spice included), package built.

### Phase 4 (editor and display)

- PR15-P3-1: `FormatNumber` and `FormatPercent` round to the significant digits first and print every whole digit below 1e15 (12345 → "12345", 999,94e12 → "999940000000000"); from 1e15 up, or below 1e-12, they switch to scientific notation like `Format`. Tests in `QuantityTests`, including the round-up edges (9,99995 → "10", 999,95e12 → "1,000E+15").
- PR15-P3-2: a closed power balance (the D12 band in `docs/engine.md`) reads "≈ 0 W"; an open one shows the leftover, such as "500 mW". Tests: `A_closed_power_balance_reads_about_zero_watts` (±3,4e-15 and 0) and `An_open_power_balance_shows_the_leftover`.
- PR15-P3-3: the nodes already had their sizes before render, so the real cause was the results dock growing after the first solve and shrinking the pane. The fit now waits for `useNodesInitialized()` and a pane with a size, and refits once the pane size has settled for 120 ms while the view is still the fitted one (`web/src/canvas/fit.ts`, `useFitDrawing`). "Ajustar" uses the same fit. Tests: `fit.test.ts`. The timing is not checked live here; it is on the regression checklist.
- PR15-P3-4: `MissingGround` only when the circuit has components. Tests: `ValidatorTests` and `GroundTests` (a blank project has no problem until a part is added).
- PR15-P3-9: problem messages name the parameter of the part in pt-BR ("A resistência de R1 (…)", "O pino 2 de R1 não está ligado.", "Valor inválido na resistência de R1: …"), with the article from a gender mark in the Circuits catalog. Autosave text says "cópias automáticas". A typed value over 200 characters (40 for a simulation setting) is refused before the schema check with "O valor é longo demais.". The UI-1 test also scans the core and host `.resx` files for English.
- PR15-P3-10: the window and the WebView2 default background come from one host `Theme` class whose hex values match `docs/design/tokens.css` (checked by a host test), so the app opens black instead of flashing `#F4F7FB`. The fallback message text and link use the light token colours so they stay readable.
- PR15-P3-11: a new additive `setScenario` command (A, B or C) sets S1 and S2 through `ApplyParams`, so one undo restores both. `documentView.scenarios` is true only for the REF-1 project id with both switches; the top bar shows Noite/Dia only then, and the core refuses `setScenario` otherwise. A REF-1 rebuilt by hand from a blank canvas gets a new project id, so it has no selector; its switches still work from Propriedades. Tests: `ScenarioTests` (one undo, no step for the current scenario, another circuit with S1 and S2, REF-1 without S2) and web `scenario.test.tsx` (red with the old "any S1 and S2" rule).
- PR17-P3-7: the assistant status now says "Chave gravada nesta conta do Windows.", like Settings. A UI-1 test scans the web, core and host catalogs for "chave salva", "guardada" or "armazenada".

Checkpoint 4 local run (2026-12-09, at 9e85f45): all green. Web 188 tests (21 files), tools 96, .NET 804 (Spice included), package built.

### Phase 5 (test hardening and the assistant)

- PR16-P3-5: the CIR-3 test reports the edit-to-result latency in the test output and only fails past a 5 s deadline; a second test with a stand-in solve of 1,5 s shows a slow solve still publishes. Red with a 1 s deadline.
- PR15-P3-5: (a) a merge of two 600-pin nets is answered as a split `stateChanged`, not a patch over the cap; (b) a new internal test seam, `SolveService.AfterSolve`, proves that a newer request cancels the token in flight and that a result for an older revision is never published; (c) the web client refuses a 70 kB command with `too_large` and never posts it. Each is red with its guard removed.
- PR16-P3-4: a fake simulator proves a newer Simular cancels the run in flight and only the newest result is published.
- PR16-P3-2: a new internal seam, `CircuitSimulator.NetlistForTests`, adds an unused diode with an unknown `.model` parameter, the only legal way found to make ngspice 47 warn without failing. The run is Done, with the pt-BR "O ngspice emitiu 1 aviso(s)." note and the `Warning` line in the log. A Spice session test checks the same at the netlist level.
- PR16-P3-3: G04 (runs in a row do not pile up plots, read through the new internal `NgspiceSession.PlotNames()`), G01 (a chatty run keeps at most 5000 log lines), I01 (a unit test of `LogInterpolate`; the `.ac` theory over 100 and 5 points per decade does not kill I01 on its own), P01 (the thinning tests use the literal 2001) and W04 (a tick with no core label stays empty).
- PR17-P3-1: tests for the ±0,5 % band edges, a negative result with or without its sign, "a" between two numbers, the HTTP token cancelled by a newer request, a 200-part reply that fits in one message, accepting a rejected proposal (stale), and the Settings key field cleared before sending.
- PR17-P3-2: the core trims a pasted key and accepts only visible ASCII (0x21 to 0x7E); a line break, accent, space or tab is refused with "A chave tem caracteres inválidos. Cole só a chave da xAI." and nothing is written.
- PR17-P3-3: a number followed by a word the parser does not know is compared as a bare number only for count words (LEDs, vezes, ramos, componentes, resistores…) and short joining words ("e", "a", "de"…); "12 kg", "12 V/h" and "12 xyz" are "não verificado".
- PR17-P3-4: the undo snapshot holds the project history, so undoing an accepted change also drops its "grok" entry, in memory and in the saved file; redo brings both back.
- PR17-P3-5: AutoLayout keeps the plain layout while it fits in 8 columns of at most 25 parts; larger circuits are packed into at most 8 columns, in the same order, with the column height that keeps the drawing closest to a square (a second band of 8 columns would only make it taller, so one is enough). Wires keep their straight or one-bend path when it stays out of every symbol; otherwise the new `DetourRouter` finds a path through the channels on the 20 px grid. 198 resistors in series or in parallel fit in 1,280 × 4,080 px; the size test allows 4,200 px (25 rows of 160 px plus the ground row) instead of the suggested 4,000. In REF-1 the PV1 + to S1 wire no longer runs through the panel and over its − pin. Routing all wires of the 500-part test schematic takes about 40 ms (open, undo, redo; it was about 1 ms), one net about 0,2 ms. Wires of different nets can still share a channel line; the router keeps vertical runs of each net on its own track where it can.
- PR17-P3-6: the key in use is masked as "••••" in the reply text, as written and as JSON-escaped, before anything reads it; an echo server test finds no trace of the key in the messages to the web, the saved project or the log.
- PR15-P3-13 (optional, done): UI-2 builds REF-1 through the bridge and matches the sample in scenarios A, B and C; CIR-2 checks a detour wire stays orthogonal and on its pins during a drag (`wirePath`); PRF-1 is a smoke test with generous budgets (generate 10 s, move 2 s, undo 10 s), not the fps gate.

Checkpoint 5 local run (2026-12-09, at c8b1492): all green. Web 193 tests (21 files), tools 96, .NET 850 (Spice included), package built (licences present, no `*.xml`). The first run at aeead2a hit a race in the CIR-3 test (the result is published just before its "done" status); c8b1492 waits for the status, and five runs of `SolveTests` in a row then passed.
