namespace Podbalk.Core;

public enum EarAction { None, Pause, Resume }

/// <summary>
/// Beslist wanneer de muziek pauzeert of verdergaat, op basis van het aantal oortjes in het oor.
/// Gelijk aan on_ear van de Ubuntu-dienst, maar het signaal kan hier haperen of een tijd wegblijven.
/// </summary>
public class EarPause
{
    /// <summary>Na zo'n stilte weten we niet wat er tussendoor gebeurde, dus dan pauzeren we niet.</summary>
    static readonly TimeSpan Gap = TimeSpan.FromMinutes(1);
    /// <summary>Daarna begint de muziek niet meer vanzelf.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromMinutes(10);

    int? count;
    int candidate = -1, before, resumeAt;
    DateTimeOffset seen, pausedAt = DateTimeOffset.MinValue;

    public bool Waiting(DateTimeOffset now) => now - pausedAt < Patience;

    public EarAction Update(int inEar, DateTimeOffset now)
    {
        if (now - seen > Gap) count = null;
        seen = now;
        // Eén afwijkend signaal telt niet: beide oortjes zenden uit en lopen soms even uiteen.
        if (inEar != candidate)
        {
            candidate = inEar;
            return EarAction.None;
        }
        return Decide(inEar, now);
    }

    /// <summary>De AirPods melden een verandering zelf, precies één keer: die telt dus meteen, ook na een lange stilte.</summary>
    public EarAction UpdateDirect(int inEar, DateTimeOffset now)
    {
        (candidate, seen) = (inEar, now);
        return Decide(inEar, now);
    }

    /// <summary>Een nieuwe verbinding: wat er daarvoor gold, zegt niets over nu.</summary>
    public void Restart() => count = null;

    EarAction Decide(int inEar, DateTimeOffset now)
    {
        var previous = count;
        count = inEar;
        if (inEar < previous)
        {
            before = previous.Value;
            return EarAction.Pause;
        }
        return Waiting(now) && inEar >= resumeAt ? EarAction.Resume : EarAction.None;
    }

    /// <summary>Er is echt iets gepauzeerd; pas dan valt er later iets te hervatten.</summary>
    public void Paused(DateTimeOffset now) => (resumeAt, pausedAt) = (before, now);

    public void Forget() => pausedAt = DateTimeOffset.MinValue;
}
