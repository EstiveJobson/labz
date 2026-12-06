using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Solver;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Results;

/// <summary>
/// Turns a DC solution into engine results (CORE-6). Result ids:
/// <list type="bullet">
/// <item><c>{component}.{parameter}</c>: a parameter, formula <c>input.param</c>.</item>
/// <item><c>node.{net}.V</c>: a net voltage to ground, only for nets with a DC path to ground.</item>
/// <item><c>{component}.V</c>, <c>.I</c>, <c>.P</c>: V across the pins (first minus second), I into the
/// first pin, and P = V·I, positive when absorbing. V is left out when it is undetermined.</item>
/// <item><c>{battery}.emf.P</c> and <c>{battery}.Rint.P</c>; <c>{panel}.emf.P</c> and <c>{panel}.Rs.P</c>.</item>
/// <item><c>load.P</c>: power absorbed by every component that is not a source.</item>
/// <item><c>balance.P</c>: the sum of every component power (CIR-11).</item>
/// </list>
/// </summary>
public static class CircuitResults
{
    public const string LoadPower = "load.P";
    public const string BalancePower = "balance.P";

    public static IReadOnlyList<ModuleProblem> Add(ResultStore store, FormulaRegistry registry, CircuitModel model, DcSolution solution)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(solution);

        foreach (var component in model.Components)
        {
            foreach (var parameter in component.Definition.Parameters.Where(parameter => parameter.Kind == ParameterKind.Quantity))
            {
                if (component.Values.TryGetValue(parameter.Name, out var value))
                {
                    store.Add(new EngineResult(
                        ParameterId(component.Id, parameter.Name), value.In(parameter.Unit!), parameter.Unit!, StandardFormulas.InputParameter, []));
                }
            }
        }

        foreach (var (net, voltage) in solution.NetVoltages)
        {
            store.Add(new EngineResult(NodeVoltageId(net), voltage, KnownUnits.Volt, StandardFormulas.MnaDc, []));
        }

        var powerIds = new List<string>();
        var loadIds = new List<string>();
        double powerSum = 0, absolutePower = 0, absoluteVoltage = 0;
        foreach (var component in model.Components.Where(component => component.Pins.Count == 2))
        {
            var state = solution.Components[component.Id];
            var inputs = ModelInputs(component);
            var currentId = component.Id + ".I";
            var powerId = component.Id + ".P";
            store.Add(new EngineResult(currentId, state.Current, KnownUnits.Ampere, StandardFormulas.MnaDc, inputs));
            if (state.Voltage is { } voltage)
            {
                var voltageId = component.Id + ".V";
                store.Add(new EngineResult(voltageId, voltage, KnownUnits.Volt, StandardFormulas.MnaDc, inputs));
                Expression(store, registry, powerId, "ohm.P=VI", [voltageId, currentId]);
                absoluteVoltage += Math.Abs(voltage);
            }
            else
            {
                // Pins in different DC islands: no current can flow, so no power either.
                store.Add(new EngineResult(powerId, 0, KnownUnits.Watt, StandardFormulas.MnaDc, [currentId]));
            }

            var power = store.Get(powerId).Value;
            powerSum += power;
            absolutePower += Math.Abs(power);
            powerIds.Add(powerId);
            if (CircuitValidator.IsSource(component))
            {
                AddSourceParts(store, registry, component, currentId);
            }
            else
            {
                loadIds.Add(powerId);
            }
        }

        Sum(store, LoadPower, StandardFormulas.PowerLoad, loadIds);
        Sum(store, BalancePower, StandardFormulas.PowerBalance, powerIds);

        // D12: the balance must close within max(1e-9 W, 1e-12·Σ|P|, 1 pA·Σ|V|).
        var limit = BalanceLimit(absolutePower, absoluteVoltage);
        return Math.Abs(powerSum) > limit
            ? [new ModuleProblem(ProblemCodes.PowerBalance, Strings.PowerBalance(QuantityFormatter.Format(new Quantity(powerSum, Dimension.Power))), [])]
            : [];
    }

    public static string ParameterId(string componentId, string parameter) => componentId + "." + parameter;

    public static string NodeVoltageId(string netId) => "node." + netId + ".V";

    /// <summary>The CIR-11 balance band of D12, in watts.</summary>
    public static double BalanceLimit(double absolutePowerSum, double absoluteVoltageSum) =>
        Math.Max(1e-9, Math.Max(1e-12 * absolutePowerSum, 1e-12 * absoluteVoltageSum));

    /// <summary>The parameters the DC model of a component reads.</summary>
    private static IReadOnlyList<string> ModelInputs(Component component)
    {
        string[] names = component.Type switch
        {
            ComponentLibrary.Resistor => ["resistance"],
            ComponentLibrary.Diode => ["IS", "N", "RS"],
            ComponentLibrary.Led => ["forwardVoltage"],
            ComponentLibrary.DcVoltageSource => ["voltage"],
            ComponentLibrary.SolarPanel => ["openCircuitVoltage", "seriesResistance"],
            ComponentLibrary.Battery => ["nominalVoltage", "internalResistance"],
            _ => [],
        };
        return names.Select(name => ParameterId(component.Id, name)).ToList();
    }

    /// <summary>EMF power and series-resistance loss of a Thevenin source, with the same current sign.</summary>
    private static void AddSourceParts(ResultStore store, FormulaRegistry registry, Component component, string currentId)
    {
        var (emf, resistance, resistanceRole) = component.Type switch
        {
            ComponentLibrary.Battery => ("nominalVoltage", "internalResistance", "Rint"),
            ComponentLibrary.SolarPanel => ("openCircuitVoltage", "seriesResistance", "Rs"),
            _ => (null, null, null),
        };
        if (emf is null)
        {
            return;
        }

        Expression(store, registry, component.Id + ".emf.P", "ohm.P=VI", [ParameterId(component.Id, emf), currentId]);
        Expression(store, registry, component.Id + "." + resistanceRole + ".P", "ohm.P=I2R", [currentId, ParameterId(component.Id, resistance!)]);
    }

    /// <summary>Evaluates a registered expression on results already in the store.</summary>
    internal static EngineResult Expression(ResultStore store, FormulaRegistry registry, string resultId, string formulaId, IReadOnlyList<string> inputIds)
    {
        var formula = registry.Get(formulaId);
        var value = formula.EvaluateWorking(inputIds.Select(id => store.Get(id).Quantity).ToArray());
        var result = new EngineResult(resultId, value, formula.Output!.Unit, formulaId, inputIds);
        store.Add(result);
        return result;
    }

    private static void Sum(ResultStore store, string resultId, string formulaId, IReadOnlyList<string> inputIds) =>
        store.Add(new EngineResult(resultId, inputIds.Sum(id => store.Get(id).Value), KnownUnits.Watt, formulaId, inputIds));
}
