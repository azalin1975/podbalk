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
    readonly Border messageCard, modesCard;
    readonly TextBlock message = Ui.Text(12, secondary: true), conversationText = Ui.Text(12, secondary: true);
    readonly StackPanel adaptive = new() { Margin = new Thickness(0, 12, 0, 0) };
    readonly Dictionary<NoiseMode, ToggleButton> modes = [];
    readonly Dictionary<int, ToggleButton> levels = [];

    /// <summary>Staat in het venster bij de andere instellingen.</summary>
    public Switch Conversation { get; }

    public Controls(Texts texts, Action<AapCommand> send)
    {
        this.texts = texts;
        var notice = new StackPanel();
        notice.Children.Add(Ui.Text(13, FontWeights.SemiBold, text: texts["modes"]));
        notice.Children.Add(message);
        messageCard = Ui.Card(notice);

        var modeRow = new UniformGrid { Rows = 1 };
        foreach (var mode in Enum.GetValues<NoiseMode>())
            modeRow.Children.Add(modes[mode] = Choice(texts[Texts.ModeKey(mode)], () => send(new AapCommand.SetMode(mode))));
        var levelRow = new UniformGrid { Rows = 1, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (level, key) in Levels)
            levelRow.Children.Add(levels[level] = Choice(texts[key], () => send(new AapCommand.SetAdaptiveLevel(level))));
        adaptive.Children.Add(Ui.Text(12, secondary: true, text: texts["adaptive_level"]));
        adaptive.Children.Add(levelRow);
        var sound = new StackPanel();
        sound.Children.Add(modeRow);
        sound.Children.Add(adaptive);
        modesCard = Ui.Card(sound);

        Conversation = new Switch(texts["conversation"], conversationText, on => send(new AapCommand.SetConversation(on)));

        Children.Add(messageCard);
        Children.Add(modesCard);
        Update(new());
    }

    public void Update(DirectState direct)
    {
        Visibility = direct.Status == DirectStatus.NoDriver ? Visibility.Collapsed : Visibility.Visible;
        messageCard.Visibility = direct.Connected ? Visibility.Collapsed : Visibility.Visible;
        modesCard.Visibility = Conversation.Visibility = direct.Connected ? Visibility.Visible : Visibility.Collapsed;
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
        Conversation.IsChecked = direct.Conversation;
        conversationText.Text = texts[direct.Speaking ? "conversation_speaking" : "conversation_text"];
    }

    /// <summary>De knop springt pas om als de AirPods de keuze bevestigen.</summary>
    static ToggleButton Choice(string text, Action choose)
    {
        var label = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        var button = new ToggleButton
        {
            Content = label,
            Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(2, 8, 2, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, text);
        // De tekst volgt de kleur van de knop niet vanzelf.
        void Color(bool chosen) => label.SetResourceReference(TextBlock.ForegroundProperty,
            chosen ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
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
