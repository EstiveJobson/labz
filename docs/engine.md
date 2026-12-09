# Engine notes (R2)

The engine is plain C# under `core/`. It has no UI, WPF or WebView2 reference (CORE-7). This note records how it is organized and the decisions R2 made that the old spec left open.

## Projects

- `core/Labz.Core`: units (`Units/`), the formula registry and result store (`Engine/`), the project file (`Project/`) and the module contract (`Modules/IModule.cs`).
- `core/Labz.Modules.Circuits`: the v0 component library, the circuit model, the project mapper, the validator, the DC solver, results, and power rating and energy.

## Units

`Quantity` is an SI value with a `Dimension` (SI base-unit exponents plus a per-day exponent, so Wh/dia is not Wh). The parser accepts prefixes f to T (D1), a decimal comma or point, and RKM codes such as `4K7` for resistance, capacitance and inductance. The formatter prints 4 significant digits with a decimal comma, for example `19,87 mA`. Output does not depend on the machine's culture.

## Formula registry and results (CORE-6)

Every number the engine produces is an `EngineResult`: result id, value, unit, formula id and input ids. `ResultStore.FindUntraced` lists any result whose formula is not registered or whose input is not itself a result; the tests assert it is empty for every calculation.

Formula kinds:

- `Expression`: a pure function with typed ports, such as `ohm.P=VI`, `power.rating` or `energy.runtime_h`.
- `Solver`: `mna.dc`, the DC solver.
- `Input`: `input.param` for a value the user entered, and `input.constant` for an engine constant.
- `Sum`: `power.load` and `power.balance`, the sum of their inputs.

Circuits result ids:

| Id | Meaning | Formula |
|---|---|---|
| `{component}.{parameter}` | A parameter, in its library unit (for example `BAT1.capacity` in Ah) | `input.param` |
| `node.{net}.V` | Net voltage to ground; only for nets with a DC path to ground | `mna.dc` |
| `{component}.V` | Voltage, first pin minus second pin (1/2, +/−, A/K); left out when undetermined | `mna.dc` |
| `{component}.I` | Current into the first pin | `mna.dc` |
| `{component}.P` | V·I; positive means absorbing | `ohm.P=VI` |
| `{source}.emf.P`, `{battery}.Rint.P`, `{panel}.Rs.P` | EMF power and series loss of a battery or panel | `ohm.P=VI`, `ohm.P=I2R` |
| `load.P` | Power absorbed by every component that is not a source | `power.load` |
| `balance.P` | Sum of every component power (CIR-11) | `power.balance` |
| `{resistor}.rating` | P over the power rating (CIR-7) | `power.rating` |
| `usage.{target}.hoursPerDay`, `engine.chargeEfficiency` | LOAD hours, panel peak-sun hours (D9), and 1.0 (D8) | `input.param`, `input.constant` |
| `{battery}.energy.*`, `{battery}.discharge.*` | Usable Ah and Wh, Wh/dia, runtime, autonomy, recharge time, charge per day | `energy.*`, `battery.discharge_*` |

Results are never written to the project file.

## DC solver

Modified nodal analysis with a dense LU solve:

- Switches are ideal (D10): closed is a 0 V source, open is nothing. Ron and Roff are kept for the SPICE path.
- Inductors are 0 V sources and capacitors are open.
- Batteries and panels are an EMF behind their series resistance (Thevenin).
- Diodes follow the Shockley equation (D11), solved with Newton's method, SPICE-style junction limiting (pnjlim) and a 1 pS conductance across the junction. The thermal voltage is kT/q at 27 °C. BV is kept for the SPICE path; the engine does not model breakdown.
- LEDs use a fixed forward drop while they conduct (D11).

Nodes that have no DC path to ground (behind a capacitor, an open switch or an LED that is off) form islands. Each island is solved against a local reference, so the matrix never becomes singular. The voltage of such a node to ground is undetermined: the engine leaves out `node.{net}.V` and `{component}.V` for those, reports a non-blocking `undetermined_node` note, and gives zero current and power to components between islands. Currents inside an island, such as a battery loop behind a capacitor, are still exact.

