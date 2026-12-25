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
    MainWindow window = null!;
    Tray tray = null!;
    PodState state = Storage.Load(), saved = new();
    BluetoothStatus bluetooth = BluetoothStatus.On;
    bool told, quitting, following, busy;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--beelden", var folder]) return Pictures.Make(folder);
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
        var known = Storage.LoadKey();
        scanner.Key = known;
        window.HasKey = known != null;
        window.KeyChosen += ChooseKey;
        window.KeyRemoved += RemoveKey;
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
        Exit += (_, _) => { Storage.Save(state); tray.Dispose(); };
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, -1, false);

        scanner.Received += (packet, rssi) => Dispatcher.BeginInvoke(() =>
        {
            state = state.Merge(packet, rssi, DateTimeOffset.UtcNow);
            Refresh();
            _ = CheckEars();
        });
        scanner.StatusChanged += value => Dispatcher.BeginInvoke(() => { bluetooth = value; Refresh(); });
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        clock.Tick += (_, _) =>
        {
            if (state != saved) Storage.Save(saved = state);
            Refresh();
            _ = Follow();
        };
        clock.Start();
        Refresh();
        if (!background) ShowWindow();
        _ = Task.Run(scanner.Run);
    }

    void Refresh()
    {
        var now = DateTimeOffset.UtcNow;
        tray.Update(state, bluetooth, now);
        if (window.IsVisible) window.Update(state, bluetooth, now);
    }

    void Listen() => scanner.Continuous = window.IsVisible || following;

    /// <summary>Om op tijd te pauzeren luisteren we door zolang er muziek op de AirPods speelt of op hervatten wacht.</summary>
    async Task Follow()
    {
        following = Storage.EarPause && (ear.Waiting(DateTimeOffset.UtcNow) || await Media.PlayingOnAirPods());
        Listen();
    }

    async Task CheckEars()
    {
        if (busy || !Storage.EarPause) return;
        var now = DateTimeOffset.UtcNow;
        var action = ear.Update(state.InEar, now);
        if (action == EarAction.None) return;
        busy = true;
        try
        {
            if (action == EarAction.Pause) { if (await media.Pause()) ear.Paused(now); }
            else if (await media.Resume()) ear.Forget();
        }
        finally { busy = false; }
    }

    void ChooseKey()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Podbalk (*.json)|*.json", Title = texts["key_choose"] };
        if (dialog.ShowDialog(window) != true) return;
        string message;
        try
        {
            var file = new System.IO.FileInfo(dialog.FileName);
            var json = file.Length < 4096 ? System.IO.File.ReadAllText(dialog.FileName) : "";
            if (PodKey.Parse(json) is { } key)
            {
                Storage.SaveKey(json);
                scanner.Key = key;
                window.HasKey = true;
                message = texts["key_saved"];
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
        window.Update(state, bluetooth, DateTimeOffset.UtcNow);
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
