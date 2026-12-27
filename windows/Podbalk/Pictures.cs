using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Maakt met verzonnen gegevens een afbeelding van elk scherm: Podbalk.exe --beelden map</summary>
static class Pictures
{
    public static int Make(string folder)
    {
        Directory.CreateDirectory(folder);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var now = DateTimeOffset.UtcNow;
        var wearing = new PodState
        {
            Model = PodState.AirPods5, Left = new(80, false), Right = new(70, false), Case = new(60, false),
            LeftInEar = true, RightInEar = true, Seen = now, CaseSeen = now.AddMinutes(-25), Rssi = -48,
            Activity = Activity.Music,
        };
        var charging = wearing with
        {
            Left = new(20, false), Right = new(100, true), Case = new(10, true), RightInEar = false, CaseSeen = now,
            LidOpen = true, Activity = Activity.Idle,
        };
        var exact = wearing with { Left = new(85, false), Right = new(82, false), Case = new(64, false), CaseSeen = now.AddMinutes(-15), Exact = true };
        foreach (var (theme, mode) in new[] { ("licht", ThemeMode.Light), ("donker", ThemeMode.Dark) })
        {
            app.ThemeMode = mode;
            foreach (var language in Texts.Languages)
            {
                var texts = new Texts(language);
                void Main(string name, PodState state, BluetoothStatus bluetooth, DirectState? direct = null, bool open = false)
                {
                    var window = new MainWindow(texts, offerDriver: true) { EarPause = true, HasKey = state.Exact, Expanded = open };
                    window.Update(state, bluetooth, now, direct ?? new());
                    Save(window, Path.Combine(folder, $"{name}-{language}-{theme}.png"), moving: open);
                }
                Main("hoofd", wearing, BluetoothStatus.On);
                Main("precies", exact, BluetoothStatus.On);
                var linked = new DirectState(DirectStatus.Connected)
                {
                    Mode = NoiseMode.Adaptive, AdaptiveLevel = 50, Conversation = true, InEar = 2,
                    Info = ["AirPods", "A3439", "Apple Inc.", "", "90.1"],
                };
                Main("bediening", exact with { Hours = new() { [NoiseMode.Adaptive] = 5.31 } }, BluetoothStatus.On, linked);
                Main("open", exact with { Hours = new() { [NoiseMode.Adaptive] = 5.31 } }, BluetoothStatus.On, linked, open: true);
                Main("los", wearing, BluetoothStatus.On, new(DirectStatus.Idle));
                Main("laden", charging, BluetoothStatus.On);
                Main("oud", wearing with { Seen = now.AddHours(-3), CaseSeen = null, Case = Reading.Unknown }, BluetoothStatus.On);
                Main("zoeken", new PodState(), BluetoothStatus.On);
                Main("uit", new PodState(), BluetoothStatus.Off);
                Main("geen", new PodState(), BluetoothStatus.Missing);
                Save(new DriverWindow(texts, new(SecureBoot: true, TestMode: false, Installed: false)), Path.Combine(folder, $"driver-kan-niet-{language}-{theme}.png"));
                Save(new DriverWindow(texts, new(SecureBoot: false, TestMode: true, Installed: false)), Path.Combine(folder, $"driver-klaar-{language}-{theme}.png"));
                Save(new DriverWindow(texts, new(SecureBoot: false, TestMode: true, Installed: true)), Path.Combine(folder, $"driver-aanwezig-{language}-{theme}.png"));
                Save(new DriverWindow(texts, new(SecureBoot: false, TestMode: true, Installed: true, AtHome: false)), Path.Combine(folder, $"driver-ander-{language}-{theme}.png"));
                Save(new LicensesWindow(texts), Path.Combine(folder, $"licenties-{language}-{theme}.png"));
                Save(new AboutWindow(texts), Path.Combine(folder, $"over-{language}-{theme}.png"));
            }
        }
        var nl = new Texts("nl");
        var shown = Alert.Show(nl["low_title"], $"{nl["left"]} 8% · {nl["case"]} 10%");
        Thread.Sleep(2_000);
        File.WriteAllText(Path.Combine(folder, "melding.txt"), $"aangenomen {shown}, in het berichtencentrum {(shown ? Alert.Count() : 0)}");
        foreach (var size in new[] { 16, 24, 32 })
            foreach (var light in new[] { true, false })
                foreach (var (name, state, fresh) in new[] { ("goed", wearing, true), ("laden", charging, true), ("oud", wearing, false) })
                    using (var bitmap = Tray.Draw(size, state, fresh, light))
                        bitmap.Save(Path.Combine(folder, $"klok-{name}-{size}-{(light ? "licht" : "donker")}.png"));
        return 0;
    }

    /// <param name="moving">Wacht tot het uitklappen klaar is.</param>
    static void Save(Window window, string file, bool moving = false)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        if (moving)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        var page = (FrameworkElement)(window.Content is System.Windows.Controls.ScrollViewer scroll ? scroll.Content : window.Content);
        var visual = new DrawingVisual();
        var size = new Size(page.ActualWidth + page.Margin.Left + page.Margin.Right, page.ActualHeight + page.Margin.Top + page.Margin.Bottom);
        using (var context = visual.RenderOpen())
        {
            var background = window.Background is SolidColorBrush { Color.A: 255 } solid ? solid
                : (Brush)(window.TryFindResource("SolidBackgroundFillColorBaseBrush") ?? Brushes.White);
            context.DrawRectangle(background, null, new Rect(size));
            context.DrawRectangle(new VisualBrush(page) { Stretch = Stretch.None }, null,
                new Rect(page.Margin.Left, page.Margin.Top, page.ActualWidth, page.ActualHeight));
        }
        var target = new RenderTargetBitmap((int)Math.Ceiling(size.Width * 1.5), (int)Math.Ceiling(size.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(target) } };
        using (var stream = File.Create(file)) encoder.Save(stream);
        window.Close();
    }
}
