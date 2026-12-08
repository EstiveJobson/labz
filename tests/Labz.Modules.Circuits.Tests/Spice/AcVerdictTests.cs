using Labz.Modules.Circuits.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

// UX-AC: what an .ac result shows is decided in the core, without ngspice for these rules.
public sealed class AcVerdictTests
{
    [Fact]
    public void A_source_cut_off_or_a_gain_below_minus_200_db_everywhere_shows_nothing()
    {
        Assert.Equal(AcVerdict.NothingReaches, CircuitSimulator.AcVerdictOf(sourceReaches: false, [-3, -6, -20], hasCapacitorOrInductor: true));
        Assert.Equal(AcVerdict.NothingReaches, CircuitSimulator.AcVerdictOf(sourceReaches: true, [-250, -251, -249.5], hasCapacitorOrInductor: true));
        Assert.Equal(AcVerdict.NothingReaches, CircuitSimulator.AcVerdictOf(sourceReaches: true, [double.NegativeInfinity, double.NaN], hasCapacitorOrInductor: true));

        // The disconnected explanation wins over the flat one.
        Assert.Equal(AcVerdict.NothingReaches, CircuitSimulator.AcVerdictOf(sourceReaches: true, [-250, -250], hasCapacitorOrInductor: false));
    }

    [Fact]
    public void A_connected_source_gives_a_curve_or_a_flat_response()
    {
        Assert.Equal(AcVerdict.Curve, CircuitSimulator.AcVerdictOf(sourceReaches: true, [-250, -40, -3], hasCapacitorOrInductor: true));
        Assert.Equal(AcVerdict.Flat, CircuitSimulator.AcVerdictOf(sourceReaches: true, [-34.15, -34.15], hasCapacitorOrInductor: false));
        Assert.Equal(AcVerdict.Curve, CircuitSimulator.AcVerdictOf(sourceReaches: true, [-200, -200], hasCapacitorOrInductor: true));
    }

    [Theory]
    [InlineData(false, true, "N10AB", false)] // A: S1 open cuts PV1 off.
    [InlineData(false, true, "N_BAT", false)]
    [InlineData(true, false, "N_BAT", true)] // B: S1 closed reaches the battery.
    [InlineData(true, false, "N10AB", false)] // B: S2 open cuts the LED strings off.
    [InlineData(true, true, "N10AB", true)] // C: everything closed.
    public void The_walk_from_the_source_treats_open_switches_as_breaks(bool s1, bool s2, string output, bool reaches)
    {
        Assert.Equal(reaches, CircuitSimulator.SourceReaches(SpiceCircuits.Ref1(s1, s2), "PV1", output));
    }

    [Fact]
    public void The_walk_never_goes_through_the_terra()
    {
        // PV1's negative terminal and BAT1's are both on the Terra net: that return is not a path.
        Assert.False(CircuitSimulator.SourceReaches(SpiceCircuits.Ref1(s1: false, s2: true), "PV1", "N_GND"));
        Assert.False(CircuitSimulator.SourceReaches(SpiceCircuits.Ref1(s1: true, s2: true), "NOPE", "N_BAT"));
    }
}
