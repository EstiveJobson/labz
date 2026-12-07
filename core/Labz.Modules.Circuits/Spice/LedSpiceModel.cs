namespace Labz.Modules.Circuits.Spice;

/// <summary>
/// The SPICE diode that stands for an LED (plan R5, SIM-9). The engine treats an LED as a fixed drop
/// Vf (D11); ngspice needs an exponential diode, so IS is fitted so the diode carries exactly If at Vf,
/// with RS = 0.
/// <para>
/// The emission coefficient is small on purpose. ngspice is checked against hand calculations that
/// use the fixed drop (old SPEC §9.6), and SIM-6 sweeps REF-1 A down to 10 V, where each branch
/// carries about a third of If. The diode's drop there is lower than Vf by N·Vt·ln(If/I), and three
/// LEDs in series shift the load current by about three times that over 1 V. With N = 0.2 the shift
/// is about 1.7%, inside the 3% SIM-6 allows; a physical white LED (N ≈ 2 to 4) would miss it by far.
/// </para>
/// </summary>
public static class LedSpiceModel
{
    /// <summary>Emission coefficient of every fitted LED.</summary>
    public const double EmissionCoefficient = 0.2;

    /// <summary>If used when the LED has no forward current set: 20 mA, the REF-1 rating (old SPEC §9.1).</summary>
    public const double DefaultForwardCurrent = 0.020;

    /// <summary>ngspice's nominal temperature, 27 °C.</summary>
    public const double NominalKelvin = 300.15;

    /// <summary>
    /// Boltzmann constant over the electron charge, in V/K (CODATA 2014). Older ngspice constants differ
    /// by about 1e-5 relative, far inside the SIM-9 tolerance; the Spice test checks the real drop.
    /// </summary>
    public const double BoltzmannOverCharge = 1.38064852e-23 / 1.6021766208e-19;

    public static double ThermalVoltage => BoltzmannOverCharge * NominalKelvin;

    /// <summary>
    /// Most of the drop the fitted junction carries. ngspice 47 does not use a saturation current below
    /// about 1e-28 A (measured: any smaller IS gives the same drop), and with N = 0.2 a junction of more
    /// than about 0.3 V at 20 mA would need one. So an LED is a junction of at most this drop (IS near
    /// 2e-23 A at 20 mA) in series with a fixed source for the rest (<see cref="Offset"/>). The slope of
    /// the I–V curve, N·Vt, is the same as for a single fitted diode.
    /// </summary>
    public const double MaxJunctionVoltage = 0.25;

    /// <summary>The fixed part of the drop, in series with the junction.</summary>
    public static double Offset(double forwardVoltage) => Math.Max(0, forwardVoltage - MaxJunctionVoltage);

    /// <summary>The saturation current of the junction (after <see cref="Offset"/>) that carries If at Vf.</summary>
    public static double JunctionSaturationCurrent(double forwardVoltage, double forwardCurrent) =>
        SaturationCurrent(forwardVoltage - Offset(forwardVoltage), forwardCurrent);

    /// <summary>The saturation current that makes I(Vf) = If.</summary>
    public static double SaturationCurrent(double forwardVoltage, double forwardCurrent)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(forwardVoltage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(forwardCurrent);
        return forwardCurrent / (Math.Exp(forwardVoltage / (EmissionCoefficient * ThermalVoltage)) - 1);
    }

    /// <summary>The fitted diode's forward voltage at <paramref name="current"/>, by the Shockley equation.</summary>
    public static double ForwardVoltage(double saturationCurrent, double current) =>
        EmissionCoefficient * ThermalVoltage * Math.Log((current / saturationCurrent) + 1);
}
