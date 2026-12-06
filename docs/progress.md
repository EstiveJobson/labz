# Part 1 progress (R1 + R2)

Branch: `chore/r1-foundation`. Draft PR: https://github.com/EstiveJobson/labz/pull/12. Plan: `docs/restart-plan.md` (R1, R2 and §3 global rules).

## Done (R1, foundation)
- Solution skeleton: `Labz.sln`, `Directory.Build.props`, central package versions with lock files, `core/Labz.Core`.
- Tests use xUnit v3 on Microsoft.Testing.Platform (`global.json` `test.runner`), because the .NET 10 SDK no longer runs it through VSTest.
- Contract: `schemas/bridge.v1.json` (ping, pong, error), fixtures with `invalid/expected.json`, `core/Labz.Bridge` reader and dispatcher (FND-3, FND-7 size cap).
- Web: Vite + React + TypeScript in `web/`, generated types in `schemas/generated/`, `check:generated` (FND-4).
- Host: `host/Labz.Host` WPF + WebView2, virtual host `labz.example`, hardening, pt-BR screens (FND-5, FND-6, FND-7).
- CORE-7 architecture test with negative tests.
- CI (`ci.yml`, `attribution.yml`), attribution guard in `tools/attribution-guard`, PR template (FND-1, FND-8).
- README line 17 fixed, layout and build steps (FND-2). CLAUDE.md says WPF and "One part per PR, reviewable commit by commit".

## Remaining
- R1: confirm CI green on the PR (FND-1, FND-8); notebook checks FND-5, FND-6 and the Release part of FND-7.
- R2: CORE-1 to CORE-6, CIR-4 (core), CIR-5, CIR-7 to CIR-11, ENG-1, ENG-2.

## Evidence so far
- Local: web check:generated, lint, typecheck, Vitest (23 tests), build; `node --test tools/` (21 tests); `dotnet build -c Release`; `dotnet test -c Release` (84 tests).
- Local smoke run of the Release host: the page showed "Núcleo conectado", core 0.1.0, contract 1. A malformed message and a 70,000-byte message each came back as a pt-BR `error` event, and `location.href` to another site stayed on `https://labz.example/index.html`. This was read through a local debugging port, not by hand, so the notebook checks still apply.

## Next step
R2: units (CORE-1 to CORE-3) in `core/Labz.Core/Units`.
