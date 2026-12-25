using System.Globalization;
using System.Text.Json;

namespace Podbalk.Core;

/// <summary>Teksten uit teksten.json in de taal van Windows; andere talen vallen terug op Engels.</summary>
public class Texts
{
    public static readonly string[] Languages = ["nl", "en", "de", "fr", "es"];
    static readonly Dictionary<string, Dictionary<string, string>> All = Load();

    public string Language { get; }
    readonly CultureInfo culture;

    public Texts(string language)
    {
        Language = Languages.Contains(language) ? language : "en";
        culture = CultureInfo.GetCultureInfo(Language);
    }

    public static IReadOnlyDictionary<string, Dictionary<string, string>> Table => All;
    public string Website => "https://azalin1975.github.io/podbalk-public/" + (Language == "nl" ? "" : Language + "/");
    public string this[string key] => All[key][Language];
    public string Format(string key, params object[] values) => string.Format(culture, this[key], values);

    static Dictionary<string, Dictionary<string, string>> Load()
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream("teksten.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }

    public static string Percent(int? level) => level is { } value ? $"{value}%" : "–";

    public string Age(TimeSpan age) =>
        age.TotalMinutes < 2 ? this["just_now"] :
        age.TotalHours < 1 ? Format("minutes_ago", (int)age.TotalMinutes) :
        age.TotalDays < 1 ? Format("hours_ago", (int)age.TotalHours) :
        age.TotalDays < 2 ? this["day_ago"] : Format("days_ago", (int)age.TotalDays);

    public string Model(int model) => model == PodState.AirPods5 ? this["model_airpods_5"] : "AirPods";

    public string Activity(PodState state, DateTimeOffset now) => !state.IsFresh(now) ? "–" : state.Activity switch
    {
        Core.Activity.Disconnected => this["activity_disconnected"],
        Core.Activity.Idle => this["activity_idle"],
        Core.Activity.Music => this["activity_music"],
        Core.Activity.Call or Core.Activity.HangingUp => this["activity_call"],
        Core.Activity.Ringing => this["activity_ringing"],
        _ => "–",
    };

    public string Lid(PodState state, DateTimeOffset now) => state.Lid(now) is { } open ? this[open ? "lid_open" : "lid_closed"] : "–";

    public string? ListeningTime(PodState state, NoiseMode? mode = null)
    {
        if (state.ListeningTime(mode) is not var (from, to)) return null;
        if (to <= 1) return this["less_than_half_hour"];
        object Hours(int halves) => halves / 2.0;
        var hours = from == to ? Format("hours", Hours(from)) : Format("hours", Format("range", Hours(from), Hours(to)));
        return Format("time_left", hours);
    }

    public static string ModeKey(NoiseMode mode) => "mode_" + mode.ToString().ToLowerInvariant();

    public string FullCharge(PodState state, NoiseMode mode) => Format("source", Format("hours", Math.Round(state.FullCharge(mode), 1)),
        this[state.Hours.ContainsKey(mode) ? "source_measured" : mode is NoiseMode.Off or NoiseMode.Anc ? "source_apple" : "source_estimate"]);

    /// <summary>Links en rechts staan er altijd allebei in, ook als er één ontbreekt.</summary>
    public string Tray(PodState state) =>
        Format("tray", Percent(state.Left.Level), Percent(state.Right.Level), Percent(state.Case.Level));
}
