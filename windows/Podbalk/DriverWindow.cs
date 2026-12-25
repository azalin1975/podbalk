using System.Windows;
using System.Windows.Controls;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Legt uit wat de experimentele driver doet en vraagt, en installeert of verwijdert hem.</summary>
sealed class DriverWindow : Window
{
    readonly Texts texts;
    readonly Direct? link;
    readonly TextBlock secureBoot = Line(13), testMode = Line(13), advice = Line(12), result = Line(13);
    readonly Button action = new() { Margin = new Thickness(0, 0, 8, 0) }, close;
    DriverSetup.State state;

    public DriverWindow(Texts texts, DriverSetup.State state, Direct? link = null)
    {
        (this.texts, this.state, this.link) = (texts, state, link);
        Title = texts["driver_title"];
        Icon = App.Icon;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var needs = new StackPanel();
        foreach (var line in new[] { secureBoot, testMode }) needs.Children.Add(line);
        needs.Children.Add(advice);
        advice.Margin = new Thickness(0, 8, 0, 0);
        result.Margin = new Thickness(0, 12, 0, 0);
        result.FontWeight = FontWeights.SemiBold;
        action.Click += (_, _) => Act();
        close = new Button { Content = texts["close"], IsCancel = true };
        close.Click += (_, _) => Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0),
        };
        buttons.Children.Add(action);
        buttons.Children.Add(close);

        var page = new StackPanel { Margin = new Thickness(24, 12, 24, 20) };
        page.Children.Add(Ui.Text(18, FontWeights.SemiBold, text: texts["driver_title"]));
        page.Children.Add(Line(13, texts["driver_text"], 8));
        page.Children.Add(Ui.Card(needs));
        page.Children.Add(Line(12, texts["driver_risk"], 12));
        page.Children.Add(result);
        page.Children.Add(buttons);
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        // Een bezig zijnde installatie niet achter een gesloten venster laten doorlopen.
        Closing += (_, e) => e.Cancel = !close.IsEnabled;
        Show(state);
    }

    static TextBlock Line(double size, string text = "", double top = 0)
    {
        var line = Ui.Text(size, text: text);
        (line.HorizontalAlignment, line.TextAlignment, line.TextWrapping) = (HorizontalAlignment.Left, TextAlignment.Left, TextWrapping.Wrap);
        line.Margin = new Thickness(0, top, 0, 0);
        return line;
    }

    void Show(DriverSetup.State now)
    {
        state = now;
        secureBoot.Text = (now.SecureBoot ? "✗  " : "✓  ") + texts[now.SecureBoot ? "driver_boot_on" : "driver_boot_off"];
        testMode.Text = (now.TestMode ? "✓  " : "✗  ") + texts[now.TestMode ? "driver_test_on" : "driver_test_off"];
        advice.Text = texts[now.Installed ? "driver_undo" : "driver_how"];
        advice.Visibility = now.Installed || !now.Ready ? Visibility.Visible : Visibility.Collapsed;
        action.Content = texts[now.Installed && !now.Replace ? "driver_remove" : "driver_install"];
        action.IsEnabled = now.Installed || now.Ready;
        if (result.Text == "" && now.Installed) result.Text = texts[now.Replace ? "driver_other" : "driver_installed"];
        result.Visibility = result.Text == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    async void Act()
    {
        var removing = state.Installed && !state.Replace;
        action.IsEnabled = close.IsEnabled = false;
        result.Text = texts["driver_busy"];
        result.Visibility = Visibility.Visible;
        int? code = null;
        try
        {
            // Zolang Podbalk de driver gebruikt, kan Windows hem niet vervangen.
            if (link != null) await Task.Run(link.Pause);
            code = await DriverSetup.Run(removing ? DriverSetup.RemoveOption : DriverSetup.InstallOption);
        }
        finally
        {
            link?.Resume();
            close.IsEnabled = true;
            result.Text = code switch
            {
                null => "",
                DriverSetup.Done when !removing => texts["driver_installed"],
                DriverSetup.Done => texts["driver_removed"] + (DriverSetup.AtHome ? " " + texts.Format("driver_kept", DriverSetup.Home) : ""),
                DriverSetup.Restart => texts["driver_restart"],
                DriverSetup.Refused => texts["driver_refused"],
                _ => texts.Format("driver_failed", code),
            };
            Show(DriverSetup.Now());
        }
    }
}
