namespace Podbalk.Core;

/// <summary>Leert per geluidsmodus hoeveel uur een volle lading meegaat, gelijk aan UsageMeter.kt.</summary>
public class UsageMeter
{
    const int LearnDrop = 5;   // procentpunten verbruik per meting
    (NoiseMode Mode, bool Left, bool Right)? key;
    int last;
    (DateTimeOffset Time, int Level)? start;

    /// <summary>Na een pauze of onderbreking telt de verstreken tijd niet mee.</summary>
    public void Reset() => (key, start) = (null, null);

    /// <summary>Verwerkt een batterijstand tijdens het luisteren; geeft de nieuwe uren als er iets geleerd is.</summary>
    public double? Sample(NoiseMode mode, AapEvent.Battery battery, DateTimeOffset now, double known)
    {
        static int? InUse(Reading? pod) => pod is { Charging: false } ? pod.Level : null;
        int? left = InUse(battery.Left), right = InUse(battery.Right);
        if ((left ?? right) == null)
        {
            Reset();
            return null;
        }
        var lowest = Math.Min(left ?? 100, right ?? 100);
        var current = (mode, left != null, right != null);
        if (current != key || lowest > last)
        {
            (key, last, start) = (current, lowest, null);
            return null;
        }
        if (lowest == last) return null;
        last = lowest;
        // Begin te meten op het moment dat de stand net een procent is gezakt.
        if (start is not var (since, level))
        {
            start = (now, lowest);
            return null;
        }
        if (level - lowest < LearnDrop) return null;
        start = (now, lowest);
        var measured = Math.Clamp((now - since).TotalHours * 100 / (level - lowest), 1, 15);
        return Math.Round(known * 0.7 + measured * 0.3, 2);
    }
}

/// <summary>Waarschuwt één keer bij 20% en één keer bij 10%, net als op Ubuntu.</summary>
public class LowBattery
{
    static readonly int[] Limits = [20, 10];
    readonly HashSet<int> warned = [];

    /// <summary>Geeft de stand terug als het tijd is voor een melding.</summary>
    public int? Update(AapEvent.Battery battery)
    {
        var levels = new[] { battery.Left, battery.Right }.Where(pod => pod is { Charging: false, Level: not null }).ToList();
        if (levels.Count == 0) return null;
        var lowest = levels.Min(pod => pod!.Level!.Value);
        warned.RemoveWhere(limit => lowest > limit);
        var crossed = Limits.Count(limit => lowest <= limit && warned.Add(limit));
        return crossed > 0 ? lowest : null;
    }
}
