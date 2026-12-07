# Part 3 progress (R5: ngspice)

Branch: `feat/p3-ngspice`, PR #16. Plan: `docs/restart-plan.md` (R5 and §3 global rules). Part 2 (R3 + R4) is merged in #15; its notebook checks are still Sérgio's and are listed in that PR and `docs/regression-checklist.md`.

## Decisions for this part
- ngspice 47 (official SourceForge release). `ngspice.dll` needs `sndfile.dll`, `samplerate.dll` and `libomp140.x86_64.dll`; all four are committed under `native/ngspice/x64` with their licences (`native/ngspice/README.md`, `docs/ngspice.md`).
- Spice tests (`Category=Spice`) run in CI on `windows-2025` with no filter (open decision 10).
- LED: a fixed offset source in series with a fitted junction (N = 0.2, RS = 0, junction drop at most 0.25 V), because ngspice 47 floors IS near 1e-28 A.
- Transient: `.tran step stop 0 step uic`, starting at rest.
- Plot library: uPlot (open decision 12), loaded in its own chunk; ticks, labels and ranges come from the core.
- Plot data: at most 2001 rows and 200,000 numbers per result.

## Done (all Part 3 IDs have automated evidence; notebook items below)
1. ngspice binaries and licence notices.
2. dB and degree units; `IModuleSimulator` contract.
3. `Labz.Spice`: P/Invoke session with progress, cancel (< 1 s) and a missing-DLL result.
4. Netlist writer with golden files (SIM-1); fitted LED model (SIM-9).
5. `CircuitSimulator`: `.op`, `.dc`, `.ac`, `.tran` with the reference checks (SIM-2 to SIM-6, SIM-8).
6. Contract messages, fixtures and generated types (BRG-5).
7. Bridge: background runs, progress, cancel, split results, core tick labels.
8. CI note and the package check for the ngspice files.
9. Web: Simulação screen with uPlot. Smoke run in a browser with replies recorded from the real core: all four analyses draw.
10. Docs: `docs/ngspice.md`, README, regression checklist.

## Notebook: pending (Sérgio)
- SIM-7: cancel a long transient; the UI stays responsive and the project unchanged.
- The look of the plots (Bode, `.dc`, `.tran`).
- SIM-2 by hand: rename `ngspice.dll`.
- PRF-1 and PRF-2 repeated with the Simulação screen open.

## Next step
Review of PR #16.
