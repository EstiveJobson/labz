using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Energy;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Results;

namespace Labz.Bridge;

/// <summary>
/// Turns a calculation into the <c>solveResult</c> the web shows. Every value is the engine's own
/// <see cref="EngineResult.Display"/> with its result id, so the table, the cards and the balance
/// match the engine exactly (CIR-6 to CIR-11). The rating use is the engine's ratio as a percentage.
/// </summary>
public static class SolveProjector
{
    public const string StatusOk = "ok";
    public const string StatusBlocked = "blocked";
    public const string StatusFailed = "failed";

    /// <summary>A result for a circuit with blocking problems: nothing to show, the problems panel explains.</summary>
    public static SolveResultPayload Blocked(long revision) =>
        new(revision, null, StatusBlocked, [], [], [], null, [], []);

    public static SolveResultPayload Project(long revision, CircuitModel model, ModuleCalculation calculation)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(calculation);
        var store = calculation.Results;
        var notes = calculation.Problems.Select(problem => new NoteView(problem.Code, problem.Message, problem.ComponentIds)).ToList();
        var ledsOff = calculation.Problems.Where(problem => problem.Code == ProblemCodes.LedOff).SelectMany(problem => problem.ComponentIds).ToList();
        if (!calculation.Succeeded)
        {
            return new SolveResultPayload(revision, null, StatusFailed, [], [], [], null, notes, ledsOff);
        }

        var rows = model.Components
            .Where(component => component.Pins.Count == 2)
            .Select(component => Row(store, component))
            .ToList();
        var nodes = model.Nets
            .Where(net => store.Contains(CircuitResults.NodeVoltageId(net.Id)))
            .Select(net => new NodeResultView(net.Id, View(store.Get(CircuitResults.NodeVoltageId(net.Id)))))
            .ToList();
        var batteries = model.Components.Where(component => component.Type == ComponentLibrary.Battery).ToList();
        var cards = batteries.SelectMany(battery => Cards(store, model, battery.Id, batteries.Count > 1)).ToList();

        BalanceView? balance = null;
        if (store.TryGet(CircuitResults.BalancePower, out var sum))
        {
            // PR15-P3-2: a closed balance is within D12's band, max(1e-9 W, 1e-12·Σ|P|, 1 pA·Σ|V|), which
            // CircuitResults checks. What is left there is solver noise (3,4E-15 W), so it reads "≈ 0 W".
            // An open balance shows the leftover the engine found.
            var closed = !calculation.Problems.Any(problem => problem.Code == ProblemCodes.PowerBalance);
            balance = new BalanceView(closed, closed ? Strings.BalanceClosed : Strings.BalanceOpen, closed ? Strings.BalanceNearZero : sum!.Display, sum!.ResultId);
        }

        return new SolveResultPayload(revision, null, StatusOk, rows, nodes, cards, balance, notes, ledsOff);
    }

    private static ResultRowView Row(ResultStore store, Component component)
    {
        RatingView? rating = null;
        if (store.TryGet(component.Id + ".rating", out var ratio)
            && store.TryGet(CircuitResults.ParameterId(component.Id, "powerRating"), out var nominal))
        {
            var status = PowerRating.Classify(ratio!.Value);
            rating = new RatingView(
                status switch
                {
                    RatingStatus.Exceeded => "exceeded",
                    RatingStatus.Warning => "warning",
                    _ => "ok",
                },
                PowerRating.Label(status),
                new QuantityView(ratio.ResultId, QuantityFormatter.FormatPercent(ratio.Value)),
                View(nominal!));
        }

        return new ResultRowView(
            component.Id,
            Optional(store, component.Id + ".V"),
            Optional(store, component.Id + ".I"),
            Optional(store, component.Id + ".P"),
            rating);
    }

    private static IEnumerable<EnergyCardView> Cards(ResultStore store, CircuitModel model, string battery, bool several)
    {
        string Label(string text) => several ? Strings.CardLabelFor(text, battery) : text;
        EnergyCardView Shows(string kind, string label, EngineResult result, string hint) =>
            new($"{battery}.{kind}", Label(label), result.Display, hint, true, result.ResultId);
        EnergyCardView Missing(string kind, string label, string hint) =>
            new($"{battery}.{kind}", Label(label), Strings.CardNotApplicable, hint, false, null);
        EngineResult? Find(string id) => store.TryGet(id, out var result) ? result : null;

        var energy = battery + ".energy.";
        var discharging = store.Contains(battery + ".discharge.I");
        var charging = store.Contains(energy + "recharge_h");
        var usableAh = Find(energy + "usable_Ah")!.Display;
        var usableWh = Find(energy + "usable_Wh")!.Display;
        var loadHours = Find(CircuitEnergy.UsageId(UsageSettings.LoadTarget));
        var panel = model.Components.Where(component => component.Type == ComponentLibrary.SolarPanel && model.Usage.PeakSunHours.ContainsKey(component.Id)).ToList();
        var sunHours = panel.Count == 1 ? Find(CircuitEnergy.UsageId(panel[0].Id)) : null;
        var idle = Strings.HintIdle(battery);

        // Energy per day: drawn by the load while discharging, stored from the panel while charging.
        if (discharging && Find(energy + "Wh_day") is { } perDay)
        {
            yield return Shows("energyPerDay", Strings.CardEnergyPerDay, perDay, Strings.HintLoadHours(battery, loadHours!.Display));
        }
        else if (charging && Find(energy + "charge_Wh_day") is { } stored)
        {
            yield return Shows("energyPerDay", Strings.CardChargePerDay, stored, Strings.HintSunHours(panel[0].Id, sunHours!.Display));
        }
        else
        {
            yield return Missing("energyPerDay", charging ? Strings.CardChargePerDay : Strings.CardEnergyPerDay, discharging ? Strings.HintNeedLoadHours : charging ? Strings.HintNeedSunHours : idle);
        }

        yield return Find(energy + "autonomy_d") is { } autonomy
            ? Shows("autonomy", Strings.CardAutonomy, autonomy, Strings.HintUsable(usableWh))
            : Missing("autonomy", Strings.CardAutonomy, discharging ? Strings.HintNeedLoadHours : charging ? Strings.HintNoDischarge : idle);

        yield return Find(energy + "runtime_h") is { } runtime
            ? Shows("runtime", Strings.CardRuntime, runtime, Strings.HintUsable(usableAh))
            : Missing("runtime", Strings.CardRuntime, charging ? Strings.HintNoDischarge : idle);

        yield return charging && Find(battery + ".I") is { } current
            ? Shows("chargeCurrent", Strings.CardChargeCurrent, current, Strings.HintInto(battery))
            : Missing("chargeCurrent", Strings.CardChargeCurrent, discharging ? Strings.HintNoCharge : idle);

        yield return Find(energy + "recharge_h") is { } recharge
            ? Shows("recharge", Strings.CardRecharge, recharge, Strings.HintUntilUsable(usableAh))
            : Missing("recharge", Strings.CardRecharge, discharging ? Strings.HintNoCharge : idle);
    }

    private static QuantityView? Optional(ResultStore store, string id) =>
        store.TryGet(id, out var result) ? View(result!) : null;

    private static QuantityView View(EngineResult result) => new(result.ResultId, result.Display);
}
