# Part 1 progress (R1 + R2)

Branch: `chore/r1-foundation`. PR: https://github.com/EstiveJobson/labz/pull/12. Plan: `docs/restart-plan.md` (R1, R2 and §3 global rules).

## Done (R1, foundation)
- Solution skeleton: `Labz.sln`, `Directory.Build.props`, central package versions with lock files, `core/Labz.Core`.
- Tests use xUnit v3 on Microsoft.Testing.Platform (`global.json` `test.runner`), because the .NET 10 SDK no longer runs it through VSTest.
- Contract: `schemas/bridge.v1.json` (ping, pong, error), fixtures with `invalid/expected.json`, `core/Labz.Bridge` reader and dispatcher (FND-3, FND-7 size cap).
- Web: Vite + React + TypeScript in `web/`, generated types in `schemas/generated/`, `check:generated` (FND-4).
- Host: `host/Labz.Host` WPF + WebView2, virtual host `labz.example`, hardening, pt-BR screens (FND-5, FND-6, FND-7).
- CORE-7 architecture test with negative tests; it now also covers `Labz.Modules.Circuits`.
- CI (`ci.yml`, `attribution.yml`), attribution guard in `tools/attribution-guard`, PR template (FND-1, FND-8).
- README line 17 fixed, layout and build steps (FND-2). CLAUDE.md says WPF and "One part per PR, reviewable commit by commit".

## Done (R2, core engine)
- Units (CORE-1 to CORE-3): `core/Labz.Core/Units`, tests in `tests/Labz.Core.Tests/Units/QuantityTests.cs`.
- Formula registry, result store with `FindUntraced`, dense LU solver (CORE-6 groundwork): `core/Labz.Core/Engine`.
- Project file 0.1 with schema, strict load, numeric version check and 0.0 migration (CORE-4 file level, CORE-5): `core/Labz.Core/Project`.
- Circuits module `core/Labz.Modules.Circuits`:
  - component library, model and project mapper; the REF-1 model round-trips (CORE-4);
  - validator (CIR-4);
  - MNA DC solver with islands, diodes and the ENG-1 LED rule (CIR-5, CIR-11, ENG-1);
  - power rating and energy (CIR-7 to CIR-10).
- Docs: `docs/engine.md` (result ids, solver, ENG-1 decision and limits, pt-BR split, typed project document) and `docs/reference/ref-1.md` (old SPEC §9.1–9.4 and §9.6, quoted unchanged).
- Fixed a CI failure: lock files of projects that reference `Labz.Core` were stale after it gained JsonSchema.Net.

## Remaining
- Notebook checks (manual, on Sérgio's Windows notebook): FND-5, FND-6 and the Release part of FND-7.

## Evidence
- Local: web check:generated, lint, typecheck, Vitest (23 tests), build; `node --test tools/` (21 tests); `dotnet build -c Release` with no warnings; `dotnet test -c Release` (228 tests); locked restore passes.
- Local smoke run of the Release host: the page showed "Núcleo conectado", core 0.1.0, contract 1. A malformed message and a 70,000-byte message each came back as a pt-BR `error` event, and `location.href` to another site stayed on `https://labz.example/index.html`. This was read through a local debugging port, not by hand, so the notebook checks still apply.
- The PR body lists every acceptance ID with its test or CI run.

## Next step
Run the notebook checks listed in the PR. Then Part 2 (R3) starts on its own branch, per `docs/restart-plan.md`.
