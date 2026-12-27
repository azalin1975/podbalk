namespace Podbalk.Core;

/// <summary>Grenzen in procenten, één voor beide oortjes en één voor het doosje; 0 is geen melding.</summary>
public record LowSettings(bool Enabled = true, int Pods = LowSettings.Default, int Case = LowSettings.Default)
{
    public const int Default = 10;
    public static readonly int[] Choices = [0, 5, 10, 15, 20, 25, 30, 40, 50];

    public int Limit(string pod) => pod == "case" ? Case : Pods;

    /// <summary>
    /// Leest opgeslagen waarden. Tot en met 1.4.0 hadden links en rechts een eigen grens; de hoogste telt, dan komt de melding nooit later.
    /// </summary>
    public static LowSettings Load(bool enabled, Func<string, object?> read)
    {
        int? Read(string name) => read(name) is int limit && Choices.Contains(limit) ? limit : null;
        return new(enabled, Read("pods") ?? Math.Max(Read("left") ?? Default, Read("right") ?? Default), Read("case") ?? Default);
    }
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
        foreach (var (pod, reading) in new[] { "left", "right", "case" }.Zip([left, right, box]))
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

    /// <summary>
    /// Na een andere instelling: de stand die in het venster staat. Een nieuwe meting kan lang duren, vooral van het doosje,
    /// dat zich alleen meldt met een oortje erin. Daarvan telt dus ook de laatst bekende stand.
    /// </summary>
    public List<(string Pod, int Level)> DueNow(PodState state, DateTimeOffset now)
    {
        var near = state.IsFresh(now);
        return Due(near ? state.Left : null, near ? state.Right : null,
            state.Case with { Charging = state.Case.Charging && state.CaseIsFresh(now) }, state.Exact);
    }

    public void Told(List<(string Pod, int Level)> due) => warned.UnionWith(due.Select(item => item.Pod));
}
