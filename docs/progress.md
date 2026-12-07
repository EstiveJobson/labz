# Part 3 progress (R5: ngspice)

Branch: `feat/p3-ngspice`. Plan: `docs/restart-plan.md` (R5 and §3 global rules). Part 2 (R3 + R4) is merged in #15; its notebook checks are still Sérgio's and are listed in that PR and `docs/regression-checklist.md`.

## Decisions for this part
- ngspice 47 (official SourceForge release). `ngspice.dll` needs `sndfile.dll`, `samplerate.dll` and `libomp140.x86_64.dll`; all four are committed under `native/ngspice/x64` with their licences (`native/ngspice/README.md`).
- Spice tests (`Category=Spice`) run in CI on `windows-2025` with no filter (open decision 10). Confirmed: CI runs all 548 .NET tests, Spice included.
- LED: a fixed offset source in series with a fitted junction (N = 0.2, RS = 0, junction drop at most 0.25 V), because ngspice 47 floors IS near 1e-28 A.
- Transient: `.tran step stop 0 step uic`, capacitors and inductors start at their initial value (default 0).
- Plot library for the web: uPlot (open decision 12).

## Done
1. ngspice binaries and licence notices.
2. dB and degree units; `IModuleSimulator` contract.
3. `Labz.Spice`: P/Invoke session with progress, cancel (< 1 s) and a missing-DLL result.
4. Netlist writer with golden files (SIM-1); fitted LED model (SIM-9).
5. `CircuitSimulator`: `.op`, `.dc`, `.ac`, `.tran` with the reference checks (SIM-2 core, SIM-3 to SIM-6, SIM-8 core).
6. Contract: `requestSimulation`, `cancelSimulation`, `simulationProgress`, `simulationResult` (additive, `v: 1`), fixtures, generated types.
7. Bridge: `SimulationService` and `SimulationProjector` (background run, progress, cancel, split results, core tick labels), tests with and without the DLL.
8. CI note and the package check for the ngspice files.

## Remaining
- Web: uPlot and the Simulação screen (SIM-5/SIM-6 plots, SIM-8 banner and log, BRG-5 web part).
- Docs: `docs/ngspice.md`, README, regression checklist.
- Notebook: SIM-7 feel, the look of the plots, PRF-1 and PRF-2 with the plots open.

## Next step
Add uPlot and `web/src/simulation/` (panel, plot wrapper, plot options), the TopBar switch, client and store handling.
