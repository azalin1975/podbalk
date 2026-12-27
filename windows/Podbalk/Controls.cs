using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Geluidsmodi en gespreksdetectie; alleen te zien als de Podbalk-driver er is.</summary>
sealed class Controls : StackPanel
{
    static readonly (int Level, string Key)[] Levels = [(100, "level_less"), (50, "level_default"), (0, "level_more")];
    readonly Texts texts;
    readonly Border messageCard;
    readonly StackPanel sound = new() { Margin = new Thickness(0, 16, 0, 0) };
    readonly TextBlock message = Ui.Text(12, secondary: true), conversationText = Ui.Text(12, secondary: true);
    readonly StackPanel adaptive = new() { Margin = new Thickness(0, 12, 0, 0) };
    // Dezelfde pictogrammen als op Ubuntu (extension/icons) en Android.
    static readonly Dictionary<NoiseMode, string> Icons = new()
    {
        [NoiseMode.Off] = "F1M6 8a2 2 0 1 0 4 0a2 2 0 1 0-4 0z",
        [NoiseMode.Anc] = "F1M6 8a2 2 0 1 0 4 0a2 2 0 1 0-4 0zM11.37 3.98A5.25 5.25 0 0 1 11.37 12.02L10.54 11.03A3.95 3.95 0 0 0 10.54 4.97zM4.63 3.98A5.25 5.25 0 0 0 4.63 12.02L5.46 11.03A3.95 3.95 0 0 1 5.46 4.97zM13.2 1.7l1.1 1.1L2.8 14.3l-1.1-1.1z",
        [NoiseMode.Transparency] = "F1M6 8a2 2 0 1 0 4 0a2 2 0 1 0-4 0zM11.25 4.13A5.05 5.05 0 0 1 11.25 11.87L10.41 10.87A3.75 3.75 0 0 0 10.41 5.13zM4.75 4.13A5.05 5.05 0 0 0 4.75 11.87L5.59 10.87A3.75 3.75 0 0 1 5.59 5.13zM12.85 2.22A7.55 7.55 0 0 1 12.85 13.78L12.02 12.79A6.25 6.25 0 0 0 12.02 3.21zM3.15 2.22A7.55 7.55 0 0 0 3.15 13.78L3.98 12.79A6.25 6.25 0 0 1 3.98 3.21z",
        [NoiseMode.Adaptive] = "F1M8 4l1.1 2.9L12 8 9.1 9.1 8 12 6.9 9.1 4 8l2.9-1.1zM12.53 2.60A7.05 7.05 0 0 1 12.53 13.40L11.70 12.40A5.75 5.75 0 0 0 11.70 3.60zM3.47 2.60A7.05 7.05 0 0 0 3.47 13.40L4.30 12.40A5.75 5.75 0 0 1 4.30 3.60z",
    };
    readonly Dictionary<NoiseMode, ToggleButton> modes = [];
    readonly Dictionary<int, ToggleButton> levels = [];

    readonly Switch conversation;

    /// <summary>Gespreksdetectie; staat in het venster bij de andere instellingen.</summary>
    public Border Conversation { get; }

    public Controls(Texts texts, Action<AapCommand> send)
    {
        this.texts = texts;
        var notice = new StackPanel();
        notice.Children.Add(Ui.Text(13, FontWeights.SemiBold, text: texts["modes"]));
        notice.Children.Add(message);
        messageCard = Ui.Card(notice);

        var modeRow = new UniformGrid { Rows = 1 };
        foreach (var mode in Enum.GetValues<NoiseMode>())
            modeRow.Children.Add(modes[mode] = Choice(texts[Texts.ModeKey(mode)], () => send(new AapCommand.SetMode(mode)), Icons[mode]));
        var levelRow = new UniformGrid { Rows = 1, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (level, key) in Levels)
            levelRow.Children.Add(levels[level] = Choice(texts[key], () => send(new AapCommand.SetAdaptiveLevel(level))));
        var levelTitle = Ui.Text(12, secondary: true, text: texts["adaptive_level"]);
        (levelTitle.HorizontalAlignment, levelTitle.Margin) = (HorizontalAlignment.Left, new Thickness(2, 0, 0, 0));
        adaptive.Children.Add(levelTitle);
        adaptive.Children.Add(levelRow);
        sound.Children.Add(modeRow);
        sound.Children.Add(adaptive);

        conversation = new Switch(texts["conversation"], conversationText, on => send(new AapCommand.SetConversation(on)));
        Conversation = Ui.Card(conversation);

        Children.Add(messageCard);
        Children.Add(sound);
        Update(new());
    }

    public void Update(DirectState direct)
    {
        Visibility = direct.Status == DirectStatus.NoDriver ? Visibility.Collapsed : Visibility.Visible;
        messageCard.Visibility = direct.Connected ? Visibility.Collapsed : Visibility.Visible;
        sound.Visibility = Conversation.Visibility = direct.Connected ? Visibility.Visible : Visibility.Collapsed;
        message.Text = direct.Status switch
        {
            DirectStatus.Connecting => texts["connecting_long"],
            DirectStatus.Failed => texts.Format("connect_failed_reason", direct.Error ?? "?"),
            DirectStatus.Denied => texts["driver_other"],
            _ => texts["connect_first"],
        };
        foreach (var (mode, button) in modes) button.IsChecked = mode == direct.Mode;
        adaptive.Visibility = direct.Mode == NoiseMode.Adaptive ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (level, button) in levels) button.IsChecked = level == direct.AdaptiveLevel;
        conversation.IsChecked = direct.Conversation;
        conversationText.Text = texts[direct.Speaking ? "conversation_speaking" : "conversation_text"];
    }

    /// <summary>De knop springt pas om als de AirPods de keuze bevestigen.</summary>
    static ToggleButton Choice(string text, Action choose, string? shape = null)
    {
        var label = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
        var icon = shape == null ? null : Ui.Icon(shape, 20);
        var content = new StackPanel();
        if (icon != null)
        {
            icon.Margin = new Thickness(0, 0, 0, 5);
            content.Children.Add(icon);
        }
        content.Children.Add(label);
        var button = new ToggleButton
        {
            Content = content,
            Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(2, 8, 2, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, text);
        // De tekst volgt de kleur van de knop niet vanzelf.
        void Color(bool chosen)
        {
            var brush = chosen ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush";
            label.SetResourceReference(TextBlock.ForegroundProperty, brush);
            icon?.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brush);
        }
        Color(false);
        button.Checked += (_, _) => Color(true);
        button.Unchecked += (_, _) => Color(false);
        button.Click += (_, _) =>
        {
            button.IsChecked = !button.IsChecked;
            choose();
        };
        return button;
    }
}
