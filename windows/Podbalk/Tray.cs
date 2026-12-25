using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Het pictogram bij de klok: twee staafjes, links en rechts, met de cijfers in de tekst erbij.</summary>
sealed class Tray : IDisposable
{
    readonly NotifyIcon icon = new();
    readonly ToolStripMenuItem autostart;
    readonly Texts texts;
    IntPtr handle;
    object? shown;

    public event Action? Toggle, Open, About, Quit;

    public Tray(Texts texts)
    {
        this.texts = texts;
        autostart = new ToolStripMenuItem(texts["autostart"], null, (_, _) => Storage.Autostart = !Storage.Autostart);
        var menu = new ContextMenuStrip();
        menu.Items.Add(texts["open"], null, (_, _) => Open?.Invoke());
        menu.Items.Add(autostart);
        menu.Items.Add(texts["about"], null, (_, _) => About?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(texts["quit"], null, (_, _) => Quit?.Invoke());
        menu.Opening += (_, _) => autostart.Checked = Storage.Autostart;
        icon.ContextMenuStrip = menu;
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Toggle?.Invoke(); };
    }

    public void Update(PodState state, BluetoothStatus bluetooth, DateTimeOffset now)
    {
        var fresh = bluetooth == BluetoothStatus.On && state.IsFresh(now);
        icon.Text = bluetooth != BluetoothStatus.On ? texts[bluetooth == BluetoothStatus.Off ? "bluetooth_off" : "no_bluetooth"]
            : state.Seen == null ? "Podbalk"
            : fresh ? texts.Tray(state)
            : texts.Tray(state) + "\n" + texts.Format("last_seen", texts.Age(now - state.Seen.Value));
        var light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is 1;
        var size = SystemInformation.SmallIconSize.Width;
        var looks = (state.Left, state.Right, fresh, light, size);
        if (!looks.Equals(shown))
        {
            shown = looks;
            using var bitmap = Draw(size, state, fresh, light);
            var old = handle;
            handle = bitmap.GetHicon();
            icon.Icon = Icon.FromHandle(handle);
            if (old != IntPtr.Zero) DestroyIcon(old);
        }
        icon.Visible = true;
    }

    public void Tell(string text) => icon.ShowBalloonTip(5000, "Podbalk", text, ToolTipIcon.None);

    public static Bitmap Draw(int size, PodState state, bool fresh, bool light)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var ink = light ? Color.FromArgb(0x1F, 0x1F, 0x1F) : Color.White;
        float unit = size / 16f, width = 5.5f * unit, height = 14 * unit, top = unit;
        foreach (var (pod, x) in new[] { (state.Left, 1.5f * unit), (state.Right, 9 * unit) })
        {
            using var shape = Rounded(x, top, width, height, 2 * unit);
            using var back = new SolidBrush(Color.FromArgb(fresh ? 95 : 60, ink));
            g.FillPath(back, shape);
            if (!fresh || pod.Level is not { } level) continue;
            using var fill = new SolidBrush(pod.Charging ? Color.FromArgb(0x2E, 0xC2, 0x7E)
                : level <= PodView.Low ? Color.FromArgb(0xFF, 0x5B, 0x4D) : ink);
            var filled = Math.Max(height * level / 100, 2 * unit);
            g.SetClip(new RectangleF(x, top + height - filled, width, filled));
            g.FillPath(fill, shape);
            g.ResetClip();
        }
        return bitmap;
    }

    static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        if (handle != IntPtr.Zero) DestroyIcon(handle);
    }

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
