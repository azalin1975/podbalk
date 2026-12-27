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

Same("beide in het oor", new ProximityPacket(PodState.AirPods5, new(80, false), new(80, false), new(null, false), true, true, null, Activity.Music) { LeftFirst = false },
    ProximityPacket.Parse(bothInEar));
var expected = new ProximityPacket(PodState.AirPods5, new(80, true), new(80, false), new(50, false), false, true, true, Activity.Music);
Same("rechts zendt", expected, ProximityPacket.Parse(rightSends)! with { LeftFirst = false });
Same("links zendt", expected, ProximityPacket.Parse(leftSends)! with { LeftFirst = false });
Same("leeg", null, ProximityPacket.Parse([]));
Same("ander signaal", null, ProximityPacket.Parse([0x10, 5, 1, 2, 3, 4, 5, 6, 7]));
static byte[] Changed(byte[] data, int index, byte value) => [.. data[..index], value, .. data[(index + 1)..]];
Same("deksel dicht", false, ProximityPacket.Parse(Changed(rightSends, 8, 0x1b))!.LidOpen);
Same("in gesprek", Activity.Call, ProximityPacket.Parse(Changed(rightSends, 10, 6))!.Activity);
Same("onbekende activiteit", Activity.Unknown, ProximityPacket.Parse(Changed(rightSends, 10, 0x42))!.Activity);
Same("zonder activiteit", Activity.Unknown, ProximityPacket.Parse(rightSends[..9])!.Activity);
Same("te kort", null, ProximityPacket.Parse(bothInEar[..8]));

var first = new PodState().Merge(ProximityPacket.Parse(rightSends)!, -50, At(0));
var later = first.Merge(ProximityPacket.Parse(bothInEar)!, -50, At(600));
Same("doosje onthouden", 50, later.Case.Level);
Same("tijdstip doosje", At(0), later.CaseSeen);
Same("doosje verouderd", false, later.CaseIsFresh(At(600)));
Same("oortjes vers", true, later.IsFresh(At(600)));
Same("deksel vers", true, first.Lid(At(5)));
Same("deksel verouderd", null, first.Lid(At(60)));
Same("deksel zonder oortje erin", null, later.Lid(At(600)));
Same("oude opslag", Activity.Unknown, System.Text.Json.JsonSerializer.Deserialize<PodState>("{\"Model\":8240}")!.Activity);
Same("andere AirPods", null, later.Merge(ProximityPacket.Parse(bothInEar)! with { Model = 1 }, -50, At(700)).Case.Level);
var stored = later with { Hours = new() { [NoiseMode.Anc] = 5.31 } };
var loaded = System.Text.Json.JsonSerializer.Deserialize<PodState>(System.Text.Json.JsonSerializer.Serialize(stored))!;
Same("opslaan en laden", stored, loaded with { Hours = stored.Hours });
Same<double?>("geleerde uren bewaard", 5.31, loaded.FullCharge(NoiseMode.Anc));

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

// Elke stand komt twee keer binnen; pas de tweede telt.
EarAction Ear(EarPause ear, int inEar, double seconds)
{
    var once = ear.Update(inEar, At(seconds));
    return once != EarAction.None ? once : ear.Update(inEar, At(seconds + 0.5));
}
var ear = new EarPause();
Same("begin", EarAction.None, Ear(ear, 2, 0));
Same("los signaal", EarAction.None, ear.Update(1, At(2)));
Same("weer gewoon", EarAction.None, Ear(ear, 2, 3));
Same("oortje uit", EarAction.Pause, Ear(ear, 1, 5));
ear.Paused(At(5));
Same("tweede uit", EarAction.Pause, Ear(ear, 0, 10));   // er speelt niets meer, dus Paused blijft uit
Same("één terug is niet genoeg", EarAction.None, Ear(ear, 1, 15));
Same("beide terug", EarAction.Resume, Ear(ear, 2, 20));
Same("blijft vragen tot het gelukt is", EarAction.Resume, Ear(ear, 2, 22));
ear.Forget();
Same("daarna rust", EarAction.None, Ear(ear, 2, 25));
Same("uit zonder muziek", EarAction.Pause, Ear(ear, 0, 30));
Same("niets te hervatten", EarAction.None, Ear(ear, 2, 35));
Same("uit na lange stilte", EarAction.None, Ear(ear, 0, 500));
var late = new EarPause();
Ear(late, 1, 0);
Same("één oortje uit", EarAction.Pause, Ear(late, 0, 5));
late.Paused(At(5));
Same("terug na lange stilte", EarAction.Resume, Ear(late, 1, 300));
Same("te laat", EarAction.None, Ear(late, 1, 700));

