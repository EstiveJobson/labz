# Part 1 progress (R1 + R2)

Branch: `chore/r1-foundation`. Plan: `docs/restart-plan.md` (R1, R2 and §3 global rules).

## Done
- Solution skeleton: `Labz.sln`, `Directory.Build.props`, central package versions with lock files, `core/Labz.Core` (`CoreInfo`), `tests/Labz.Core.Tests`.
- Tests run on Microsoft.Testing.Platform (`global.json` `test.runner`), because the .NET 10 SDK no longer runs xUnit v3 through VSTest.

## Remaining
- R1: FND-1 to FND-8, CORE-7.
- R2: CORE-1 to CORE-6, CIR-4 (core), CIR-5, CIR-7 to CIR-11, ENG-1, ENG-2.

## Evidence so far
- `dotnet build -c Release` and `dotnet test -c Release` pass locally.

## Next step
Bridge v1 schema, fixtures and C# dispatcher (FND-3, FND-7 size cap).
