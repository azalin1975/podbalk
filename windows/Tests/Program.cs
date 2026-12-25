using System.Text.RegularExpressions;
using Podbalk.Core;

// Signalen van echte AirPods 5, gelijk aan ProximityPacketTest.kt; het versleutelde deel is vervangen door nullen.
static byte[] Packet(string hex) => [.. Convert.FromHexString(hex.Replace(" ", "")), .. new byte[16]];
var bothInEar = Packet("07 19 01 30 20 0b 88 8f 13 00 05");
var rightSends = Packet("07 19 01 30 20 13 88 a5 13 00 05");
var leftSends = Packet("07 19 01 30 20 73 88 95 53 00 05");
var start = DateTimeOffset.UnixEpoch.AddYears(50);
DateTimeOffset At(double seconds) => start.AddSeconds(seconds);
var failures = 0;
void Same<T>(string what, T expected, T actual)
{
    if (EqualityComparer<T>.Default.Equals(expected, actual)) return;
    failures++;
    Console.WriteLine($"FOUT {what}: verwacht {expected}, kreeg {actual}");
}

Same("beide in het oor", new ProximityPacket(PodState.AirPods5, new(80, false), new(80, false), new(null, false), true, true),
    ProximityPacket.Parse(bothInEar));
var expected = new ProximityPacket(PodState.AirPods5, new(80, true), new(80, false), new(50, false), false, true);
Same("rechts zendt", expected, ProximityPacket.Parse(rightSends));
Same("links zendt", expected, ProximityPacket.Parse(leftSends));
Same("leeg", null, ProximityPacket.Parse([]));
Same("ander signaal", null, ProximityPacket.Parse([0x10, 5, 1, 2, 3, 4, 5, 6, 7]));
Same("te kort", null, ProximityPacket.Parse(bothInEar[..8]));

var first = new PodState().Merge(ProximityPacket.Parse(rightSends)!, -50, At(0));
var later = first.Merge(ProximityPacket.Parse(bothInEar)!, -50, At(600));
Same("doosje onthouden", 50, later.Case.Level);
Same("tijdstip doosje", At(0), later.CaseSeen);
Same("doosje verouderd", false, later.CaseIsFresh(At(600)));
Same("oortjes vers", true, later.IsFresh(At(600)));
Same("andere AirPods", null, later.Merge(ProximityPacket.Parse(bothInEar)! with { Model = 1 }, -50, At(700)).Case.Level);
Same("opslaan en laden", later, System.Text.Json.JsonSerializer.Deserialize<PodState>(System.Text.Json.JsonSerializer.Serialize(later)));

PodState With(int? level) => new() { Model = PodState.AirPods5, Left = new(level, false), Right = new(100, false) };
Same("100%", (10, 14), With(100).ListeningTime());
Same("80%", (8, 11), With(80).ListeningTime());
Same("0%", (0, 0), With(0).ListeningTime());
Same("ander model", null, (With(80) with { Model = 1 }).ListeningTime());
Same("niets bekend", null, new PodState { Model = PodState.AirPods5 }.ListeningTime());

var picker = new SignalPicker();
Same("te zwak", false, picker.Accept(-95, At(0)));
Same("sterk", true, picker.Accept(-45, At(100)));
Same("ander oortje", true, picker.Accept(-68, At(101)));
Same("weer sterk", true, picker.Accept(-45, At(102)));
Same("andere AirPods in de buurt", false, picker.Accept(-80, At(103)));
Same("na stilte", true, picker.Accept(-80, At(160)));

var paired = PairedModels.Parse(["{0000110b-0000-1000-8000-00805f9b34fb}_VID&0001004c_PID&2030", "Dev_001122334455",
    "{0000110b-0000-1000-8000-00805f9b34fb}_VID&00010075_PID&a013", "{0000110b-0000-1000-8000-00805f9b34fb}_VID&0001004C_PID&7805"]);
Same("gekoppeld model", "2030", string.Join(",", paired.Select(m => m.ToString("x"))));
Same("eigen model", true, paired.Accepts(PodState.AirPods5));
Same("vreemd model", false, paired.Accepts(0x2024));
Same("niets gekoppeld", true, new HashSet<int>().Accepts(0x2024));

foreach (var (key, values) in Texts.Table)
{
    Same($"talen van {key}", string.Join(",", Texts.Languages), string.Join(",", values.Keys));
    static string Holes(string text) => string.Join("", Regex.Matches(text, @"\{\d\}").Select(m => m.Value).Order());
    foreach (var (language, text) in values)
    {
        Same($"invulplekken {key} {language}", Holes(values["nl"]), Holes(text));
        Same($"leeg {key} {language}", false, string.IsNullOrWhiteSpace(text));
    }
}
var nl = new Texts("nl");
Same("terugval", "en", new Texts("ja").Language);
Same("bereik", "Nog ongeveer 4 tot 5,5 uur luisteren", nl.ListeningTime(With(80)));
Same("bijna leeg", "Nog minder dan een half uur luisteren", nl.ListeningTime(With(0)));
Same("duits", "Noch etwa 4 bis 5,5 Stunden Wiedergabe", new Texts("de").ListeningTime(With(80)));
Same("ontbrekend oortje", "L –  R 80%  Doosje 50%", nl.Tray(later with { Left = Reading.Unknown }));
Same("leeftijd", "zojuist|5 min geleden|3 uur geleden|1 dag geleden|4 dagen geleden",
    string.Join("|", new[] { 0.5, 5, 180, 1500, 6000 }.Select(m => nl.Age(TimeSpan.FromMinutes(m)))));
foreach (var language in Texts.Languages)   // NotifyIcon staat hoogstens 127 tekens toe
    Same($"lengte bij de klok {language}", true, (new Texts(language).Tray(With(100) with { Case = new(100, false) }) + "\n" +
        new Texts(language).Format("last_seen", new Texts(language).Age(TimeSpan.FromDays(999)))).Length < 127);

Console.WriteLine(failures == 0 ? "Alle tests geslaagd" : $"{failures} fouten");
return failures;
