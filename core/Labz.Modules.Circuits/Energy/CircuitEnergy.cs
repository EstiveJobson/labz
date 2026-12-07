using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Results;

namespace Labz.Modules.Circuits.Energy;

/// <summary>Status of a resistor against its power rating (CIR-7).</summary>
public enum RatingStatus
{
    /// <summary>Under 50% of the rating.</summary>
    Ok,

    /// <summary>From 50% to 100% of the rating: "atenção".</summary>
    Warning,

    /// <summary>Over 100% of the rating: "excede a potência".</summary>
    Exceeded,
}

/// <summary>The CIR-7 power-rating check, with the 50% and 100% thresholds of old SPEC §9.2.</summary>
public static class PowerRating
{
    public const double WarningRatio = 0.5;
    public const double ExceededRatio = 1.0;

    public static RatingStatus Classify(double ratio) => ratio switch
    {
        > ExceededRatio => RatingStatus.Exceeded,
        >= WarningRatio => RatingStatus.Warning,
        _ => RatingStatus.Ok,
    };

    /// <summary>The pt-BR label shown for a status: "OK", "atenção" or "excede a potência".</summary>
    public static string Label(RatingStatus status) => status switch
    {
        RatingStatus.Exceeded => Strings.RatingExceeded(),
        RatingStatus.Warning => Strings.RatingWarning(),
        _ => Strings.RatingOk(),
    };
}

/// <summary>Formulas only the Circuits module uses.</summary>
public static class CircuitFormulas
{
    /// <summary>Current a battery delivers: minus the current into its + pin.</summary>
    public const string DischargeCurrent = "battery.discharge_I";

    /// <summary>Power drawn from a battery's EMF: minus the EMF power with the passive sign.</summary>
    public const string DischargePower = "battery.discharge_P";

    public static FormulaRegistry Create()
    {
        var registry = StandardFormulas.Create();
        registry.Register(new Formula(
            DischargeCurrent,
            [new FormulaPort("I", Dimension.Current, KnownUnits.Ampere)],
            new FormulaPort("I_discharge", Dimension.Current, KnownUnits.Ampere),
            args => -args[0]));
        registry.Register(new Formula(
            DischargePower,
            [new FormulaPort("P_emf", Dimension.Power, KnownUnits.Watt)],
            new FormulaPort("P_source", Dimension.Power, KnownUnits.Watt),
            args => -args[0]));
        Spice.CircuitSimulator.Register(registry);
        return registry;
    }
}

/// <summary>
/// Power ratings and battery energy, from the DC results already in the store (CIR-7 to CIR-10).
/// <list type="bullet">
/// <item><c>{resistor}.rating</c>: P over the rating; a warning or an excess becomes a non-blocking note.</item>
/// <item><c>usage.LOAD.hoursPerDay</c>, <c>usage.{panel}.hoursPerDay</c> and <c>engine.chargeEfficiency</c> (1.0, D8).</item>
/// <item><c>{battery}.energy.usable_Ah</c> and <c>.usable_Wh</c> (at the nominal voltage).</item>
/// <item>Discharging: <c>{battery}.discharge.I</c>, <c>.discharge.P</c> (EMF power), <c>.energy.Wh_day</c>
/// (with the LOAD hours), <c>.energy.runtime_h</c> and <c>.energy.autonomy_d</c>.</item>
/// <item>Charging: <c>{battery}.energy.recharge_h</c> from the charge current <c>{battery}.I</c>, and
/// <c>.energy.charge_Wh_day</c> from the power stored in the EMF and the peak-sun hours of the one
/// panel that has them (D9).</item>
/// </list>
/// </summary>
public static class CircuitEnergy
{
    /// <summary>A battery current at or below this, in amperes, is neither charging nor discharging.</summary>
    public const double IdleCurrent = 1e-9;

    public const string ChargeEfficiencyId = "engine.chargeEfficiency";

    public static string UsageId(string target) => "usage." + target + ".hoursPerDay";

    public static IReadOnlyList<ModuleProblem> Add(ResultStore store, FormulaRegistry registry, CircuitModel model)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(model);
        var notes = new List<ModuleProblem>();

