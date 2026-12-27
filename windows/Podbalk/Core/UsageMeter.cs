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