// Rechtstreeks: elke verandering komt één keer.
var direct = new EarPause();
Same("direct begin", EarAction.None, direct.UpdateDirect(2, At(0)));
Same("direct uit, lang later", EarAction.Pause, direct.UpdateDirect(1, At(600)));
direct.Paused(At(600));
Same("direct tweede uit", EarAction.Pause, direct.UpdateDirect(0, At(601)));
Same("direct één terug", EarAction.None, direct.UpdateDirect(1, At(610)));
Same("direct beide terug", EarAction.Resume, direct.UpdateDirect(2, At(612)));
direct.Forget();
direct.Restart();
Same("nieuwe verbinding pauzeert niet", EarAction.None, direct.UpdateDirect(0, At(700)));

// Voorbeeldsleutel uit de Bluetooth-specificatie (deel H, bijlage D.7); de tweede sleutel is verzonnen.
var encKey = Convert.FromHexString("00112233445566778899aabbccddeeff");
string KeyFile(string irk) => $$"""{"podbalk_sleutel":1,"irk":"{{irk}}","enc":"{{Convert.ToHexString(encKey)}}"}""";
var podKey = PodKey.Parse(KeyFile("9b7d390aa610103405adc857a33402ec"))!;
Same("eigen adres", true, podKey.Owns(0x7081940DFBAA));
Same("vreemd adres", false, podKey.Owns(0x7081940DFBAB));
byte[] Encrypted(byte[] data, params byte[] levels)
{
    using var aes = System.Security.Cryptography.Aes.Create();
    aes.Key = encKey;
    return [.. data[..11], .. aes.EncryptEcb([4, .. levels, .. new byte[12]], System.Security.Cryptography.PaddingMode.None)];
}
ProximityPacket Refined(byte[] data) => podKey.Refine(ProximityPacket.Parse(data)!, data);
string Levels(ProximityPacket p) => $"{p.Left.Level}{(p.Left.Charging ? "+" : "")} {p.Right.Level} {p.Case.Level} {p.Exact}";
Same("precies, rechts zendt", "87+ 84 53 True", Levels(Refined(Encrypted(rightSends, 84, 0xD7, 53))));
Same("precies, links zendt", "87+ 84 53 True", Levels(Refined(Encrypted(leftSends, 0xD7, 84, 53))));
Same("doosje onbekend", "81 83  True", Levels(Refined(Encrypted(bothInEar, 83, 81, 0xFF))));
Same("verkeerde sleutel", "80+ 80 50 False", Levels(Refined(Encrypted(rightSends, 12, 0xD7, 53))));
Same("kapot signaal", false, podKey.Refine(ProximityPacket.Parse(rightSends)!, rightSends[..20]).Exact);
foreach (var wrong in new[] { "", "[]", "{}", "geen json", KeyFile("00"), KeyFile("zz"), KeyFile("9b7d390aa610103405adc857a33402ec").Replace(":1,", ":2,") })
    Same($"geen sleutelbestand: {wrong}", null, PodKey.Parse(wrong));
var own = new SignalPicker();
Same("vreemde eerst", true, own.Accept(-40, At(0)));
Same("eigen, zwak", true, own.Accept(-90, At(1), isOwn: true));
Same("vreemde daarna", false, own.Accept(-40, At(300)));
Same("eigen lang weg", true, own.Accept(-40, At(700)));

