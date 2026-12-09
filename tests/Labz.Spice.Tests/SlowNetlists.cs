using System.Globalization;

namespace Labz.Spice.Tests;

/// <summary>Deterministic netlists that keep ngspice busy, for the cancel and halt tests.</summary>
internal static class SlowNetlists
{
    /// <summary>
    /// An operating point of <paramref name="branches"/> resistor and diode branches across one source.
    /// ngspice does not check <c>bg_halt</c> inside an <c>.op</c>, so a halt waits for the whole solve.
    /// </summary>
    public static string[] DiodeBranchesOp(int branches)
    {
        var lines = new List<string>((2 * branches) + 5) { "* slow op", "V1 in 0 DC 5" };
        for (var i = 1; i <= branches; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            lines.Add($"R{n} in n{n} {1000 + (i % 97)}");
            lines.Add($"D{n} n{n} 0 dmod");
        }

        lines.Add(".model dmod D(IS=1e-14 N=1)");
        lines.Add(".op");
        lines.Add(".end");
        return [.. lines];
    }
}
