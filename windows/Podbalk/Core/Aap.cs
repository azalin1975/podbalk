using System.Text;

namespace Podbalk.Core;

public enum NoiseMode { Off = 1, Anc = 2, Transparency = 3, Adaptive = 4 }

/// <summary>Een bericht van de AirPods over de rechtstreekse verbinding.</summary>
public abstract record AapEvent
{
    /// <summary>null betekent: niet bereikbaar, bijvoorbeeld het doosje als er geen oortje in ligt.</summary>
    public sealed record Battery(Reading? Left, Reading? Right, Reading? Case) : AapEvent;
    public sealed record InEar(int Count) : AapEvent;
    public sealed record Mode(NoiseMode Value) : AapEvent;
    public sealed record Conversation(bool On) : AapEvent;
    public sealed record AdaptiveLevel(int Level) : AapEvent;
    public sealed record Speech(bool Speaking) : AapEvent;
    public sealed record Info(string[] Texts) : AapEvent;
    /// <summary>Dezelfde vorm als het sleutelbestand van Ubuntu en Android.</summary>
    public sealed record Keys(string Irk, string Enc) : AapEvent
    {
        public string Json => $$"""{"podbalk_sleutel": 1, "irk": "{{Irk}}", "enc": "{{Enc}}"}""";
        public override string ToString() => "Keys";   // nooit in een logboek
    }
}

public abstract record AapCommand(byte[] Packet)
{
    public sealed record SetMode(NoiseMode Value) : AapCommand(Aap.Control(Aap.Mode, (int)Value));
    public sealed record SetConversation(bool On) : AapCommand(Aap.Control(Aap.Conversation, On ? 1 : 2));
    public sealed record SetAdaptiveLevel(int Level) : AapCommand(Aap.Control(Aap.AdaptiveLevel, Level));
    public sealed record RequestKeys() : AapCommand([4, 0, 4, 0, 0x30, 0, 5, 0]);
}

