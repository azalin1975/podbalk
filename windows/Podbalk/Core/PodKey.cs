using System.Security.Cryptography;
using System.Text.Json;

namespace Podbalk.Core;

/// <summary>
/// De sleutels van de AirPods, opgeslagen door Podbalk op Ubuntu. Irk herkent het wisselende Bluetooth-adres,
/// Enc ontsleutelt het laatste deel van het signaal, met de batterij per 1%.
/// </summary>
public sealed class PodKey
{
    readonly byte[] irk, enc;

    PodKey(byte[] irk, byte[] enc) => (this.irk, this.enc) = (irk, enc);

    /// <summary>Geeft null als dit geen sleutelbestand van Podbalk is.</summary>
    public static PodKey? Parse(string json)
    {
        try
        {
            using var file = JsonDocument.Parse(json);
            var root = file.RootElement;
            if (root.GetProperty("podbalk_sleutel").GetInt32() != 1) return null;
            byte[] Key(string name) => Convert.FromHexString(root.GetProperty(name).GetString() ?? "");
            var key = new PodKey(Key("irk"), Key("enc"));
            return key.irk.Length == 16 && key.enc.Length == 16 ? key : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Hoort dit wisselende adres bij deze AirPods? Functie ah uit de Bluetooth-specificatie.</summary>
    public bool Owns(ulong address)
    {
        var block = new byte[16];
        for (var i = 0; i < 3; i++) block[13 + i] = (byte)(address >> (40 - 8 * i));
        var hash = Aes([.. irk.Reverse()]).EncryptEcb(block, PaddingMode.None);
        return (ulong)(hash[13] << 16 | hash[14] << 8 | hash[15]) == (address & 0xFFFFFF);
    }

    /// <summary>
    /// Vult de precieze standen in. Volgorde na het ontsleutelen: de zender zelf, het andere oortje, het doosje;
    /// het hoogste bit is opladen en 127 is onbekend. Past een stand niet bij het open deel, dan klopt de sleutel
    /// niet meer en blijft het hele signaal per 10%.
    /// </summary>
    public ProximityPacket Refine(ProximityPacket packet, byte[] data)
    {
        if (data.Length != 27) return packet;
        var plain = Aes(enc).DecryptEcb(data.AsSpan(11, 16), PaddingMode.None);
        var fits = true;
        Reading Exact(Reading coarse, byte value)
        {
            if (coarse.Level is not { } rounded) return coarse;
            var level = value & 0x7F;
            if (level > 100 || Math.Abs(level - rounded) > 10) fits = false;
            return coarse with { Level = level };
        }
        var refined = packet with
        {
            Left = Exact(packet.Left, plain[packet.LeftFirst ? 1 : 2]),
            Right = Exact(packet.Right, plain[packet.LeftFirst ? 2 : 1]),
            Case = Exact(packet.Case, plain[3]),
            Exact = true,
        };
        return fits ? refined : packet;
    }

    static Aes Aes(byte[] key)
    {
        var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        return aes;
    }
}
