namespace Podbalk.Core;

/// <summary>Stand van één oortje of het doosje; Level is null als die niet is meegezonden.</summary>
public record Reading(int? Level, bool Charging)
{
    public static readonly Reading Unknown = new(null, false);
}

/// <summary>
/// Het open deel van het Bluetooth-signaal dat AirPods uitzenden (Apple, type 0x07).
/// Elk oortje zendt zelf uit en beschrijft zichzelf eerst, dus links en rechts kunnen omgedraaid zijn.
/// Gelijk aan ProximityPacket.kt van de Android-app.
/// </summary>
public record ProximityPacket(int Model, Reading Left, Reading Right, Reading Case, bool LeftInEar, bool RightInEar)
{
    public const ushort Apple = 0x004C;

    public static ProximityPacket? Parse(byte[] data)
    {
        if (data.Length < 9 || data[0] != 0x07 || data[1] != 0x19 || data[2] != 0x01) return null;
        int status = data[5], battery = data[6], flags = data[7] >> 4;
        var flipped = (status & 0x20) == 0;
        var senderInCase = (status & 0x40) != 0;
        // Per 10%; 0..10 is geldig, 15 betekent onbekend.
        int? Level(int nibble) => nibble <= 10 ? nibble * 10 : null;
        Reading Pod(bool first) => new(Level(first ? battery >> 4 : battery & 0x0F), (flags & (first ? 0b10 : 0b01)) != 0);
        var earFlipped = flipped != senderInCase;
        return new ProximityPacket(
            data[3] | data[4] << 8,
            Pod(flipped),
            Pod(!flipped),
            new Reading(Level(data[7] & 0x0F), (flags & 0b100) != 0),
            (status & (earFlipped ? 0x08 : 0x02)) != 0,
            (status & (earFlipped ? 0x02 : 0x08)) != 0);
    }
}
