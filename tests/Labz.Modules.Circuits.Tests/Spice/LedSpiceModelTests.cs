using Labz.Modules.Circuits.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

/// <summary>SIM-9 on the fitted model itself; <see cref="SimulationTests"/> checks the same drop in ngspice.</summary>
public sealed class LedSpiceModelTests
{
    [Theory]
    [InlineData(3.0, 0.020)]
    [InlineData(2.0, 0.010)]
    [InlineData(3.7, 0.020)]
    [InlineData(0.2, 0.001)]
    public void The_fitted_led_drops_vf_at_if(double forwardVoltage, double forwardCurrent)
    {
        var saturation = LedSpiceModel.JunctionSaturationCurrent(forwardVoltage, forwardCurrent);
        var drop = LedSpiceModel.Offset(forwardVoltage) + LedSpiceModel.ForwardVoltage(saturation, forwardCurrent);

        Assert.Equal(forwardVoltage, drop, 1e-9);
        Assert.InRange(saturation, 1e-28, 1);
    }

    [Fact]
    public void Ref1_leds_drop_3_00_v_at_20_ma_within_20_mv()
    {
        var saturation = LedSpiceModel.JunctionSaturationCurrent(3.0, LedSpiceModel.DefaultForwardCurrent);
        var drop = LedSpiceModel.Offset(3.0) + LedSpiceModel.ForwardVoltage(saturation, 0.020);

        Assert.InRange(drop, 2.98, 3.02);
    }

    [Fact]
    public void A_third_of_if_lowers_the_drop_by_about_6_mv()
    {
        // Why SIM-6 holds at 10 V: three LEDs at 6.6 mA drop only about 17 mV less than 9 V in total.
        var saturation = LedSpiceModel.JunctionSaturationCurrent(3.0, 0.020);
        var drop = LedSpiceModel.Offset(3.0) + LedSpiceModel.ForwardVoltage(saturation, 0.0066);

        Assert.InRange(3.0 - drop, 0.004, 0.007);
    }
}
