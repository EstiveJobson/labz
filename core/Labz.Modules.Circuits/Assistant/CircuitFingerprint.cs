using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Labz.Core.Project;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>
/// A hash of what a circuit is, without where it is drawn (PR17-P2-1). Components with their type, parameters
/// and pins, the sets of pins each net joins, and the usage profiles count; positions, rotations, net ids,
/// the order of lists and the analyses do not. A proposal from Grok is accepted only while this hash still
/// matches the one of the project it was asked about.
/// </summary>
public static class CircuitFingerprint
{
    public static string Of(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var text = new StringBuilder();
        foreach (var component in circuit.Components.OrderBy(component => component.Id, StringComparer.Ordinal))
        {
            text.Append("C|").Append(component.Id).Append('|').Append(component.Type).Append('|').AppendJoin(',', component.Pins);
            foreach (var (name, value) in component.Params.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                text.Append('|').Append(name).Append('=').Append(value);
            }

            text.Append('\n');
        }

        var nets = circuit.Nets
            .Select(net => string.Join(',', net.Connections.Select(pin => $"{pin.ComponentId}.{pin.Pin}").Order(StringComparer.Ordinal)))
            .Where(pins => pins.Length > 0)
            .Order(StringComparer.Ordinal);
        foreach (var net in nets)
        {
            text.Append("N|").Append(net).Append('\n');
        }

        foreach (var profile in circuit.UsageProfiles.OrderBy(profile => profile.Target, StringComparer.Ordinal))
        {
            text.Append("U|").Append(profile.Target).Append('=').Append(profile.HoursPerDay.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
