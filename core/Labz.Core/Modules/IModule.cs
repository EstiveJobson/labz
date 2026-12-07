using Labz.Core.Engine;
using Labz.Core.Project;

namespace Labz.Core.Modules;

/// <summary>
/// A LABZ module (Circuits in v0). Every module draws and simulates (plan rule G5): it declares its
/// component types, validates a project, calculates results through the engine, and may offer an
/// external simulator (ngspice for Circuits, R5).
/// </summary>
public interface IModule
{
    /// <summary>Stable id, also the key under <c>modules</c> in the project file (for example "circuits").</summary>
    string Id { get; }

    IReadOnlyList<ComponentTypeInfo> ComponentTypes { get; }

    /// <summary>Finds problems that stop a calculation. Each one names the components to highlight.</summary>
    IReadOnlyList<ModuleProblem> Validate(ProjectDocument project);

    /// <summary>Validates, then calculates. Results are empty when a blocking problem is found.</summary>
    ModuleCalculation Calculate(ProjectDocument project, CancellationToken cancellationToken = default);

    /// <summary>The simulator (ngspice) for this module, or null while it has none.</summary>
    IModuleSimulator? Simulator { get; }
}

/// <summary>A component type a module offers: its type id, pt-BR name, pins and parameters.</summary>
public sealed record ComponentTypeInfo(
    string Type,
    string DisplayName,
    IReadOnlyList<string> Pins,
    IReadOnlyList<ParameterInfo> Parameters);

/// <summary>A component parameter: its name, its unit symbol (empty for text or ratios), and its default.</summary>
public sealed record ParameterInfo(string Name, string Unit, string? Default, bool Required);

/// <summary>A problem found in a project. <see cref="Message"/> is pt-BR; <see cref="ComponentIds"/> are highlighted.</summary>
public sealed record ModuleProblem(string Code, string Message, IReadOnlyList<string> ComponentIds, bool Blocking = true);

/// <summary>Engine results plus the problems and notes found along the way.</summary>
public sealed record ModuleCalculation(ResultStore Results, IReadOnlyList<ModuleProblem> Problems)
{
    public bool Succeeded => !Problems.Any(problem => problem.Blocking);
}

/// <summary>A module's external simulator (ngspice for Circuits, R5).</summary>
public interface IModuleSimulator
{
    /// <summary>
    /// Validates the project and the request, then simulates. Never throws for a circuit or simulator
    /// problem: the outcome carries the status, a pt-BR message and the raw log.
    /// </summary>
    SimulationOutcome Simulate(
        ProjectDocument project,
        SimulationRequest request,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
