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
    MainWindow window = null!;
    Tray tray = null!;
    PodState state = Storage.Load(), saved = new();
    BluetoothStatus bluetooth = BluetoothStatus.On;
    bool told;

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
            e.Cancel = true;
            window.Hide();
            if (told) return;
            told = true;
            tray.Tell(texts["still_running"]);
        };
        window.IsVisibleChanged += (_, _) => scanner.Continuous = window.IsVisible;
        tray = new Tray(texts);
        tray.Open += ShowWindow;
        tray.Toggle += () => { if (window.IsVisible && window.WindowState != WindowState.Minimized) window.Hide(); else ShowWindow(); };
        tray.About += () => { ShowWindow(); new AboutWindow(texts) { Owner = window }.ShowDialog(); };
        tray.Quit += Shutdown;
        Exit += (_, _) => { Storage.Save(state); tray.Dispose(); };
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, -1, false);

        scanner.Received += (packet, rssi) => Dispatcher.BeginInvoke(() =>
        {
            state = state.Merge(packet, rssi, DateTimeOffset.UtcNow);
            Refresh();
        });
        scanner.StatusChanged += value => Dispatcher.BeginInvoke(() => { bluetooth = value; Refresh(); });
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        clock.Tick += (_, _) =>
        {
            if (state != saved) Storage.Save(saved = state);
            Refresh();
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

    /// <summary>Rechtsonder, vlak boven de klok.</summary>
    void ShowWindow()
    {
        window.Update(state, bluetooth, DateTimeOffset.UtcNow);
        var place = !window.IsVisible;
        window.Show();
        window.WindowState = WindowState.Normal;
        if (place)
        {
            window.UpdateLayout();
            window.Left = SystemParameters.WorkArea.Right - window.ActualWidth - 12;
            window.Top = Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - window.ActualHeight - 12);
        }
        window.Activate();
    }

    static BitmapFrame LoadIcon()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("podbalk.ico")!;
        return BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.OrderByDescending(frame => frame.PixelWidth).First();
    }
}
