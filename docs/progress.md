# Part 2 progress (R3 + R4)

Branch: `feat/p2-mvp`. Plan: `docs/restart-plan.md` (R3, R4 and §3 global rules). Part 1 (R1 + R2) is merged in #12; its notebook checks (FND-5, FND-6, Release part of FND-7) are still Sérgio's.

## Decisions for this part
- Fonts: JetBrains Mono and Doto woff2 files plus `OFL.txt` are copied from the Fontsource npm packages (`npm pack`) into `web/src/assets/fonts/`. No runtime dependency.
- Events over 64 KiB: `stateChanged` and `solveResult` carry an optional, additive `part {index, count, revision}`. The core splits arrays so each message is at most 65,536 bytes, and the web applies the parts together.
- Packaging stays framework-dependent (.NET 10 runtime and WebView2 Runtime, no SDK).
- Order of commits: Part 1 follow-ups, then R3, then R4. They are not interleaved.

## Done
Part 1 follow-ups (one commit each):
1. Attribution guard checks author, committer, message, PR title and body; new trailer, `-assisted`, assistance and pt-BR rules. `tools/attribution-guard/check-attribution.test.mjs` (55 tests, including a temp-repo commit whose author is the Cursor Agent identity).
2. `QuantityFormatter` falls back to scientific notation with a comma outside T..p. `QuantityTests.Values_outside_the_prefix_range_use_scientific_notation_with_a_comma`, `Double_epsilon_is_scientific_with_a_comma`, `Bare_values_use_the_same_scientific_fallback`.
3. Power balance. `PowerBalanceTests` (BalanceLimit bands, forced imbalance with the pt-BR message).
4. pt-BR parameter labels in problem messages. `ParameterLabelTests`, updated `ValidatorTests` and `MappingTests`.
5. Web 64 KiB cap, shared `schemas/bridge.limits.json`. `web/src/bridge/limits.test.ts`, `BridgeContractTests.Limits_match_the_file_shared_with_the_web`.
6. CORE-7 on MSBuild-evaluated projects. `EvaluatedProjectTests` (variable from Directory.Build.props, imported .props, Directory.Build.props package, Directory.Build.targets framework reference, project reference through a variable).
7. `node --test "tools/**/*.test.mjs"` in README and CI.
8. "64 KiB" text; the non-finite error echoes the whole input. `QuantityTests.Non_finite_message_echoes_the_input_with_sign_and_unit`.
9. Design docs: Problems mockup split into "com terra" and "sem terra", "canvas" removed from pt-BR mockup text, fonts location in the design README.

R3, core and host (in order):
10. Contract additions, additive and still `v: 1`: editor, file, solve, autosave and diagnostics commands; `stateChanged`, `statePatch`, `solveResult`, `solveStatus`, `diagnosticsSummary`; later `requestState` for a reload. `moveComponent` has an optional `dragging` flag so one drag is one undo step. BRG-1: `BridgeContractTests.Every_message_type_has_an_invalid_fixture` and the fixture theories.
11. Geometry (`Labz.Modules.Circuits/Drawing`): pin 1 is the layout point, 80 px bodies, clockwise rotation, 20 px snap, MST wires with one bend. `GeometryTests`, `WireRouterTests`.
12. `CircuitEditor` with snapshot undo (100 steps). CIR-1: `CircuitEditorTests.All_ten_types_are_placed_configured_saved_and_reloaded`. CIR-2: `Undo_and_redo_cover_every_edit_for_more_than_fifty_steps`, `A_whole_drag_is_one_undo_step`.
13. Bridge session, projector, patches, splitter, test schematic. BRG-3 (core): `EditorBridgeTests.An_invalid_edit_is_refused_in_ptbr_and_the_state_stays`. BRG-4: `A_move_on_500_components_is_a_small_patch_never_the_full_state`.
14. Background solve. CIR-3: `SolveTests.An_edit_on_ref1_publishes_new_results_within_a_second`. CORE-8: `A_slow_solve_does_not_block_and_is_cancelled_within_a_second`. CIR-6 to CIR-11 (core): `Every_shown_value_is_the_engine_display_for_its_result_id`.
15. Open, save and autosave. CORE-4: `ProjectFilesTests.Save_new_and_reopen_restore_the_same_schematic`. CORE-5: `A_bad_file_is_refused_in_ptbr_and_the_project_stays`. CORE-9: `The_autosave_interval_is_saved_and_shown`, `An_interval_outside_1_to_60_minutes_is_refused`, `An_unsaved_project_keeps_its_last_20_snapshots`.
16. Host: WPF dialogs, event pump, autosave timer. `HostWiringTests`.

R3, web (steps 17–20):
17. Core diagnostics summary (`DiagnosticsTests`). Web client for every command and event; editor store with parts and patches (`store.test.ts`, `client.test.ts`).
18. React Flow 13 schematic: identity and `measured` kept during drags, drag reverts to the core state (BRG-3), `onlyRenderVisibleElements` on (`nodes.test.ts`, `moveSender.test.ts`, `flowProps.test.ts`).
19. Results, problems, notes and properties panels. BRG-2: `brg2.test.tsx`. UI-1: `ui1.test.ts`.
20. Diagnóstico menu (latency, frame times, 500-component schematic); `docs/decisions/r3-performance.md` with "notebook: pending".
- Smoke run of the Release host: REF-1 opens and matches scenario A (R1 19,87 mA, LEDs 59,6 mW, autonomia 2,936 dias); a value edit updates results; an invalid value shows the pt-BR error; scenario C applies; the 500-component schematic loads and solves; auto-fit works.

## Remaining (acceptance IDs)
- R3: the web side of CIR-1 to CIR-4, CIR-6 to CIR-11, CORE-4, CORE-5, BRG-2, BRG-3 (canvas returns to the last core state), UI-1, and the identity and `onlyRenderVisibleElements` web tests. Notebook: PRF-1, PRF-2, UI-2, the visual part of CIR-2.
- R4: PKG-1, PKG-2, PKG-3, MVP-3. Notebook: MVP-1, MVP-2, the notebook part of PKG-1.

## Evidence so far
- Local, after the follow-ups: web `check:generated`, lint, typecheck, Vitest (30 tests), build; tool tests (55); `dotnet build -c Release` with no warnings; `dotnet test -c Release` (296 tests).
- Local, after step 20: web lint, typecheck, Vitest (102 tests), build.
- Local, after step 16: web `check:generated`, lint, typecheck, Vitest (55 tests); tool tests (55); `dotnet build -c Release` with no warnings; `dotnet test -c Release` (all green).

## Next step
R3 step 21: README (layout, how to run, the Diagnóstico menu). Then R4 (steps 22–26): log file with the PKG-2 scan, crash screens and emergency snapshot (PKG-3), Ctrl+S/Z/Y and version (drop the Ctrl+O/N hint), publish + zip + CI artifact (PKG-1), README user guide, regression checklist, MVP-3, final progress. Keep the PR a draft until then.
