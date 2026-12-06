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

## Remaining (acceptance IDs)
- R3: CIR-1, CIR-2, CIR-3, CIR-4 (UI), CIR-6 to CIR-11 (UI), CORE-4, CORE-5, CORE-8, CORE-9, BRG-1 to BRG-4, UI-1. Notebook: PRF-1, PRF-2, UI-2, the visual part of CIR-2.
- R4: PKG-1, PKG-2, PKG-3, MVP-3. Notebook: MVP-1, MVP-2, the notebook part of PKG-1.

## Evidence so far
- Local, after the follow-ups: web `check:generated`, lint, typecheck, Vitest (30 tests), build; tool tests (55); `dotnet build -c Release` with no warnings; `dotnet test -c Release` (296 tests).

## Next step
R3 step 10 of the plan: the contract additions (schema, fixtures, `expected.json`, generated types, `BridgeContract` lists and C# rejection tests), then geometry (`Labz.Modules.Circuits/Drawing`).
