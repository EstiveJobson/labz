# ngspice in LABZ (R5)

LABZ runs ngspice 47 inside the C# core, through P/Invoke on the shared library. The web UI only asks for a simulation and draws what the core sends back (BRG-2, BRG-5).

## Where the pieces are

| Piece | Where |
| --- | --- |
| Native libraries and licences | `native/ngspice/` (see its `README.md` for sources, hashes and how to update) |
| P/Invoke session (load, run, progress, cancel, vectors, log) | `core/Labz.Spice/NgspiceSession.cs` |
| Netlist writer, LED model, settings, result mapping | `core/Labz.Modules.Circuits/Spice/` |
| Background runs, progress, cancel, plot axes and values | `core/Labz.Bridge/SimulationService.cs`, `SimulationProjector.cs` |
| Messages | `requestSimulation`, `cancelSimulation`, `simulationProgress`, `simulationResult` in `schemas/bridge.v1.json` (additive, `v: 1`) |
| Simulação screen | `web/src/simulation/` |

`Labz.Spice` knows nothing about circuits, and no project under `core/` references WPF, WinForms or WebView2 (CORE-7).

## Binaries and licences

`ngspice.dll` comes from the official `ngspice-47_dll_64.7z` release. It imports `sndfile.dll` and `samplerate.dll`, which only ship in the full `ngspice-47_64.7z` archive, and `libomp140.x86_64.dll` (OpenMP). All four are committed under `native/ngspice/x64` and copied next to the app; the package check requires them (`tools/package/check-package.mjs`).

ngspice is under the Modified BSD licence (BSD-3) with exceptions listed in its `COPYING`: parts under LGPL-2.1+ (KLU, numparam), MPL (OSDI) and a GPLv2 table code model that LABZ does not ship. libsndfile is LGPL-2.1, libsamplerate is BSD-2 and libomp140 (the LLVM OpenMP runtime) is Apache-2.0 with LLVM Exceptions. The four licence texts and the README ship in `licenses/ngspice/` of the package. The LGPL libraries are separate DLLs that can be replaced; the source code links and a written offer are in `native/ngspice/README.md` (PR16-P3-1).

## How a run works

1. The web sends `requestSimulation` with the analysis and the settings as typed text (such as `10 mV`). The core parses them with the same parser as the properties panel; a bad setting is refused with `invalid_action` in pt-BR, and nothing runs (G8).
2. The core takes a copy of the circuit, replies `simulationProgress` (`scheduled`) and runs on the thread pool. The project and its revision never change (SIM-7).
3. ngspice runs on its own thread (`bg_run`). Its `% complete` lines become `simulationProgress` (`running`), at most every 100 ms and only on whole-percent changes.
4. `cancelSimulation` sends `bg_halt`; the run stops within one second and nothing is published for it. A newer request cancels the older one.
5. The result goes out as `simulationResult`, split into parts of at most 64 KiB like `solveResult`, then `simulationProgress` with the final state.

ngspice keeps global state, so runs are serialized. The library is never unloaded while ngspice's thread runs: FreeLibrary under a running thread kills the process with an access violation (PR16-P2-crash).

- `bg_halt` blocks its caller until the run's thread ends, and an `.op` ignores it, so the halt is sent from a helper task. When a cancelled run has not ended after a second (`NgspiceSession.HaltTimeout`), the request returns cancelled and the run finishes on its own.
- The next run waits for it, with no deadline, and honours its own cancel. Meanwhile the Simulação status reads "Aguardando a simulação anterior terminar…" (a `simulationProgress` `running` with a `display` and no `fraction`).
- If ngspice calls its exit callback, the library is unloaded once its thread has stopped and loaded again on the next run.
- On app exit, a running simulation gets two seconds to halt, and the library is not unloaded.

## Netlist

`NetlistWriter` writes a deterministic netlist (no date or path, invariant numbers), checked against golden files (SIM-1, `tests/Labz.Modules.Circuits.Tests/Spice/golden/`). Node names are `n_<net>`, ground is `0`. A switch is a resistor with Ron or Roff by its state (D10). A battery or panel is a source with its internal resistance in series, so `i(v_<id>)` is the current into its + terminal, the engine's convention.

`.tran` is written as `.tran step stop 0 step uic`: the maximum step is the step typed, so `step ≤ τ/1000` is the person's choice, and the run starts at rest, with capacitors and inductors at their initial value (0 by default), as in the SIM-4 reference.

