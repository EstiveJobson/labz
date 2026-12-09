using Labz.Core.Engine;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits;

namespace Labz.Assistant.Tests;

// AI-6: a number in Grok's reply that matches no engine result within 0.5% is marked "não verificado".
public class NumberCheckTests
{
    private static readonly IReadOnlyCollection<EngineResult> Ref1Results = Ref1();

    [Fact]
    public void A_mocked_reply_marks_only_the_numbers_that_match_no_engine_result()
    {
        const string reply = "Cada ramo leva 19,87 mA [R1.I] e o resistor dissipa 59,21 mW [R1.P]. A bateria dura 17,62 h, mas o LED aguenta 35 mA.";
        var segments = NumberCheck.Check(reply, Ref1Results);

        Assert.Equal(reply, string.Concat(segments.Select(segment => segment.Text)));
        var numbers = segments.Where(segment => segment.Verified is not null).ToList();
        Assert.Equal(["19,87 mA", "59,21 mW", "17,62 h", "35 mA"], numbers.Select(segment => segment.Text));
        Assert.Equal([true, true, true, false], numbers.Select(segment => segment.Verified!.Value));
        Assert.Equal("R1.I", numbers[0].ResultId);
        Assert.Equal("R1.P", numbers[1].ResultId);
        Assert.Null(numbers[3].ResultId);
        Assert.False(NumberCheck.AllVerified(segments));
    }

    [Theory]
    [InlineData("198,7 mA", true)] // magnitude of the battery current, 0.198675 A
    [InlineData("0,198675 A", true)]
    [InlineData("0.1987 A", true)]
    [InlineData("12,1 V", false)] // 12.1 V is not a scenario A result
    [InlineData("150 Ω", true)] // a parameter is an engine input result
    [InlineData("150", true)]
    [InlineData("2,936 d", true)]
    [InlineData("2,95 d", true)] // 0.48% above the engine's 2.936 d autonomy: inside 0.5%
    [InlineData("2,96 d", false)] // 0.82% above: outside
    [InlineData("23,68 %", true)] // rating ratio 0.23681
    [InlineData("25 %", false)]
    public void Numbers_are_compared_within_half_a_percent(string quoted, bool verified)
    {
        var number = Assert.Single(NumberCheck.Check(quoted, Ref1Results), segment => segment.Verified is not null);
        Assert.Equal(verified, number.Verified);
    }

    // PR17-P3-1: the edges of the 0.5% band around one result of 200 V. 201 V is exactly 0.5% off and still matches.
    [Theory]
    [InlineData("200,98 V", true)] // x1,0049
    [InlineData("201,02 V", false)] // x1,0051
    [InlineData("199,02 V", true)] // x0,9951
    [InlineData("198,98 V", false)] // x0,9949
    [InlineData("201 V", true)] // x1,005 exactly
    [InlineData("199 V", true)] // x0,995 exactly
    public void The_half_percent_band_includes_its_edges(string quoted, bool verified)
    {
        EngineResult[] results = [new("X.V", 200, KnownUnits.Volt, "test", [])];

        var number = Assert.Single(NumberCheck.Check(quoted, results), segment => segment.Verified is not null);

        Assert.Equal(verified, number.Verified);
    }

    // PR17-P3-1: BAT1.I is negative (current into +); a reply may quote it with or without the sign. PV1.I is
    // zero at night, and a signed number must not match it instead.
    [Theory]
    [InlineData("−198,7 mA")]
    [InlineData("-198,7 mA")]
    [InlineData("198,7 mA")]
    public void A_negative_result_matches_with_or_without_the_sign(string quoted)
    {
        EngineResult[] results =
        [
            new("BAT1.I", -0.198675, KnownUnits.Ampere, "test", []),
            new("PV1.I", 0, KnownUnits.Ampere, "test", []),
        ];

        var number = Assert.Single(NumberCheck.Check(quoted, results), segment => segment.Verified is not null);

        Assert.True(number.Verified);
        Assert.Equal("BAT1.I", number.ResultId);
        Assert.Equal(quoted, number.Text);
    }

    // PR17-P3-3: a number with a unit the parser does not know is not compared as a bare number, so
    // "12 kg" is not BAT1.nominalVoltage. Count words and joining words still leave the number bare.
    [Theory]
    [InlineData("A bateria pesa 12 kg.", false)]
    [InlineData("Sobe 12 V/h.", false)]
    [InlineData("São 12 xyz.", false)]
    [InlineData("São 12 LEDs.", true)]
    [InlineData("Ligue 3 vezes.", true)]
    [InlineData("Entre 12 e 20.", true)]
    public void A_number_with_an_unknown_unit_is_not_verified(string reply, bool verified)
    {
        EngineResult[] results =
        [
            new("BAT1.nominalVoltage", 12, KnownUnits.Volt, "test", []),
            new("LOAD.cycles", 3, KnownUnits.Dimensionless, "test", []),
        ];

        var number = NumberCheck.Check(reply, results).First(segment => segment.Verified is not null);

        Assert.Equal(verified, number.Verified);
    }

    // PR17-P3-1: in "de 3 a 5 V" the "a" is the Portuguese word, not the ampere.
    [Fact]
    public void The_word_a_between_two_numbers_is_not_a_unit()
    {
        var numbers = NumberCheck.Check("de 3 a 5 V", Ref1Results).Where(segment => segment.Verified is not null).Select(segment => segment.Text);

        Assert.Equal(["3", "5 V"], numbers);
    }

    [Fact]
    public void Identifiers_are_not_numbers()
    {
        var segments = NumberCheck.Check("R1, L1A, BAT1 e node.N_BAT.V [R10.P].", Ref1Results);
        Assert.All(segments, segment => Assert.Null(segment.Verified));
    }

    [Fact]
    public void A_count_or_a_number_without_a_result_is_not_verified()
    {
        var segments = NumberCheck.Check("São 30 LEDs em 10 ramos.", Ref1Results);
        var numbers = segments.Where(segment => segment.Verified is not null).Select(segment => (segment.Text, segment.Verified)).ToList();
        Assert.Contains(("30", false), numbers);
    }

    [Fact]
    public void Text_without_numbers_is_one_plain_segment()
    {
        var segment = Assert.Single(NumberCheck.Check("Tudo certo com o circuito.", Ref1Results));
        Assert.Null(segment.Verified);
    }

    [Fact]
    public void An_ambiguous_thousand_is_tried_both_ways()
    {
        var results = new[] { new EngineResult("X.R", 1000, KnownUnits.Ohm, "input.param", []) };
        Assert.True(NumberCheck.Check("1.000 Ω", results).Single(segment => segment.Verified is not null).Verified);
    }

    private static IReadOnlyCollection<EngineResult> Ref1()
    {
        var project = ProjectLoader.Load(File.ReadAllText(Path.Combine(RepoRoot.Path, "samples", "REF-1-solar-led", "project.labz.json"))).Document!;
        var calc = new CircuitsModule().Calculate(project);
        Assert.True(calc.Succeeded);
        return [.. calc.Results.All];
    }
}

internal static class RepoRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Labz.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Labz.sln not found above the test output.");
    }
}
