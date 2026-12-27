using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Het venster met de batterij en de gegevens van de AirPods.</summary>
sealed class MainWindow : Window
{
    readonly Texts texts;
    readonly TextBlock title = Ui.Text(22, FontWeights.SemiBold), subtitle = Ui.Text(13, secondary: true), leftEar = Ui.Text(13), rightEar = Ui.Text(13);
    readonly TextBlock time = Ui.Text(14), caseInfo = Ui.Text(12, secondary: true);
    readonly TextBlock emptyTitle = Ui.Text(20, FontWeights.SemiBold), emptyText = Ui.Text(14, secondary: true);
    readonly TextBlock model = Ui.Text(13), signal = Ui.Text(13);
    readonly TextBlock activity = Ui.Text(13), lid = Ui.Text(13);
    readonly Switch earPause;
    readonly Expander all;
    readonly StackPanel content = new(), empty = new() { Margin = new Thickness(0, 60, 0, 60) };
    readonly Button settings = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
    readonly TextBlock precision = Ui.Text(13), keyText = Ui.Text(12, secondary: true);
    readonly Button key = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly PodView left, right, box;
    readonly Controls controls;
    readonly StackPanel info = new();
    public LowBatteryCard Low { get; }
    string shownInfo = "";
    bool hasKey, canFetch;

    public event Action<bool>? EarPauseChanged;
    public bool EarPause { set => earPause.IsChecked = value; }
    /// <summary>Klapt alle informatie uit, voor de schermafbeeldingen.</summary>
    public bool Expanded { set => all.IsExpanded = value; }
    public event Action? KeyChosen, KeyFetched, KeyRemoved, DriverOpened;
    public event Action<AapCommand>? Command;

    /// <summary>Is er een sleutel, dan biedt de knop aan hem te verwijderen.</summary>
    public bool HasKey
    {
        set
        {
            hasKey = value;
            ShowKey();
        }
    }

    /// <summary>Met een rechtstreekse verbinding kan de sleutel bij de AirPods zelf vandaan komen.</summary>
    void ShowKey()
    {
        key.Content = texts[hasKey ? "key_remove" : canFetch ? "key_fetch" : "key_choose"];
        keyText.Text = texts[hasKey ? "key_present" : canFetch ? "key_fetch_text" : "key_text"];
    }