// Pakketten zoals AirPods 5 ze op Linux stuurden; gelijk aan AapTest.kt.
static byte[] Hex(string text) => Convert.FromHexString(text.Replace(" ", ""));
static AapEvent? Aap_(string text) => Aap.Parse(Hex(text));
const string batteryPacket = "04 00 04 00 04 00 03 02 01 63 02 01 04 01 64 01 01 08 01 00 04 01";
Same<AapEvent?>("batterij", new AapEvent.Battery(new(100, true), new(99, false), null), Aap_(batteryPacket));
Same<AapEvent?>("modus", new AapEvent.Mode(NoiseMode.Transparency), Aap_("04 00 04 00 09 00 0d 03 00 00 00"));
Same<AapEvent?>("onbekende modus", null, Aap_("04 00 04 00 09 00 0d 09 00 00 00"));
Same<AapEvent?>("gespreksdetectie", new AapEvent.Conversation(false), Aap_("04 00 04 00 09 00 28 02 00 00 00"));
Same<AapEvent?>("adaptief", new AapEvent.AdaptiveLevel(50), Aap_("04 00 04 00 09 00 2e 32 00 00 00"));
Same<AapEvent?>("beide in", new AapEvent.InEar(2), Aap_("04 00 04 00 06 00 00 00"));
Same<AapEvent?>("een in", new AapEvent.InEar(1), Aap_("04 00 04 00 06 00 00 02"));
Same<AapEvent?>("praat", new AapEvent.Speech(true), Aap_("04 00 04 00 4b 00 02 00 01 01"));
Same<AapEvent?>("praat niet", new AapEvent.Speech(false), Aap_("04 00 04 00 4b 00 02 00 01 09"));
Same("modus zetten", "0400040009000D04000000", Convert.ToHexString(new AapCommand.SetMode(NoiseMode.Adaptive).Packet));
Same("gespreksdetectie aan", "04000400090028010000 00".Replace(" ", ""), Convert.ToHexString(new AapCommand.SetConversation(true).Packet));
Same("sleutel vragen", "0400040030000500", Convert.ToHexString(new AapCommand.RequestKeys().Packet));
var keysPacket = "04 00 04 00 31 00 02 01 00 10 00 000102030405060708090a0b0c0d0e0f 04 00 10 00 " + string.Concat(Enumerable.Repeat("aa", 16));
var directKeys = Aap_(keysPacket) as AapEvent.Keys;
Same("sleutels", "000102030405060708090a0b0c0d0e0f", directKeys?.Irk);
Same("sleutels bruikbaar", true, PodKey.Parse(directKeys!.Json) != null);
Same("sleutels niet in tekst", "Keys", directKeys.ToString());
var infoPacket = Hex("04 00 04 00 1d 00 02 d5 00 04 00").Concat(System.Text.Encoding.UTF8.GetBytes("AirPods\0A3439\0Apple Inc.\0SERIE\090.1\090.1\01.0.0\0x\0LINKS\0RECHTS\0rest")).ToArray();
var told = new DirectState(DirectStatus.Connected).Handle(Aap.Parse(infoPacket)!);
Same("gegevens", "model_number=A3439 firmware=90.1 serial=SERIE serial_left=LINKS serial_right=RECHTS", string.Join(" ", told.Details.Select(d => $"{d.Key}={d.Value}")));
Same("model uit gegevens", true, told.IsAirPods5);
Same("geen gegevens", "", string.Join("", new DirectState().Details));
foreach (var whole in new[] { Hex(batteryPacket), Hex(keysPacket), infoPacket })
    for (var size = 0; size < whole.Length; size++) Aap.Parse(whole.AsSpan(0, size));   // mag nooit een fout geven
for (var op = 0; op <= 0x60; op++)
    for (var size = 5; size < 14; size++)
        foreach (var fill in new byte[] { 0, 0xFF })
            Aap.Parse([.. new byte[] { 4, 0, 4, 0, (byte)op, 0 }.Concat(Enumerable.Repeat(fill, 12)).Take(size)]);
Same("eigen wijziging", true, told.Sent(new AapCommand.SetConversation(true)).Conversation);
Same("modus wacht op bevestiging", null, told.Sent(new AapCommand.SetMode(NoiseMode.Anc)).Mode);
Same<ulong?>("adres", 0x001122334455, Aap.Address(@"\\?\bthenum#{74ec2172-0bad-4d01-8f77-997b2be0722a}_vid&0001004c_pid&2030#8&1a2b3c4d&0&001122334455_c00000000#{6f0b2b0e-6c0a-4c55-9e0d-5a3b5c1f7a41}"));
Same<ulong?>("geen adres", null, Aap.Address(@"\\?\usb#vid_8087&pid_0026#5"));

var linkedState = later.Merge(new AapEvent.Battery(new(88, false), new(87, false), null), At(900));
Same("precies", "88 87 50 True", $"{linkedState.Left.Level} {linkedState.Right.Level} {linkedState.Case.Level} {linkedState.Exact}");
var detailed = linkedState.MergeDetails(ProximityPacket.Parse(rightSends)!, -50, At(901));
Same("signaal laat stand met rust", "88 87 50 True -50", $"{detailed.Left.Level} {detailed.Right.Level} {detailed.Case.Level} {detailed.Exact} {detailed.Rssi}");
Same("luistertijd met modus", (9, 9), linkedState.ListeningTime(NoiseMode.Anc));

