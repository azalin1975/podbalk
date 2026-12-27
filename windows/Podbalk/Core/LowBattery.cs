namespace Podbalk.Core;

/// <summary>Grenzen in procenten; 0 is geen melding voor dat onderdeel.</summary>
public record LowSettings(bool Enabled = true, int Left = 10, int Right = 10, int Case = 10)
{
    /// <summary>Ook de sleutels van hun namen in teksten.json.</summary>
    public static readonly string[] Pods = ["left", "right", "case"];
    public static readonly int[] Choices = [0, 5, 10, 15, 20, 25, 30, 40, 50];

    public int Limit(string pod) => pod switch { "left" => Left, "right" => Right, _ => Case };
    public LowSettings With(string pod, int limit) => pod switch
    {
        "left" => this with { Left = limit },
        "right" => this with { Right = limit },
        _ => this with { Case = limit },
    };
}

/// <summary>Meldt per oortje en voor het doosje één keer dat de batterij bijna leeg is, net als op Ubuntu en Android.</summary>
public class LowBattery
{
    const int Margin = 5;   // zoveel punten boven de grens mag er later weer een melding komen
    readonly HashSet<string> warned = [];
    LowSettings settings = new();

    public LowSettings Settings
    {
        get => settings;
        set
        {
            warned.RemoveWhere(pod => settings.Limit(pod) != value.Limit(pod));   // een nieuwe grens begint opnieuw
            settings = value;
        }
    }

    /// <summary>Wat er gemeld moet worden. Alleen met metingen van dit moment; wat niet bereikbaar is, is null.</summary>
    public List<(string Pod, int Level)> Due(Reading? left, Reading? right, Reading? box, bool exact)
    {
        var due = new List<(string, int)>();
        foreach (var (pod, reading) in LowSettings.Pods.Zip([left, right, box]))
        {
            if (reading?.Level is not { } level) continue;
            var chosen = settings.Limit(pod);
            // Zonder sleutel of driver meet Podbalk per 10%; een lagere grens zou pas bij 0% melden.
            var limit = exact || chosen == 0 ? chosen : Math.Max(chosen, 10);
            if (level >= limit + Margin) warned.Remove(pod);
            else if (settings.Enabled && limit > 0 && level <= limit && !reading.Charging && !warned.Contains(pod)) due.Add((pod, level));
        }
        return due;
    }

    public void Told(List<(string Pod, int Level)> due) => warned.UnionWith(due.Select(item => item.Pod));
}