        foreach (var resistor in model.Components.Where(component => component.Type == ComponentLibrary.Resistor))
        {
            var ratio = CircuitResults.Expression(
                store,
                registry,
                resistor.Id + ".rating",
                "power.rating",
                [resistor.Id + ".P", CircuitResults.ParameterId(resistor.Id, "powerRating")]).Value;
            var status = PowerRating.Classify(ratio);
            if (status != RatingStatus.Ok)
            {
                var power = store.Get(resistor.Id + ".P").Display;
                var rating = store.Get(CircuitResults.ParameterId(resistor.Id, "powerRating")).Display;
                notes.Add(status == RatingStatus.Exceeded
                    ? new ModuleProblem(ProblemCodes.RatingExceeded, Strings.RatingExceededNote(resistor.Id, power, rating), [resistor.Id], Blocking: false)
                    : new ModuleProblem(ProblemCodes.RatingWarning, Strings.RatingWarningNote(resistor.Id, power, rating), [resistor.Id], Blocking: false));
            }
        }

        var batteries = model.Components.Where(component => component.Type == ComponentLibrary.Battery).ToList();
        if (batteries.Count == 0)
        {
            return notes;
        }

        string? loadHours = null;
        if (model.Usage.LoadHoursPerDay is { } hours)
        {
            loadHours = UsageId(UsageSettings.LoadTarget);
            store.Add(new EngineResult(loadHours, hours, KnownUnits.Hour, StandardFormulas.InputParameter, []));
        }

        var panels = model.Components
            .Where(component => component.Type == ComponentLibrary.SolarPanel && model.Usage.PeakSunHours.ContainsKey(component.Id))
            .ToList();
        foreach (var panel in panels)
        {
            store.Add(new EngineResult(UsageId(panel.Id), model.Usage.PeakSunHours[panel.Id], KnownUnits.Hour, StandardFormulas.InputParameter, []));
        }

        var sunHours = panels.Count == 1 ? UsageId(panels[0].Id) : null;
        store.Add(new EngineResult(ChargeEfficiencyId, 1.0, KnownUnits.Dimensionless, StandardFormulas.InputConstant, []));

        foreach (var battery in batteries)
        {
            AddBattery(store, registry, battery.Id, loadHours, sunHours);
        }

        return notes;
    }

    private static void AddBattery(ResultStore store, FormulaRegistry registry, string id, string? loadHours, string? sunHours)
    {
        var capacity = CircuitResults.ParameterId(id, "capacity");
        var depth = CircuitResults.ParameterId(id, "usableDepthOfDischarge");
        var voltage = CircuitResults.ParameterId(id, "nominalVoltage");
        var current = id + ".I";
        var energy = id + ".energy.";

        CircuitResults.Expression(store, registry, energy + "usable_Ah", "energy.usable_Ah", [capacity, depth]);
        var usableWh = CircuitResults.Expression(store, registry, energy + "usable_Wh", "energy.usable_Wh", [capacity, depth, voltage]).ResultId;

        var batteryCurrent = store.Get(current).Value;
        if (batteryCurrent < -IdleCurrent)
        {
            var dischargeCurrent = CircuitResults.Expression(store, registry, id + ".discharge.I", CircuitFormulas.DischargeCurrent, [current]).ResultId;
            var dischargePower = CircuitResults.Expression(store, registry, id + ".discharge.P", CircuitFormulas.DischargePower, [id + ".emf.P"]).ResultId;
            CircuitResults.Expression(store, registry, energy + "runtime_h", "energy.runtime_h", [capacity, depth, dischargeCurrent]);
            if (loadHours is not null)
            {
                var perDay = CircuitResults.Expression(store, registry, energy + "Wh_day", "energy.Wh_day", [dischargePower, loadHours]).ResultId;
                CircuitResults.Expression(store, registry, energy + "autonomy_d", "energy.autonomy_d", [usableWh, perDay]);
            }
        }
        else if (batteryCurrent > IdleCurrent)
        {
            CircuitResults.Expression(store, registry, energy + "recharge_h", "energy.recharge_h", [capacity, depth, current, ChargeEfficiencyId]);
            if (sunHours is not null)
            {
                CircuitResults.Expression(store, registry, energy + "charge_Wh_day", "energy.charge_Wh_day", [id + ".emf.P", sunHours]);
            }
        }
    }
}
