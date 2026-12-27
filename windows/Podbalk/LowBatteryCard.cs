using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Podbalk.Core;

namespace Podbalk;

/// <summary>De schakelaar voor de melding, met uitklapbaar één grens voor beide oortjes en één voor het doosje.</summary>
sealed class LowBatteryCard : StackPanel
{
    readonly Switch alert;
    readonly Expander rows;
    readonly Dictionary<string, ComboBox> limits = [];
    LowSettings settings = new();
    bool updating;

    public event Action<LowSettings>? Changed;

    public bool Expanded { set => rows.IsExpanded = value; }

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
        alert = new Switch(texts["low_alert"], Ui.Text(12, secondary: true, text: texts["low_alert_text"]),
            on => Change(settings with { Enabled = on }));
        Children.Add(alert);
        var choices = new StackPanel();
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
            choices.Children.Add(row);
        }
        rows = Ui.Expander(texts["low_limits"], choices);
        rows.Margin = new Thickness(0, 6, 0, 0);
        Children.Add(rows);
        Settings = settings;
    }

    void Change(LowSettings value)
    {
        Settings = value;
        Changed?.Invoke(value);
    }
}
