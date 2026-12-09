using Labz.Modules.Circuits.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

// PR16-P3-3 (I01): the cutoff readings interpolate on a log frequency axis, not a linear one.
public sealed class InterpolationTests
{
    [Fact]
    public void Log_interpolation_halfway_in_decades_gives_the_midpoint()
    {
        // 100 Hz is one decade above 10 Hz and one below 1 kHz: exactly halfway on a log axis.
        Assert.Equal(1.0, CircuitSimulator.LogInterpolate([10, 1000], [0, 2], 100), 12);
        // On a linear axis it would be (100 - 10) / 990 · 2 ≈ 0,18.
        Assert.Equal(0.181818, CircuitSimulator.Interpolate([10, 1000], [0, 2], 100), 6);
    }
}