    public MainWindow(Texts texts, bool? offerDriver = null)
    {
        this.texts = texts;
        Title = "Podbalk";
        Icon = App.Icon;
        Width = 430;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;

        left = new PodView("left", texts["left"]);
        right = new PodView("right", texts["right"]);
        box = new PodView("case", texts["case"]);
        var pods = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var pod in new[] { left, right, box }) pods.Children.Add(pod);
        var battery = new StackPanel();
        battery.Children.Add(pods);
        battery.Children.Add(time);
        battery.Children.Add(caseInfo);
        // Dezelfde opbouw en volgorde als in de app op Android en Ubuntu.
        var icon = Ui.Icon("F1M4 1.5A3 3 0 0 0 1 4.5c0 1.6 1.2 2.8 2.7 3V13a1.4 1.4 0 0 0 2.8 0V4A2.5 2.5 0 0 0 4 1.5zM12 1.5a3 3 0 0 1 3 3c0 1.6-1.2 2.8-2.7 3V13a1.4 1.4 0 0 1-2.8 0V4A2.5 2.5 0 0 1 12 1.5z", 26);
        icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TextOnAccentFillColorPrimaryBrush");
        var badge = new Border { Child = icon, Width = 48, Height = 48, Padding = new Thickness(11), CornerRadius = new CornerRadius(24) };
        badge.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
        var names = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        title.HorizontalAlignment = subtitle.HorizontalAlignment = HorizontalAlignment.Left;
        names.Children.Add(title);
        names.Children.Add(subtitle);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 20) };
        header.Children.Add(badge);
        header.Children.Add(names);
        content.Children.Add(header);
        time.Margin = new Thickness(0, 12, 0, 0);
        content.Children.Add(battery);
        controls = new Controls(texts, command => Command?.Invoke(command));
        content.Children.Add(controls);
        var details = new StackPanel();
        details.Children.Add(Row(texts["left"], leftEar));
        details.Children.Add(Row(texts["right"], rightEar));
        details.Children.Add(Row(texts["activity"], activity));
        details.Children.Add(Row(texts["lid"], lid));
        details.Children.Add(Row(texts["model"], model));
        details.Children.Add(Row(texts["signal"], signal));
        details.Children.Add(Row(texts["precision"], precision));
        details.Children.Add(info);
        earPause = new Switch(texts["ear_pause"], Ui.Text(12, secondary: true, text: texts["ear_pause_text"]),
            on => EarPauseChanged?.Invoke(on));
        Low = new LowBatteryCard(texts);
        var heading = Ui.Text(14, FontWeights.SemiBold, text: texts["settings"]);
        (heading.HorizontalAlignment, heading.Margin) = (HorizontalAlignment.Left, new Thickness(2, 20, 0, 0));
        content.Children.Add(heading);
        content.Children.Add(controls.Conversation);
        content.Children.Add(Ui.Card(earPause));
        content.Children.Add(Ui.Card(Low));
        all = Ui.Expander(texts["all_info"], details);
        all.Margin = new Thickness(0, 12, 0, 0);
        content.Children.Add(all);
        var keyInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        keyInfo.Children.Add(Ui.Text(13, text: texts["key_title"]));
        keyInfo.Children.Add(keyText);
        foreach (TextBlock line in keyInfo.Children)
            (line.HorizontalAlignment, line.TextAlignment) = (HorizontalAlignment.Left, TextAlignment.Left);
        key.Click += (_, _) => (hasKey ? KeyRemoved : canFetch ? KeyFetched : KeyChosen)?.Invoke();
        var keyRow = new DockPanel();
        DockPanel.SetDock(key, Dock.Right);
        keyRow.Children.Add(key);
        keyRow.Children.Add(keyInfo);
        content.Children.Add(Ui.Card(keyRow));
        HasKey = false;

        settings.Content = texts["open_settings"];
        settings.Click += (_, _) => Ui.Open("ms-settings:bluetooth");
        emptyText.Margin = new Thickness(0, 8, 0, 0);
        empty.Children.Add(emptyTitle);
        empty.Children.Add(emptyText);
        empty.Children.Add(settings);

        var page = new StackPanel { Margin = new Thickness(20, 12, 20, 20) };
        page.Children.Add(content);
        page.Children.Add(empty);
        if (offerDriver ?? DriverSetup.Available)
            page.Children.Add(Ui.Row(texts["driver_title"], () => DriverOpened?.Invoke()));
        page.Children.Add(Ui.Row(texts["about"], () => new AboutWindow(texts) { Owner = this }.ShowDialog()));
        // Op een klein of sterk vergroot scherm past niet alles; dan scrolt de inhoud.
        MaxHeight = SystemParameters.WorkArea.Height;
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    public void Update(PodState state, BluetoothStatus bluetooth, DateTimeOffset now, DirectState direct)
    {
        canFetch = direct.Connected;
        ShowKey();
        controls.Update(direct);
        var problem = bluetooth switch
        {
            BluetoothStatus.Off => "bluetooth_off",
            BluetoothStatus.Missing => "no_bluetooth",
            _ => state.Seen == null ? "searching" : null,
        };
        content.Visibility = problem == null ? Visibility.Visible : Visibility.Collapsed;
        empty.Visibility = problem != null ? Visibility.Visible : Visibility.Collapsed;
        settings.Visibility = bluetooth == BluetoothStatus.Off ? Visibility.Visible : Visibility.Collapsed;
        if (problem != null)
        {
            emptyTitle.Text = texts[problem];
            emptyText.Text = texts[problem + "_text"];
            return;
        }

        var fresh = state.IsFresh(now);
        title.Text = "AirPods";
        subtitle.Text = direct.Connected ? texts["connected"] : fresh ? texts["nearby"] : texts.Format("last_seen", texts.Age(now - state.Seen!.Value));
        string Note(Reading pod, bool inEar) => !fresh || pod.Level == null ? "" :
            texts[pod.Charging ? "charging" : inEar ? "in_ear" : "not_in_ear"];
        leftEar.Text = Note(state.Left, state.LeftInEar) is { Length: > 0 } l ? l : "–";
        rightEar.Text = Note(state.Right, state.RightInEar) is { Length: > 0 } r ? r : "–";
        left.Update(state.Left, fresh, Note(state.Left, state.LeftInEar));
        right.Update(state.Right, fresh, Note(state.Right, state.RightInEar));
        box.Update(state.Case, state.CaseIsFresh(now), state.CaseIsFresh(now) && state.Case.Charging ? texts["charging"] : "");
        time.Text = texts.ListeningTime(state, direct.Connected ? direct.Mode : null) ?? "";
        time.Visibility = time.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        caseInfo.Text = state.CaseSeen is { } seen ? texts.Format("case_measured", texts.Age(now - seen)) : texts["case_unknown"];
        activity.Text = texts.Activity(state, now);
        lid.Text = texts.Lid(state, now);
        model.Text = texts.Model(state.Model);
        precision.Text = texts[state.Exact ? "precision_1" : "precision_10"];
        signal.Text = $"{state.Rssi} dBm";
        ShowInfo(state, direct);
    }

    void ShowInfo(PodState state, DirectState direct)
    {
        var rows = new List<(string, string)>();
        if (direct is { Connected: true, Mode: { } mode } && state.Model == PodState.AirPods5) rows.Add(("full_charge", texts.FullCharge(state, mode)));
        if (direct.Connected) rows.AddRange(direct.Details);
        var text = string.Join("\n", rows);
        if (text == shownInfo) return;
        shownInfo = text;
        info.Children.Clear();
        foreach (var (name, value) in rows) info.Children.Add(Row(texts[name], Ui.Text(13, text: value)));
    }

    static Grid Row(string label, TextBlock value)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.TextAlignment = TextAlignment.Right;
        value.Margin = new Thickness(16, 0, 0, 0);
        Grid.SetColumn(value, 1);
        row.Children.Add(Ui.Text(13, secondary: true, text: label));
        row.Children.Add(value);
        return row;
    }
}