/// <summary>Apples accessoireprotocol, gelijk aan Aap.kt van de Android-app en podbalkd.py op Ubuntu.</summary>
public static class Aap
{
    public const int Mode = 0x0D, Conversation = 0x28, AdaptiveLevel = 0x2E;
    public static readonly byte[] Handshake = [0, 0, 4, 0, 1, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    public static readonly byte[] Features = [4, 0, 4, 0, 0x4D, 0, 0xFF, 0, 0, 0, 0, 0, 0, 0];
    public static readonly byte[] Notifications = [4, 0, 4, 0, 0x0F, 0, 0xFF, 0xFF, 0xFF, 0xFF];

    public static byte[] Control(int id, int value) => [4, 0, 4, 0, 9, 0, (byte)id, (byte)value, 0, 0, 0];

    public static AapEvent? Parse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 8 || !packet.StartsWith((ReadOnlySpan<byte>)[4, 0, 4, 0])) return null;
        switch (packet[4] | packet[5] << 8)
        {
            case 0x04:
                var readings = new Dictionary<int, Reading>();
                for (var at = 7; at + 5 <= packet.Length && at < 7 + packet[6] * 5; at += 5)
                    // status: 1 = laadt, 2 = laadt niet, 4 = niet bereikbaar
                    if (packet[at + 3] is 1 or 2 && packet[at + 2] <= 100)
                        readings[packet[at]] = new(packet[at + 2], packet[at + 3] == 1);
                return new AapEvent.Battery(readings.GetValueOrDefault(4), readings.GetValueOrDefault(2), readings.GetValueOrDefault(8));
            case 0x06:
                return new AapEvent.InEar((packet[6] == 0 ? 1 : 0) + (packet[7] == 0 ? 1 : 0));
            case 0x09:
                return packet[6] switch
                {
                    Mode when Enum.IsDefined((NoiseMode)packet[7]) => new AapEvent.Mode((NoiseMode)packet[7]),
                    Conversation => new AapEvent.Conversation(packet[7] == 1),
                    AdaptiveLevel => new AapEvent.AdaptiveLevel(packet[7]),
                    _ => null,
                };
            case 0x4B:
                return packet.Length > 9 ? new AapEvent.Speech(packet[9] <= 2) : null;
            case 0x1D:
                // 5 bytes kop, daarna teksten die elk met een nulbyte eindigen
                return packet.Length > 11 ? new AapEvent.Info([.. Encoding.UTF8.GetString(packet[11..]).Split('\0').Take(10)]) : null;
            case 0x31:
                // aantal, en per sleutel: soort, 0, lengte, 0 en de sleutel zelf
                string? irk = null, enc = null;
                for (int i = 0, at = 7; i < packet[6] && at + 4 <= packet.Length; i++)
                {
                    var end = at + 4 + packet[at + 2];
                    if (end > packet.Length) break;
                    if (end - at == 20 && packet[at] == 1) irk = Convert.ToHexStringLower(packet[(at + 4)..end]);
                    if (end - at == 20 && packet[at] == 4) enc = Convert.ToHexStringLower(packet[(at + 4)..end]);
                    at = end;
                }
                return irk != null && enc != null ? new AapEvent.Keys(irk, enc) : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Het Bluetooth-adres uit de naam die Windows het onderdeel geeft:
    /// \\?\bthenum#{74ec2172-…}_vid&amp;…#8&amp;1a2b3c4d&amp;0&amp;001122334455_c00000000#{…}
    /// </summary>
    public static ulong? Address(string path) =>
        System.Text.RegularExpressions.Regex.Match(path, "&([0-9a-f]{12})_c[0-9a-f]{8}#", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            is { Success: true } match ? Convert.ToUInt64(match.Groups[1].Value, 16) : null;
}

public enum DirectStatus
{
    /// <summary>De driver is er niet; dan toont Podbalk de bediening niet.</summary>
    NoDriver,
    Idle, Connecting, Connected, Failed, Denied,
}

/// <summary>Stand van de rechtstreekse verbinding, gelijk aan Direct.State van de Android-app.</summary>
public record DirectState(DirectStatus Status = DirectStatus.NoDriver, string? Error = null)
{
    public NoiseMode? Mode { get; init; }
    public bool Conversation { get; init; }
    public int? AdaptiveLevel { get; init; }
    public int? InEar { get; init; }
    public bool Speaking { get; init; }
    public string[] Info { get; init; } = [];
    public bool Connected => Status == DirectStatus.Connected;

    public DirectState Handle(AapEvent message) => message switch
    {
        AapEvent.Mode mode => this with { Mode = mode.Value },
        AapEvent.Conversation conversation => this with { Conversation = conversation.On },
        AapEvent.AdaptiveLevel level => this with { AdaptiveLevel = level.Level },
        AapEvent.InEar ear => this with { InEar = ear.Count },
        AapEvent.Speech speech => this with { Speaking = speech.Speaking },
        AapEvent.Info info => this with { Info = info.Texts },
        _ => this,
    };

    /// <summary>Een moduswissel bevestigen de AirPods zelf; de andere twee niet (getest op AirPods 5).</summary>
    public DirectState Sent(AapCommand command) => command switch
    {
        AapCommand.SetConversation conversation => this with { Conversation = conversation.On },
        AapCommand.SetAdaptiveLevel level => this with { AdaptiveLevel = level.Level },
        _ => this,
    };

    /// <summary>Tekstsleutel en waarde van de gegevens die de AirPods over zichzelf geven.</summary>
    public IEnumerable<(string Key, string Value)> Details =>
        from item in new[] { ("model_number", 1), ("firmware", 4), ("serial", 3), ("serial_left", 8), ("serial_right", 9) }
        where Info.Length > item.Item2 && !string.IsNullOrWhiteSpace(Info[item.Item2])
        select (item.Item1, Info[item.Item2]);

    public bool IsAirPods5 => Info.Length > 1 && Info[1] is "A3439" or "A3440" or "A3441";
}
