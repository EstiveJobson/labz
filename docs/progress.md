# Part 3 progress (R5: ngspice)

Branch: `feat/p3-ngspice`. Plan: `docs/restart-plan.md` (R5 and §3 global rules). Part 2 (R3 + R4) is merged in #15; its notebook checks are still Sérgio's and are listed in that PR and `docs/regression-checklist.md`.

## Decisions for this part
- ngspice 47 (official SourceForge release). `ngspice.dll` needs `sndfile.dll`, `samplerate.dll` and `libomp140.x86_64.dll`; all four are committed under `native/ngspice/x64` with their licences (`native/ngspice/README.md`).
- Spice tests (`Category=Spice`) run in CI on `windows-2025` (open decision 10).

## Done
1. ngspice binaries and licence notices.

## Remaining (acceptance IDs)
SIM-1 to SIM-9, BRG-5.

## Next step
Units (dB, degree), the fitted LED model and the netlist writer with golden files.
