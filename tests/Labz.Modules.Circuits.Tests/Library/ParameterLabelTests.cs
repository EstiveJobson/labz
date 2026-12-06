using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Tests.Library;

/// <summary>Problem messages name parameters with their pt-BR labels, never the file names.</summary>
public sealed class ParameterLabelTests
{
    public static TheoryData<string> AllParameters()
    {
        var data = new TheoryData<string>();
        foreach (var name in ComponentLibrary.All.SelectMany(definition => definition.Parameters).Select(parameter => parameter.Name).Distinct())
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllParameters))]
    public void Every_library_parameter_has_a_pt_BR_label(string name)
    {
        var label = ComponentLibrary.ParameterLabel(name);
        Assert.False(string.IsNullOrWhiteSpace(label));
        Assert.NotEqual(name, label);
    }

    [Fact]
    public void Every_choice_has_a_pt_BR_label()
    {
        Assert.Equal("aberta", ComponentLibrary.ChoiceLabel(ComponentLibrary.SwitchOpen));
        Assert.Equal("fechada", ComponentLibrary.ChoiceLabel(ComponentLibrary.SwitchClosed));
    }

    [Theory]
    [InlineData("resistance", "resistência")]
    [InlineData("forwardVoltage", "tensão direta")]
    [InlineData("powerRating", "potência nominal")]
    [InlineData("usableDepthOfDischarge", "profundidade de descarga útil")]
    public void Known_labels(string name, string label)
    {
        Assert.Equal(label, ComponentLibrary.ParameterLabel(name));
    }

    [Fact]
    public void Missing_forward_voltage_is_named_in_pt_BR()
    {
        var document = new CircuitBuilder().Add("L1", ComponentLibrary.Led).Document();

        var problem = Assert.Single(CircuitProjectMapper.Map(document).Problems);

        Assert.Equal(ProblemCodes.MissingParameter, problem.Code);
        Assert.Equal("Falta o valor de \"tensão direta\" no componente L1.", problem.Message);
    }

    [Fact]
    public void Out_of_range_positive_and_negative_use_labels()
    {
        var model = new CircuitBuilder()
            .Add("PV1", ComponentLibrary.SolarPanel, ("openCircuitVoltage", "0 V"), ("seriesResistance", "-1 Ω"))
            .Resistor("R1", "10 Ω")
            .Ground()
            .Net("N1", "PV1.+", "R1.1")
            .Net("0", "PV1.-", "R1.2", "GND.g")
            .Build();

        var messages = CircuitValidator.Validate(model).Select(problem => problem.Message).ToList();

        Assert.Contains("PV1.tensão de circuito aberto = 0 V deve ser maior que zero.", messages);
        Assert.Contains("PV1.resistência série = -1 Ω não pode ser negativo.", messages);
    }

    [Fact]
    public void No_problem_message_shows_an_english_parameter_name()
    {
        var names = ComponentLibrary.All.SelectMany(definition => definition.Parameters).Select(parameter => parameter.Name)
            .Where(name => name.Length > 3)
            .Distinct()
            .ToList();
        var model = new CircuitBuilder()
            .Add("PV1", ComponentLibrary.SolarPanel, ("openCircuitVoltage", "0 V"), ("seriesResistance", "-1 Ω"), ("ratedPower", "0 W"))
            .Add("R1", ComponentLibrary.Resistor, ("resistance", "0,1 mΩ"), ("powerRating", "-1 W"))
            .Ground()
            .Net("N1", "PV1.+", "R1.1")
            .Net("0", "PV1.-", "R1.2", "GND.g")
            .Build();

        var problems = CircuitValidator.Validate(model);

        Assert.NotEmpty(problems);
        foreach (var problem in problems)
        {
            foreach (var name in names)
            {
                Assert.DoesNotContain("." + name, problem.Message, StringComparison.Ordinal);
            }
        }
    }
}
