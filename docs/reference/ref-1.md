# REF-1 reference values

This file quotes old SPEC §9.1–9.4 and §9.6 unchanged, from `SPEC.md` on `archive/v0-main` (commit 248615d). The engine tests in `tests/Labz.Modules.Circuits.Tests` (`Ref1Tests`, `EnergyTests`) check every bold value below. They follow ENG-2: no value or tolerance here may be changed or loosened.

The sample project is `samples/REF-1-solar-led/project.labz.json`. The tests set S1 and S2 per scenario.

The printed values are rounded, so the tests compare the engine with the hand calculation at 1e-6 relative error, and separately check that the hand calculation, rounded to the printed decimals, equals the printed value.

---

## 9. Reference project REF-1: solar panel → 12 V battery → LED strip

> **All values below are EXAMPLE VALUES chosen for the test**, not real part specs. They are used to prove that the engine calculates correctly.

### 9.1 Circuit and values
- **PV1 solar panel (v0 Thevenin model):** Voc = 18.0 V, Rs = 5.0 Ω, for a "20 W class" panel. This gives Isc = 3.6 A.
- **BAT1 battery:** 12.0 V nominal EMF, Rint = 0.10 Ω, 7.0 Ah, usable DoD = 50% (lead-acid style).
- **LED strip:** 10 parallel branches. Each branch has 3 white LEDs in series (Vf = 3.0 V at 20 mA each, fixed-drop model in hand calcs) and a current-limiting resistor R = 150 Ω rated 0.25 W.
- **S1** connects the panel ("dia"), and **S2** switches the load on.
- **Usage:** LEDs on 6 h/day, and 5 peak-sun hours/day.
  - *Decision D9:* peak-sun hours are stored as a `usageProfiles` entry with `target` = panel id (`PV1`).
- Charge efficiency is 1.0 for this test (a parameter, default 1.0 in v0).
  - *Decision D8:* in v0 charge efficiency is fixed at 1.0 and is not in the project JSON; it becomes a parameter in a future version.

```
 PV1(18V)──Rs 5Ω──S1──┬── N_BAT ──S2──┬──[150Ω]──▶|▶|▶|── 0   (×10 branches)
                      │               └── ... 
                 BAT1 (12V + 0.1Ω)
                      │
                      0 (GND)
```
The load is equivalent to a 9.0 V drop in series with 150/10 = **15 Ω**, valid while each LED is conducting.

### 9.2 Scenario A: night (S1 open, S2 closed), battery → LEDs
- Total current: I = (12.0 − 9.0) / (15 + 0.1) = 3 / 15.1 = **0.198675 A**
- Battery terminal voltage: Vt = 12.0 − 0.1 × 0.198675 = **11.980132 V**
- Per-branch current: Ib = 0.0198675 A (**19.87 mA**)
- Resistor power: P_R = Ib² × 150 = **0.059208 W**. That is 23.7% of the 0.25 W rating → **OK** (the warning threshold is 50% of rating, and the error threshold is 100%).
- LED power per branch: 3 × 3.0 × Ib = **0.178808 W**
- Load power: P_load = Vt × I = **2.380159 W**
- Battery internal loss: I² × 0.1 = **0.003947 W**
- Power drawn from the battery EMF: 12.0 × I = **2.384106 W**. Check: 2.380159 + 0.003947 = 2.384106 ✓
- Energy per day: 2.384106 W × 6 h = **14.3046 Wh/day**
- Usable capacity: 7.0 Ah × 0.5 = 3.5 Ah, or 42.0 Wh at 12 V
- Runtime (continuous): 3.5 Ah / 0.198675 A = **17.617 h**
- Autonomy: 42.0 / 14.3046 = **2.936 days**

### 9.3 Scenario B: day, charge only (S1 closed, S2 open)
- Charge current: Ich = (18.0 − 12.0) / (5.0 + 0.1) = 6 / 5.1 = **1.176471 A**
- Battery terminal voltage: Vt = 12.0 + 0.1 × 1.176471 = **12.117647 V**
- Panel output power at the terminals: Vt × Ich = **14.256055 W**
- Power stored (into the EMF): 12.0 × Ich = **14.117647 W**
- Panel internal (Rs) loss: Ich² × 5 = **6.920415 W**
- Source total: 18 × Ich = **21.176471 W**. Check: 14.256055 + 6.920415 = 21.176470 ✓
- Charge energy per day: 14.117647 W × 5 h = **70.588 Wh/day**
- Time to recharge the usable 3.5 Ah: 3.5 / 1.176471 = **2.975 h**

### 9.4 Scenario C: day, charging with the load on (S1 and S2 closed): nodal/MNA test
The node equation at N_BAT (V) is:
(18 − V)/5 + (12 − V)/0.1 = (V − 9)/15

Multiplying by 15: 54 − 3V + 1800 − 150V = V − 9, so 1863 = 154 V.
- Node voltage: V = 1863/154 = **12.097403 V**
- Panel current: (18 − V)/5 = **1.180519 A**
- Load current: (V − 9)/15 = **0.206494 A**, which is **20.65 mA** per branch
- Battery charge current: (V − 12)/0.1 = **0.974026 A**. KCL check: 1.180519 = 0.206494 + 0.974026 ✓
- Resistor power per branch: 0.0206494² × 150 = **0.063959 W** → OK
- Power balance:
  - panel EMF: 18 × 1.180519 = **21.249351 W**;
  - Rs loss: **6.968131 W**;
  - load: V × 0.206494 = **2.498035 W**;
  - stored: 12 × 0.974026 = **11.688312 W**;
  - Rint loss: **0.094873 W**.
  The parts sum to 21.249351 W ✓


### 9.6 Tolerances
- **Engine (formula/MNA, fixed-drop LED model) vs hand calc:** relative error ≤ 1e-6.
- **ngspice vs hand calc:**
  - linear-only quantities (RC, sources and resistors, Scenario B): ≤ 0.5%;
  - quantities involving the LED diode model (Scenarios A and C): ≤ 3%, because ngspice uses the fitted exponential LED model instead of the fixed drop;
  - the transient time step must be ≤ τ/1000.
