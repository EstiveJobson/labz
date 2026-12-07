using Labz.Core.Modules;
using Labz.Modules.Circuits.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

/// <summary>
/// SIM-1: the netlists match committed golden files byte for byte, with nothing that changes between
/// runs. Set LABZ_UPDATE_GOLDEN=1 to rewrite the files after a deliberate change, then review the diff.
/// </summary>
public sealed class NetlistWriterTests
{
    public static TheoryData<string> Goldens => ["ref1-op", "ref1-dc", "rc-tran", "rc-ac"];

    [Theory]
    [MemberData(nameof(Goldens))]
    public void The_netlist_matches_its_golden_file(string name)
    {
        var text = Write(name);
        var path = Path.Combine(RepoPaths.Root, "tests", "Labz.Modules.Circuits.Tests", "Spice", "golden", name + ".cir");
        if (Environment.GetEnvironmentVariable("LABZ_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, text);
        }

        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), text);
    }

    [Theory]
    [MemberData(nameof(Goldens))]
    public void Writing_twice_gives_the_same_text(string name) => Assert.Equal(Write(name), Write(name));

    [Fact]
    public void The_ref1_netlist_has_no_date_path_or_culture_dependent_number()
    {
        var text = Write("ref1-op");

        Assert.DoesNotContain(DateTime.Now.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        Assert.DoesNotContain(":\\", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\d,\d", text);
    }

    [Fact]
    public void Switches_use_ron_when_closed_and_roff_when_open()
    {
        var netlist = NetlistWriter.Write(SpiceCircuits.Ref1(s1: false, s2: true), new SimulationSettings(SimulationAnalysis.Op));

        Assert.Contains("r_s1 n_pv_out n_n_bat 1000000000", netlist.Lines);
        Assert.Contains("r_s2 n_n_bat n_n_load 0.001", netlist.Lines);
    }

    [Fact]
    public void Ids_that_spice_could_misread_are_sanitized_and_kept_unique()
    {
        var model = new CircuitBuilder()
            .Source("V 1", "5 V")
            .Resistor("R-1", "1 kΩ")
            .Resistor("r_1", "2 kΩ")
            .Ground()
            .Net("Saída+", "V 1.+", "R-1.1", "r_1.1")
            .Net("0", "V 1.-", "R-1.2", "r_1.2", "GND.g")
            .Build();

        var netlist = NetlistWriter.Write(model, new SimulationSettings(SimulationAnalysis.Op));

        Assert.Contains("v_v_1 n_sa_da_ 0 DC 5", netlist.Lines);
        Assert.Contains("r_r_1 n_sa_da_ 0 1000", netlist.Lines);
        Assert.Contains("r_r_1_2 n_sa_da_ 0 2000", netlist.Lines);
        Assert.Equal("n_sa_da_", netlist.NetNodes["Saída+"]);
    }

    private static string Write(string name)
    {
        var (model, settings) = name switch
        {
            "ref1-op" => (SpiceCircuits.Ref1(s1: false, s2: true), new SimulationSettings(SimulationAnalysis.Op)),
            "ref1-dc" => (SpiceCircuits.Ref1(s1: false, s2: true), new SimulationSettings(SimulationAnalysis.Dc, "BAT1", Start: 9, Stop: 13, Step: 0.01)),
            "rc-tran" => (SpiceCircuits.RcTransient(), new SimulationSettings(SimulationAnalysis.Tran, Stop: 5, Step: 1e-3)),
            "rc-ac" => (SpiceCircuits.RcLowPass(), new SimulationSettings(SimulationAnalysis.Ac, "V1", "OUT", 10, 100e3, 0, 100)),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        return NetlistWriter.Write(model, settings).Text;
    }
}
