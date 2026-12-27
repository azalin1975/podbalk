using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Podbalk leeft in het pictogram bij de klok; het venster sluiten verbergt het alleen.</summary>
sealed class App : Application
{
    public static readonly string Version =
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    public static readonly BitmapFrame Icon = LoadIcon();

    readonly Texts texts = new(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
    readonly Scanner scanner = new();
    readonly Media media = new();
    readonly EarPause ear = new();
    readonly Direct link = new();
    readonly Ducking ducking = new();
    readonly UsageMeter usage = new();
    readonly LowBattery low = new();
    DirectState direct = new();
    bool playing, fetching;
    MainWindow window = null!;
    Tray tray = null!;
    PodState state = Storage.Load(), saved = new();
    BluetoothStatus bluetooth = BluetoothStatus.On;
    bool told, quitting, following, busy, askingLow;
    DateTimeOffset lowAsked;
    int? earsWaiting;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--beelden", var folder]) return Pictures.Make(folder);
        if (args is [DriverSetup.InstallOption]) return DriverSetup.Install();
        if (args is [DriverSetup.RemoveOption]) return DriverSetup.Remove();
        if (args is [DriverSetup.AfterOption, var id, .. var rest])
        {
            WaitFor(int.Parse(id, CultureInfo.InvariantCulture));
            args = rest;
        }
        if (DriverSetup.ShouldMove() && DriverSetup.Move(args)) return 0;
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Podbalk.Toon", out var first);
        if (!first)
        {
            show.Set();   // Podbalk draait al: laat dat venster zien
            return 0;
        }
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.System };
        app.Startup += (_, _) => app.Begin(show, args.Contains(Storage.BackgroundOption));
        return app.Run();
    }

    static void WaitFor(int process)
    {
        try { System.Diagnostics.Process.GetProcessById(process).WaitForExit(20_000); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }   // al gestopt
    }

    /// <summary>Na het installeren gaat Podbalk verder vanuit Program Files, want alleen daar laat de driver het toe.</summary>
    void OpenDriver()
    {
        new DriverWindow(texts, DriverSetup.Now(), link) { Owner = window }.ShowDialog();
        if (!DriverSetup.ShouldMove() || !DriverSetup.Move()) return;
        quitting = true;
        Shutdown();
    }

    void Begin(EventWaitHandle show, bool background)
    {
        Storage.RefreshAutostart();
        window = new MainWindow(texts) { WindowStartupLocation = WindowStartupLocation.Manual };
        window.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            window.Hide();
            if (told) return;
            told = true;
            tray.Tell(texts["still_running"]);
        };
        window.SizeChanged += (_, _) => KeepAboveTaskbar();
        window.IsVisibleChanged += (_, _) => Listen();
        window.EarPause = Storage.EarPause;
        window.Low.Settings = low.Settings = Storage.Low;
        window.Low.Changed += value =>
        {
            Storage.Low = low.Settings = value;
            TellLow(low.DueNow(state, DateTimeOffset.UtcNow));
        };
        var known = Storage.LoadKey();
        scanner.Key = known;
        window.HasKey = known != null;
        window.KeyChosen += ChooseKey;
        window.KeyRemoved += RemoveKey;
        window.KeyFetched += FetchKey;
        window.Command += link.Send;
        window.DriverOpened += OpenDriver;
        window.EarPauseChanged += value =>
        {
            Storage.EarPause = value;
            ear.Forget();
            _ = Follow();
        };
        tray = new Tray(texts);
        tray.Open += ShowWindow;
        tray.Toggle += () => { if (window.IsVisible && window.WindowState != WindowState.Minimized) window.Hide(); else ShowWindow(); };
        tray.About += () => { ShowWindow(); new AboutWindow(texts) { Owner = window }.ShowDialog(); };
        tray.Quit += () => { quitting = true; Shutdown(); };
        SessionEnding += (_, _) => quitting = true;
        Exit += (_, _) => { ducking.Stop(); Storage.Save(state); tray.Dispose(); };
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, -1, false);

        scanner.Received += (packet, rssi) => Dispatcher.BeginInvoke(() =>
        {
            state = direct.Connected ? state.MergeDetails(packet, rssi, DateTimeOffset.UtcNow) : state.Merge(packet, rssi, DateTimeOffset.UtcNow);
            Refresh();
            if (direct.Connected) return;
            _ = CheckEars(state.InEar);
            _ = CheckLow(packet);
        });
        link.Changed += value => Dispatcher.BeginInvoke(() => 
        {
            if (value.Connected && !direct.Connected) ear.Restart();
            direct = value;
            if (!value.Connected) LinkLost();
            Refresh();
        });
        link.Received += message => Dispatcher.BeginInvoke(() => Handle(message));
        scanner.StatusChanged += value => Dispatcher.BeginInvoke(() => { bluetooth = value; Refresh(); });
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        clock.Tick += (_, _) =>
        {
            if (direct.Connected) state = state with { Seen = DateTimeOffset.UtcNow };
            if (state != saved) Storage.Save(saved = state);
            Refresh();
            _ = Follow();
        };
        clock.Start();
        Refresh();
        if (!background) ShowWindow();
        _ = Task.Run(scanner.Run);
        link.Start();
    }

    void Handle(AapEvent message)
    {
        var now = DateTimeOffset.UtcNow;
        switch (message)
        {
            case AapEvent.Battery battery:
                state = state.Merge(battery, now);
                TellLow(low.Due(battery.Left, battery.Right, battery.Case, exact: true));
                Learn(battery, now);
                break;
            case AapEvent.Info info when new DirectState().Handle(info).IsAirPods5:
                state = state with { Model = PodState.AirPods5 };
                break;
            case AapEvent.InEar ears:
                state = ears.Count switch
                {
                    0 => state with { LeftInEar = false, RightInEar = false },
                    2 => state with { LeftInEar = true, RightInEar = true },
                    _ => state,   // welk oortje het is, vertelt het signaal
                };
                if (ears.Count == 0) usage.Reset();
                _ = CheckEarsDirect(ears.Count);
                break;
            case AapEvent.Speech speech:
                if (!speech.Speaking) ducking.Stop();
                else _ = Duck();
                break;
            case AapEvent.Keys keys when fetching:
                fetching = false;
                UseKey(keys.Json, "key_fetched");
                break;
        }
        Refresh();
    }

    /// <summary>
    /// Zonder sleutel kan het signaal van andermans AirPods zijn. Dan komt er alleen een melding als het geluid van
    /// deze pc naar AirPods gaat.
    /// </summary>
    async Task CheckLow(ProximityPacket packet)
    {
        var due = low.Due(packet.Left, packet.Right, packet.Case, packet.Exact);
        if (due.Count == 0 || askingLow) return;
        if (!packet.Exact)
        {
            if (DateTimeOffset.UtcNow - lowAsked < TimeSpan.FromSeconds(10)) return;
            lowAsked = DateTimeOffset.UtcNow;
            askingLow = true;
            try { if (!await Media.OnAirPodsNow()) return; }
            finally { askingLow = false; }
        }
        TellLow(due);
    }

    void TellLow(List<(string Pod, int Level)> due)
    {
        if (due.Count == 0) return;
        low.Told(due);
        var text = string.Join(" · ", due.Select(item => $"{texts[item.Pod]} {item.Level}%"));
        if (!Alert.Show(texts["low_title"], text)) tray.Tell(texts["low_title"] + "\n" + text);
    }

    void LinkLost()
    {
        ducking.Stop();
        usage.Reset();
        fetching = false;
    }

    /// <summary>Alleen als het geluid echt naar de AirPods gaat, en de drager intussen nog praat.</summary>
    async Task Duck()
    {
        if (await Media.OnAirPodsNow() && direct.Speaking) ducking.Start();
    }

    /// <summary>Meet alleen verbruik zolang er echt geluisterd wordt.</summary>
    void Learn(AapEvent.Battery battery, DateTimeOffset now)
    {
        if (!playing || direct.InEar is null or 0 || direct.Mode is not { } mode || state.Model != PodState.AirPods5) return;
        if (usage.Sample(mode, battery, now, state.FullCharge(mode)) is { } hours)
            state = state with { Hours = new(state.Hours) { [mode] = hours } };
    }

    void Refresh()
    {
        var now = DateTimeOffset.UtcNow;
        tray.Update(state, bluetooth, now);
        if (window.IsVisible) window.Update(state, bluetooth, now, direct);
    }

    void Listen() => scanner.Continuous = window.IsVisible || following;

    /// <summary>Om op tijd te pauzeren luisteren we door zolang er muziek op de AirPods speelt of op hervatten wacht.</summary>
    async Task Follow()
    {
        playing = (Storage.EarPause || direct.Connected) && await Media.PlayingOnAirPods();
        if (!playing) usage.Reset();
        // Rechtstreeks verbonden melden de AirPods het zelf meteen als er een oortje uitgaat.
        following = !direct.Connected && Storage.EarPause && (playing || ear.Waiting(DateTimeOffset.UtcNow));
        Listen();
    }

    async Task CheckEars(int count)
    {
        if (busy || !Storage.EarPause) return;
        var now = DateTimeOffset.UtcNow;
        var action = ear.Update(count, now);
        if (action == EarAction.None) return;
        busy = true;
        try { await Act(action, now); }
        finally { busy = false; }
    }

    /// <summary>
    /// Elke melding komt maar één keer. Komt er een tijdens het pauzeren, dan is die daarna aan de beurt; en kan het
    /// geluid nog niet verder omdat Windows de uitgang nog omzet, dan proberen we het opnieuw.
    /// </summary>
    async Task CheckEarsDirect(int count)
    {
        earsWaiting = count;
        if (busy) return;
        busy = true;
        try
        {
            while (earsWaiting is { } inEar)
            {
                earsWaiting = null;
                var now = DateTimeOffset.UtcNow;
                var action = ear.UpdateDirect(inEar, now);
                if (action == EarAction.None || !Storage.EarPause) continue;
                if (await Act(action, now) || action == EarAction.Pause) continue;
                await Task.Delay(2_000);
                if (direct.Connected) earsWaiting ??= inEar;
            }
        }
        finally { busy = false; }
    }

    async Task<bool> Act(EarAction action, DateTimeOffset now)
    {
        var done = action == EarAction.Pause ? await media.Pause() : await media.Resume();
        if (done && action == EarAction.Pause) ear.Paused(now);
        else if (done) ear.Forget();
        return done;
    }

    void ChooseKey()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Podbalk (*.json)|*.json", Title = texts["key_choose"] };
        if (dialog.ShowDialog(window) != true) return;
        try
        {
            var file = new System.IO.FileInfo(dialog.FileName);
            UseKey(file.Length < 4096 ? System.IO.File.ReadAllText(dialog.FileName) : "", "key_saved");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { MessageBox.Show(window, e.Message, "Podbalk"); }
    }

    /// <summary>Vraagt de sleutel op bij de AirPods zelf; <see cref="Handle"/> krijgt het antwoord.</summary>
    async void FetchKey()
    {
        fetching = true;
        link.Send(new AapCommand.RequestKeys());
        await Task.Delay(5_000);
        if (!fetching) return;
        fetching = false;
        MessageBox.Show(window, texts["key_missing"], "Podbalk");
    }

    /// <param name="saved">Alleen wie een bestand koos, heeft daarna een bestand om te verwijderen.</param>
    void UseKey(string json, string saved)
    {
        string message;
        try
        {
            if (PodKey.Parse(json) is { } key)
            {
                Storage.SaveKey(json);
                scanner.Key = key;
                window.HasKey = true;
                message = texts[saved];
            }
            else message = texts["key_wrong"];
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException) { message = e.Message; }
        MessageBox.Show(window, message, "Podbalk");
    }

    void RemoveKey()
    {
        try { Storage.DeleteKey(); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(window, e.Message, "Podbalk");
            return;
        }
        scanner.Key = null;
        window.HasKey = false;
    }

    /// <summary>Rechtsonder, vlak boven de klok.</summary>
    void ShowWindow()
    {
        window.MaxHeight = SystemParameters.WorkArea.Height;
        window.Update(state, bluetooth, DateTimeOffset.UtcNow, direct);
        var place = !window.IsVisible;
        window.Show();
        window.WindowState = WindowState.Normal;
        if (place)
        {
            window.UpdateLayout();
            window.Left = SystemParameters.WorkArea.Right - window.ActualWidth - 12;
            window.Top = SystemParameters.WorkArea.Bottom - window.ActualHeight - 12;
            KeepAboveTaskbar();
        }
        window.Activate();
    }

    /// <summary>Het venster groeit zodra er AirPods gevonden zijn.</summary>
    void KeepAboveTaskbar()
    {
        var area = SystemParameters.WorkArea;
        if (window.Left < area.Left || window.Left > area.Right) return;   // staat op een ander scherm
        if (window.Top + window.ActualHeight > area.Bottom)
            window.Top = Math.Max(area.Top, area.Bottom - window.ActualHeight - 12);
    }

    static BitmapFrame LoadIcon()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("podbalk.ico")!;
        return BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.OrderByDescending(frame => frame.PixelWidth).First();
    }
}