The power balance is checked inside the engine with the three-term band of D12, max(1e-9 W, 1e-12·Σ|P|, 1 pA·Σ|V|). The tests assert the plan's stricter |ΣP| ≤ 1e-9 W on every solved fixture, which satisfies both. The Resultados panel reads "Balanço de potência fecha" with "≈ 0 W" when the sum is inside that band: what is left there is solver noise, such as 3,4E-15 W. An open balance is a blocking problem whose note names the leftover (PR15-P3-2).

## ENG-1: LEDs that do not conduct

The old spec says the REF-1 load is equivalent to a 9 V drop "valid while each LED is conducting" and defines nothing outside that. The decision for R2:

1. Every LED starts on, as a source of Vf.
2. After a solve, every LED that is on and carries 1 nA or less turns off in the same pass.
3. When no LED turns off, an LED that is off turns back on only if both its pins are in one DC island and V_AK exceeds Vf.
4. When no LED changes, the solution stands. A state that repeats stops the solve with a pt-BR convergence error.
5. An LED that is off is open (zero current). It is reported with the non-blocking note "O LED {id} não conduz (polarização reversa ou tensão abaixo de Vf) e foi tratado como aberto."

Two cases need more than that and are handled before or during the loop:

- An LED that would close a loop of ideal elements (closed switches, inductors, ideal sources, LEDs already on) starts off. That covers an LED bridged by a closed switch and the second of two anti-parallel LEDs.
- An LED that turns on across a loop of LEDs that are on (for example a 2 V LED in parallel with a 3 V one) takes over, and those LEDs turn off.

Limits: the fixed drop does not model the LED's exponential curve, its series resistance or reverse breakdown. Near Vf the engine and ngspice will differ; old SPEC §9.6 allows 3% there for the SPICE comparison. An LED straight across a source with no resistor is rejected by the validator instead of being solved.

Tests: `SolverTests` (reversed LED, three LEDs at 5 V, parallel LEDs, anti-parallel LEDs, LED bridged by a switch) and `Ref1Tests.Scenario_B_day_charge_only`, where S2 is open and all thirty load LEDs are off.

## Validator (CIR-4)

Before solving, `CircuitValidator` reports, each with a pt-BR message and the components to highlight:

- unconnected pins;
- a missing ground: ground comes only from a Terra (GND) component. A net id never makes a ground on its own; a net with the id `0` from an older file or a circuit proposal is renamed to a fresh `N{n}` id on load (PR15-P2-1);
- parts with no path to ground through any component;
- sources whose network reaches the Terra only through LEDs, diodes or open switches, so no current can return (for example REF-1 after the wire from BAT1.- to the Terra is deleted). The network is joined through resistors, closed switches, inductors, capacitors and sources, so a source loop behind a capacitor still solves as an island;
- a source shorted by closed switches or inductors;
- loops of ideal sources and conductors;
- an LED with no series resistor across a source;
- values out of range, including 1 mΩ ≤ R ≤ 1 TΩ (old SPEC §7.4 item 9) and a usable depth of discharge above 0 and at most 1.

All of these are blocking.

## Energy and rating

- Rating (CIR-7): under 50% of the rating is OK, 50% to 100% is "atenção", over 100% is "excede a potência". The last two also add a non-blocking note.
- When the battery discharges (current into + below −1 nA), Wh/dia is the EMF power times the LOAD hours (CIR-8). Runtime is usable Ah over the discharge current, and autonomy is usable Wh at the nominal voltage over Wh/dia (CIR-9).
- When it charges, the recharge time is usable Ah over the charge current and the charge efficiency (CIR-10). The charge per day uses the power stored in the EMF and the peak-sun hours of the panel. That result is left out when there is not exactly one panel with peak-sun hours.

## pt-BR text

User-facing text of the core lives in C# `.resx` files: `Labz.Core` (units, project file), `Labz.Bridge` (contract errors) and `Labz.Modules.Circuits` (mapper, validator, solver, rating). Number formatting is also C#. The web catalog `web/src/i18n/pt-BR.ts` covers UI chrome only.

## Project document

The plan sketched the project envelope with `modules` kept as a raw JSON object. R2 types the whole document instead (`ProjectDocument` in `Labz.Core`), validated by `schemas/project.v0.json`. There is one module in v0, and a typed document keeps the mapper and the round trip (CORE-4) simple. When a second module lands, its section can join `ProjectModules`.