static AapEvent.Battery Pods(int left, int right) => new(new(left, false), new(right, false), null);
var meter = new UsageMeter();
double? learned = null;
for (var percent = 80; percent >= 74; percent--) learned = meter.Sample(NoiseMode.Anc, Pods(percent, 90), At((80 - percent) * 180), 5);
Same<double?>("geleerd", 5, learned);   // 5% in 15 minuten is 5 uur per volle lading
Same<double?>("andere modus begint opnieuw", null, meter.Sample(NoiseMode.Off, Pods(73, 90), At(9999), 7));
var warn = new LowBattery();
string Warn(Reading? left, Reading? box = null, bool exact = true)
{
    var due = warn.Due(left, null, box, exact);
    warn.Told(due);
    return due.Count == 0 ? "-" : string.Join("+", due.Select(item => $"{item.Pod}{item.Level}"));
}
Same("één melding tot er geladen is", "- - left10 - - - - left9", string.Join(" ",
    new[] { (25, false), (11, false), (10, false), (9, false), (14, false), (8, false), (60, true), (9, false) }.Select(r => Warn(new(r.Item1, r.Item2)))));
Same("niet tijdens het laden of onbereikbaar", "-", Warn(null, new(3, true)));
Same("doosje", "case7", Warn(null, new(7, false)));
warn.Settings = new(Enabled: false, Pods: 40);
Same("uitgezet", "-", Warn(new(5, false)));
warn.Settings = new(Pods: 40, Case: 0);
Same("eigen grens", "left40", Warn(new(40, false), new(1, false)));
warn.Settings = new(Pods: 20);
string Both(int left, int right) => string.Join("+", warn.Due(new(left, false), new(right, false), null, true).Select(item => $"{item.Pod}{item.Level}"));
Same("oortjes apart gemeld", "left20 right20 left20+right20", $"{Both(20, 30)} {Both(30, 20)} {Both(20, 20)}");
string Load(params (string, int)[] saved) => $"{LowSettings.Load(true, name => saved.Where(s => s.Item1 == name).Select(s => (object?)s.Item2).FirstOrDefault())}";
Same("nog niets ingesteld", $"{new LowSettings()}", Load());
Same("grenzen van 1.4.0", $"{new LowSettings(true, 40, 30)}", Load(("left", 0), ("right", 40), ("case", 30)));
Same("nieuwe grens gaat voor", $"{new LowSettings(true, 5, 10)}", Load(("pods", 5), ("left", 50), ("right", 40)));
string Now(LowSettings settings, bool near, bool charging = false)
{
    warn.Settings = settings;
    var due = warn.DueNow(new PodState { Left = new(20, false), Right = new(60, false), Case = new(25, charging), Exact = true,
        Seen = near ? At(0) : At(-9999), CaseSeen = At(-9999) }, At(0));
    warn.Told(due);
    return due.Count == 0 ? "-" : string.Join("+", due.Select(item => $"{item.Pod}{item.Level}"));
}
Same("meteen na wijzigen", "- case25 - left20 case25", string.Join(" ", Now(new(Pods: 5, Case: 20), true), Now(new(Pods: 5, Case: 25), true),
    Now(new(Pods: 25, Case: 25), false), Now(new(Pods: 20, Case: 25), true), Now(new(Pods: 20, Case: 30), true, charging: true)));
warn.Settings = new(Pods: 5);
Same("precies bij 5%", "-", Warn(new(6, false)));
Same("per 10% bij een grens van 5%", "left10", Warn(new(10, false), exact: false));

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
Same("activiteit", "Speelt geluid af|–", nl.Activity(first, At(5)) + "|" + nl.Activity(first, At(600)));
Same("deksel", "Open|–", nl.Lid(first, At(5)) + "|" + nl.Lid(later, At(600)));
Same("leeftijd", "zojuist|5 min geleden|3 uur geleden|1 dag geleden|4 dagen geleden",
    string.Join("|", new[] { 0.5, 5, 180, 1500, 6000 }.Select(m => nl.Age(TimeSpan.FromMinutes(m)))));
foreach (var language in Texts.Languages)   // NotifyIcon staat hoogstens 127 tekens toe
    Same($"lengte bij de klok {language}", true, (new Texts(language).Tray(With(100) with { Case = new(100, false) }) + "\n" +
        new Texts(language).Format("last_seen", new Texts(language).Age(TimeSpan.FromDays(999)))).Length < 127);

Console.WriteLine(failures == 0 ? "Alle tests geslaagd" : $"{failures} fouten");
return failures;
