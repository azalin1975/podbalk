using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Podbalk.Core;

namespace Podbalk;

/// <summary>De schakelaar voor de melding, met één grens voor beide oortjes en één voor het doosje.</summary>
sealed class LowBatteryCard : StackPanel
{
    readonly CheckBox alert = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly StackPanel rows = new() { Margin = new Thickness(0, 8, 0, 0) };
    readonly Dictionary<string, ComboBox> limits = [];
    LowSettings settings = new();
    bool updating;

    public event Action<LowSettings>? Changed;

    public LowSettings Settings
    {
        set
        {
            settings = value;
            updating = true;
            alert.IsChecked = value.Enabled;
            rows.Visibility = value.Enabled ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (name, box) in limits)
                box.SelectedIndex = Array.IndexOf(LowSettings.Choices, name == "case" ? value.Case : value.Pods);
            updating = false;
        }
    }

    public LowBatteryCard(Texts texts)
    {
        var lines = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        lines.Children.Add(Ui.Text(13, text: texts["low_alert"]));
        lines.Children.Add(Ui.Text(12, secondary: true, text: texts["low_alert_text"]));
        foreach (TextBlock line in lines.Children)
            (line.HorizontalAlignment, line.TextAlignment) = (HorizontalAlignment.Left, TextAlignment.Left);
        alert.Content = lines;
        alert.Click += (_, _) => Change(settings with { Enabled = alert.IsChecked == true });
        AutomationProperties.SetName(alert, texts["low_alert"]);
        Children.Add(alert);
        foreach (var key in new[] { "pods", "case" })
        {
            var box = new ComboBox { MinWidth = 170 };
            foreach (var limit in LowSettings.Choices) box.Items.Add(limit == 0 ? texts["mode_off"] : texts.Format("low_limit", limit));
            box.SelectionChanged += (_, _) =>
            {
                if (updating || box.SelectedIndex < 0) return;
                var limit = LowSettings.Choices[box.SelectedIndex];
                Change(key == "case" ? settings with { Case = limit } : settings with { Pods = limit });
            };
            AutomationProperties.SetName(box, texts[key]);
            limits[key] = box;
            var name = Ui.Text(13, text: texts[key]);
            name.HorizontalAlignment = HorizontalAlignment.Left;
            name.VerticalAlignment = VerticalAlignment.Center;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            row.Children.Add(name);
            rows.Children.Add(row);
        }
        Children.Add(rows);
        Settings = settings;
    }

    void Change(LowSettings value)
    {
        Settings = value;
        Changed?.Invoke(value);
    }
}
