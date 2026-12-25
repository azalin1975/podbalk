namespace Podbalk.Core;

/// <summary>Wat we het laatst van de AirPods weten. Gelijk aan PodState.kt van de Android-app.</summary>
public record PodState
{
    public const int AirPods5 = 0x2030;
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(3), LidFresh = TimeSpan.FromSeconds(30);

    public int Model { get; init; }
    public Reading Left { get; init; } = Reading.Unknown;
    public Reading Right { get; init; } = Reading.Unknown;
    public Reading Case { get; init; } = Reading.Unknown;
    public bool LeftInEar { get; init; }
    public bool RightInEar { get; init; }
    public bool? LidOpen { get; init; }
    public Activity Activity { get; init; } = Activity.Unknown;
    public DateTimeOffset? Seen { get; init; }
    public DateTimeOffset? CaseSeen { get; init; }
    public int Rssi { get; init; }
    public bool Exact { get; init; }

    public PodState Merge(ProximityPacket packet, int rssi, DateTimeOffset now)
    {
        var caseKnown = packet.Case.Level != null;
        // Een ander model zijn andere AirPods: dan geldt de oude doosjesstand niet meer.
        var sameModel = packet.Model == Model;
        return new PodState
        {
            Model = packet.Model,
            Left = packet.Left,
            Right = packet.Right,
            Case = caseKnown ? packet.Case : sameModel ? Case with { Charging = false } : Reading.Unknown,
            LeftInEar = packet.LeftInEar,
            RightInEar = packet.RightInEar,
            LidOpen = packet.LidOpen,
            Activity = packet.Activity,
            Seen = now,
            CaseSeen = caseKnown ? now : sameModel ? CaseSeen : null,
            Rssi = rssi,
            Exact = packet.Exact,
        };
    }

    public bool IsFresh(DateTimeOffset now) => Seen is { } seen && now - seen < Fresh;
    public int InEar => (LeftInEar ? 1 : 0) + (RightInEar ? 1 : 0);
    public bool CaseIsFresh(DateTimeOffset now) => CaseSeen is { } seen && now - seen < Fresh;

    /// <summary>Met het deksel dicht zwijgen de AirPods al snel, dus een oudere stand zegt niets.</summary>
    public bool? Lid(DateTimeOffset now) => Seen is { } seen && now - seen < LidFresh ? LidOpen : null;

    /// <summary>
    /// Luistertijd in halve uren. Windows kan de geluidsmodus niet uitlezen, dus altijd een bereik:
    /// van ruisonderdrukking (5 uur) tot alles uit (7 uur), volgens Apple.
    /// </summary>
    public (int From, int To)? ListeningTime()
    {
        if (Model != AirPods5) return null;
        var levels = new[] { Left, Right }.Where(r => !r.Charging && r.Level != null).Select(r => r.Level!.Value).ToList();
        if (levels.Count == 0) return null;
        int Halves(double hours) => (int)Math.Floor(levels.Min() * hours / 100 * 2 + 0.5);
        return (Halves(5), Halves(7));
    }
}

/// <summary>Kiest tussen signalen: de sterkste zender wint, tenzij die een tijdje stil is.</summary>
public class SignalPicker
{
    // Op de achtergrond luisteren we eens per halve minuut; de keuze moet die pauze overleven.
    static readonly TimeSpan Hold = TimeSpan.FromSeconds(45);
    // Zijn de eigen AirPods zelf herkend, dan tellen andere zo lang niet mee.
    static readonly TimeSpan OwnHold = TimeSpan.FromMinutes(10);
    int last = int.MinValue / 2;
    DateTimeOffset time = DateTimeOffset.MinValue, own = DateTimeOffset.MinValue;

    /// <param name="isOwn">Met de sleutel herkend als de eigen AirPods.</param>
    public bool Accept(int rssi, DateTimeOffset now, bool isOwn = false)
    {
        if (isOwn)
        {
            own = now;
            return true;
        }
        if (now - own < OwnHold) return false;
        if (rssi < -85) return false;
        // Beide oortjes zenden uit met iets andere sterkte; die marge laten we toe.
        if (now - time < Hold && rssi < last - 25) return false;
        last = rssi;
        time = now;
        return true;
    }
}
