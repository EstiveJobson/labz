using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Modules.Circuits.Energy;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Results;
using Labz.Modules.Circuits.Solver;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits;

/// <summary>The Circuits module: the v0 component library, validation, the DC engine and the ngspice simulator.</summary>
public sealed class CircuitsModule : IModule
{
    public string Id => "circuits";

    public IReadOnlyList<ComponentTypeInfo> ComponentTypes { get; } =
        ComponentLibrary.All.Select(definition => definition.ToInfo()).ToList();

    /// <summary>Every formula the module's results name.</summary>
    public FormulaRegistry Formulas { get; } = CircuitFormulas.Create();

    /// <summary>ngspice (R5). Loaded on first use; a missing DLL gives an unavailable outcome, never an exception.</summary>
    public IModuleSimulator? Simulator { get; } = new Spice.CircuitSimulator();

    public IReadOnlyList<ModuleProblem> Validate(ProjectDocument project)
    {
        var mapped = CircuitProjectMapper.Map(project);
        return mapped.Model is null ? mapped.Problems : CircuitValidator.Validate(mapped.Model);
    }

    public ModuleCalculation Calculate(ProjectDocument project, CancellationToken cancellationToken = default)
    {
        var mapped = CircuitProjectMapper.Map(project);
        return mapped.Model is null
            ? new ModuleCalculation(new ResultStore(), mapped.Problems)
            : Calculate(mapped.Model, cancellationToken);
    }

    /// <summary>Validates and calculates a circuit model, such as REF-1 with its switches set per scenario.</summary>
    public ModuleCalculation Calculate(CircuitModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var problems = CircuitValidator.Validate(model);
        if (problems.Count > 0)
        {
            return new ModuleCalculation(new ResultStore(), problems);
        }

        var solved = DcSolver.Solve(model, cancellationToken);
        if (solved.Solution is not { } solution)
        {
            return new ModuleCalculation(new ResultStore(), solved.Problems);
        }

        var store = new ResultStore();
        var notes = new List<ModuleProblem>();
        notes.AddRange(solution.LedsOff.Select(id => new ModuleProblem(ProblemCodes.LedOff, Strings.LedOff(id), [id], Blocking: false)));
        if (solution.UndeterminedNets.Count > 0)
        {
            var components = solution.UndeterminedNets
                .SelectMany(net => model.Nets.First(item => item.Id == net).Pins.Select(pin => pin.ComponentId))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            notes.Add(new ModuleProblem(
                ProblemCodes.UndeterminedNode,
                Strings.UndeterminedNodes(string.Join(", ", solution.UndeterminedNets)),
                components,
                Blocking: false));
        }

        notes.AddRange(CircuitResults.Add(store, Formulas, model, solution));
        notes.AddRange(CircuitEnergy.Add(store, Formulas, model));
        cancellationToken.ThrowIfCancellationRequested();
        return new ModuleCalculation(store, notes);
    }
}