/// <summary>Versie, maker en koppelingen.</summary>
sealed class AboutWindow : Window
{
    public AboutWindow(Texts texts)
    {
        Title = texts["about"];
        Icon = App.Icon;
        Width = 430;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var page = new StackPanel { Margin = new Thickness(24, 12, 24, 20) };
        page.Children.Add(new Image { Source = App.Icon, Width = 72, Height = 72, Margin = new Thickness(0, 0, 0, 8) });
        page.Children.Add(Ui.Text(20, FontWeights.SemiBold, text: "Podbalk"));
        page.Children.Add(Ui.Text(13, secondary: true, text: texts.Format("version", App.Version)));
        page.Children.Add(Ui.Text(13, secondary: true, text: texts.Format("made_by", "Alex van Niel")));
        var links = new StackPanel { Margin = new Thickness(0, 12, 0, 12) };
        links.Children.Add(Link(texts["website"], texts.Website));
        links.Children.Add(Link(texts["privacy_policy"], texts.Website + "privacy/"));
        links.Children.Add(Link(texts["report_issue"], "https://github.com/azalin1975/podbalk-public/issues"));
        links.Children.Add(Link(texts.Format("thanks_to", "LibrePods"), "https://github.com/librepods-org/librepods"));
        links.Children.Add(Link(texts["source_code"], "https://github.com/azalin1975/podbalk"));
        var licenses = new Button { Content = texts["licenses"], HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 3, 0, 3) };
        licenses.Click += (_, _) => new LicensesWindow(texts) { Owner = this }.ShowDialog();
        links.Children.Add(licenses);
        page.Children.Add(links);
        page.Children.Add(Ui.Text(12, secondary: true, text: texts["not_apple"]));
        var close = new Button
        {
            Content = texts["close"], IsCancel = true, IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0),
        };
        close.Click += (_, _) => Close();
        page.Children.Add(close);
        Content = page;
    }

    static Button Link(string text, string address)
    {
        var button = new Button
        {
            Content = text, ToolTip = address, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 3, 0, 3),
        };
        button.Click += (_, _) => Ui.Open(address);
        return button;
    }
}

/// <summary>De GPL van Podbalk zelf en de licenties van wat Microsoft levert; die teksten horen bij het programma.</summary>
sealed class LicensesWindow : Window
{
    static readonly string[] Files = ["notice", "GPL-3.0", "dotnet", "windowsdesktop", "dotnet-notices"];

    public LicensesWindow(Texts texts)
    {
        Title = texts["licenses"];
        Icon = App.Icon;
        (Width, Height) = (640, 560);
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = new TextBox
        {
            Text = string.Join("\n\n" + new string('─', 40) + "\n\n", Files.Select(Read)),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, BorderThickness = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12),
        };
    }

    static string Read(string name)
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream($"licenties/{name}.txt")!;
        using var reader = new System.IO.StreamReader(stream);
        return reader.ReadToEnd().Trim('\r', '\n');
    }
}