## The LED model (SIM-9)

The engine treats an LED as a fixed drop Vf (D11). ngspice needs an exponential diode, so LABZ fits one:

- A fixed source of `Vf − 0.25 V` in series with a junction that carries the rest of the drop.
- The junction has `N = 0.2`, `RS = 0`, and IS fitted so that the whole LED drops exactly Vf at If (20 mA when If is empty).

Why `N = 0.2`: SIM-6 sweeps REF-1 A down to 10 V, where each branch carries about a third of If, and the hand calculation uses the fixed drop. A diode's drop at lower current is lower by `N·Vt·ln(If/I)`; with three LEDs in series a physical white LED (N about 2 to 4) would move the load current far outside the 3% SIM-6 allows. With `N = 0.2` the shift is about 1.7%.

Why the offset source: ngspice 47 floors the saturation current near 1e-28 A (measured: a smaller IS gives the same drop), and a single junction with `N = 0.2` dropping 3 V at 20 mA would need a far smaller IS. A junction of at most 0.25 V needs about 2e-23 A, which ngspice keeps. The slope of the I–V curve is the same.

## Results

- `.op` gives node voltages and the voltage and current of every two-terminal component, under the engine's result ids (`node.<net>.V`, `<id>.V`, `<id>.I`). The values table shows ngspice's value next to the engine's for the same id; on REF-1 they agree within the 3% the LED model allows.
- `.dc` and `.tran` give one curve per node voltage and component current.
  - On a `.dc` sweep the core marks the main curves with `"default": true` (an optional, additive field of each series), at most 6 per axis: the swept source's terminal voltage and current, each battery and solar panel's, the first LED's current and anode voltage, and the current of the resistor that dissipates the most power with the voltage of the rail that feeds it. Every curve is still sent. The plot shows the marked ones first; the legend has a checkbox per curve (colours stay with the curve), "Só os principais", "Mostrar todos", and a filter box above 8 curves. The choice lasts for the session only. `.ac` and `.tran` mark nothing, so every curve is plotted (UX-DC).
- `.ac` gives gain (dB) and phase (°) of the chosen output node, and the core finds fc where the gain falls 3 dB below its maximum, with gain and phase at fc by interpolation on log f (SIM-5).
  - When the source does not reach the output (an open switch on the way; the walk never crosses the Terra) or the gain stays below −200 dB at every frequency, the run is done with no plot and the message "A fonte {nome} está desligada do circuito…". When the circuit has no capacitor or inductor, the flat plot stays with the message "O circuito não tem capacitor nem indutor…"; the first message wins when both apply. The gain axis spans at least 6 dB and the phase axis 10°, so a flat curve never zooms into numerical noise (UX-AC).
- The core writes every number shown: axis ranges, tick positions and labels (1-2-5 steps, decades on a log axis) and every value, with `QuantityFormatter`. Long runs are thinned evenly to at most 2001 rows for the plot, and to fewer when there are many curves (at most 200,000 numbers, so a sweep of the 500-component test schematic is about 4 MB instead of 40 MB). The checks and derived values use the full data.
- A failure reads "Erro na simulação: …" with the raw ngspice log (SIM-8). With no `ngspice.dll` the result says so in pt-BR, and the engine keeps solving (SIM-2).

## Plot library: uPlot

The web plots with uPlot 1.6 (MIT, no dependencies, about 50 KB, loaded in its own chunk the first time the Simulação screen draws). It draws thousands of points on a canvas without slowing the schematic, has a log axis for Bode plots, and takes tick positions and labels from callbacks, so every number on a plot is a core display string. Its legend and cursor readouts are off, and its ranges are the core's. ScottPlot does not apply: it is a .NET library, and LABZ draws in the web UI.

## Tests and CI

Tests that load ngspice carry `[Trait("Category", "Spice")]` and run in one serial collection per test project. CI on `windows-2025` runs `dotnet test` with no filter, so they run on every pull request against the committed DLLs (open decision 10).

## Notes for whoever updates ngspice

- Do not call `ngSpice_nospinit` or `ngSpice_nospiceinit` before `ngSpice_Init`: on ngspice 47 both crash the process with an access violation.
- After replacing the DLLs, run the Spice tests and the golden netlist tests, and check the IS floor again if the LED tests move.
