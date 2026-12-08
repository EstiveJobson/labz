using Labz.Core.Project;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Project;

namespace Labz.Modules.Circuits.Tests.Model;

public sealed class MappingTests
{
    [Fact]
    public void Library_has_the_ten_v0_types()
    {
        Assert.Equal(
            ["resistor", "capacitor", "inductor", "diode", "led", "dc_voltage_source", "solar_panel", "battery", "switch", "ground"],
            ComponentLibrary.All.Select(definition => definition.Type));
        Assert.All(ComponentLibrary.All, definition => Assert.NotEmpty(definition.Pins));
    }

    [Fact]
    public void Ref1_sample_maps_to_a_model()
    {
        var model = Samples.Ref1();

        Assert.Equal(45, model.Components.Count);
        Assert.Equal(34, model.Nets.Count);
        Assert.Equal(150, model.Component("R1").Value("resistance"));
        Assert.Equal(0.25, model.Component("R1").Value("powerRating"));
        Assert.Equal(7 * 3600, model.Component("BAT1").Value("capacity"));
        Assert.Equal(0.5, model.Component("BAT1").Value("usableDepthOfDischarge"));
        Assert.Equal(0.001, model.Component("S1").Value("Ron"), 12);
        Assert.False(model.Component("S1").IsClosedSwitch);
        Assert.True(model.Component("S2").IsClosedSwitch);
        Assert.Equal(6, model.Usage.LoadHoursPerDay);
        Assert.Equal(5, model.Usage.PeakSunHours["PV1"]);
    }

    [Fact]
    public void Ref1_model_round_trips_through_the_project_file()
    {
        // CORE-4: load, map, save, reload, map again: the two models are identical.
        var document = Samples.Ref1Document();
        var first = CircuitProjectMapper.Map(document).Model!;

        var saved = ProjectLoader.Save(document);
        var reloaded = ProjectLoader.Load(saved);
        Assert.Equal(ProjectLoadStatus.Success, reloaded.Status);
        var second = CircuitProjectMapper.Map(reloaded.Document!).Model!;

        Assert.Equal(first.Canonical(), second.Canonical());
        Assert.Equal(saved, ProjectLoader.Save(reloaded.Document!));
    }

    [Fact]
    public void Missing_optional_parameters_take_the_library_default()
    {
        var document = Samples.Ref1Document();
        document.Modules.Circuits.Components.Single(component => component.Id == "R1").Params.Remove("powerRating");
        document.Modules.Circuits.Components.Single(component => component.Id == "S1").Params.Clear();

        var model = CircuitProjectMapper.Map(document).Model!;

        Assert.Equal(0.25, model.Component("R1").Value("powerRating"));
        Assert.False(model.Component("S1").IsClosedSwitch);
        Assert.Equal(1e9, model.Component("S1").Value("Roff"));
    }

    [Theory]
    [InlineData("R1", "resistance", "abc", ProblemCodes.BadValue, "Valor inválido na resistência de R1: ")]
    [InlineData("R1", "resistance", "150 V", ProblemCodes.BadValue, "Valor inválido na resistência de R1: ")]
    [InlineData("S1", "state", "meio", ProblemCodes.BadValue, "O valor do estado de S1 deve ser um destes: aberta, fechada.")]
    [InlineData("R1", "tolerance", "5", ProblemCodes.UnknownParameter, "O componente R1 não tem o parâmetro \"tolerance\".")]
    public void Bad_parameters_become_pt_BR_problems(string id, string name, string text, string code, string message)
    {
        var document = Samples.Ref1Document();
        document.Modules.Circuits.Components.Single(component => component.Id == id).Params[name] = text;

        var result = CircuitProjectMapper.Map(document);

        Assert.Null(result.Model);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(code, problem.Code);
        Assert.StartsWith(message, problem.Message, StringComparison.Ordinal);
        Assert.Equal([id], problem.ComponentIds);
    }

    [Fact]
    public void Missing_required_parameter_is_reported()
    {
        var document = Samples.Ref1Document();
        document.Modules.Circuits.Components.Single(component => component.Id == "R1").Params.Remove("resistance");

        var problem = Assert.Single(CircuitProjectMapper.Map(document).Problems);

        Assert.Equal(ProblemCodes.MissingParameter, problem.Code);
        Assert.Equal("Falta o valor de \"resistência\" no componente R1.", problem.Message);
    }

    [Fact]
    public void Unknown_type_and_wrong_pins_are_reported()
    {
        var document = Samples.Ref1Document();
        var components = document.Modules.Circuits.Components;
        components.Single(component => component.Id == "R1").Type = "transistor";
        components.Single(component => component.Id == "R2").Pins = ["A", "B"];

        var problems = CircuitProjectMapper.Map(document).Problems;

        Assert.Collection(
            problems,
            problem => Assert.Equal("O componente R1 tem o tipo desconhecido \"transistor\".", problem.Message),
            problem => Assert.Equal("Os pinos do componente R2 devem ser: 1, 2.", problem.Message));
    }
}
