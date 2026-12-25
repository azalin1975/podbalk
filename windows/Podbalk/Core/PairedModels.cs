using System.Globalization;
using System.Text.RegularExpressions;

namespace Podbalk.Core;

/// <summary>
/// Windows zet het modelnummer van gekoppelde Bluetooth-apparaten in de namen van zijn apparaatsleutels.
/// Zo negeren we AirPods van een ander model die toevallig in de buurt zijn.
/// </summary>
public static partial class PairedModels
{
    // Bijvoorbeeld {0000110b-0000-1000-8000-00805f9b34fb}_VID&0001004c_PID&2030
    [GeneratedRegex("_VID&0001004C_PID&([0-9A-F]{4})$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    public static HashSet<int> Parse(IEnumerable<string> names) => names
        .Select(name => Pattern().Match(name)).Where(match => match.Success)
        .Select(match => int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
        .Where(model => model >> 8 == 0x20).ToHashSet();

    /// <summary>Is er niets gekoppeld, of herkennen we niets, dan telt elk signaal.</summary>
    public static bool Accepts(this IReadOnlySet<int> paired, int model) => paired.Count == 0 || paired.Contains(model);
}
