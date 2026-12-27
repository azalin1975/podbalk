using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Podbalk.Core;

namespace Podbalk;

/// <summary>Een oortje of het doosje: ring met pictogram, percentage en naam.</summary>
sealed class PodView : StackPanel
{
    const double Size = 88, Line = 7;
    public const int Low = 20;
    static readonly Dictionary<string, string> Icons = new()
    {
        ["left"] = "M8.5 1.5a3.8 3.8 0 1 1-1.2 7.4V13a1.5 1.5 0 0 1-3 0V5.7a4.2 4.2 0 0 1 4.2-4.2z",
        ["right"] = "M7.5 1.5a3.8 3.8 0 1 0 1.2 7.4V13a1.5 1.5 0 0 0 3 0V5.7a4.2 4.2 0 0 0-4.2-4.2z",
        ["case"] = "M4 3h8a2.5 2.5 0 0 1 2.5 2.5V7h-13V5.5A2.5 2.5 0 0 1 4 3z" +
                   "M1.5 8.2h13v2.3A2.5 2.5 0 0 1 12 13H4a2.5 2.5 0 0 1-2.5-2.5z",
    };
    static readonly Brush Charging = Frozen(0x2E, 0xC2, 0x7E), Empty = Frozen(0xE5, 0x48, 0x3B);

    readonly Ellipse track = new() { Width = Size, Height = Size, StrokeThickness = Line, Opacity = 0.25 };
    readonly Path arc = new()
    {
        Width = Size, Height = Size, StrokeThickness = Line,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
    };
    readonly Grid ring = new() { Width = Size, Height = Size };
    readonly TextBlock level = Ui.Text(20, FontWeights.SemiBold);
    readonly string name;

    public PodView(string key, string name)
    {
        this.name = name;
        Width = 118;
        var icon = new Path { Data = Geometry.Parse(Icons[key]), Width = 32, Height = 32, Stretch = Stretch.Uniform };
        icon.SetResourceReference(Shape.FillProperty, "TextFillColorPrimaryBrush");
        ring.Children.Add(track);
        ring.Children.Add(arc);
        ring.Children.Add(icon);
        level.Margin = new Thickness(0, 8, 0, 0);
        Children.Add(ring);
        Children.Add(level);
        Children.Add(Ui.Text(13, text: name));
    }

    public void Update(Reading reading, bool fresh, string text)
    {
        ring.Opacity = fresh ? 1 : 0.5;
        level.Text = (reading.Charging ? "⚡ " : "") + Texts.Percent(reading.Level);
        foreach (var shape in new Shape[] { track, arc })
        {
            if (reading.Charging) shape.Stroke = Charging;
            else if (reading.Level <= Low) shape.Stroke = Empty;
            else shape.SetResourceReference(Shape.StrokeProperty, "AccentFillColorDefaultBrush");
        }
        arc.Data = Arc(reading.Level ?? 0);
        System.Windows.Automation.AutomationProperties.SetName(this, $"{name}: {Texts.Percent(reading.Level)} {text}");
    }

    static Geometry Arc(int percent)
    {
        if (percent <= 0) return Geometry.Empty;
        double middle = Size / 2, radius = (Size - Line) / 2;
        if (percent >= 100) return new EllipseGeometry(new Point(middle, middle), radius, radius);
        var angle = 2 * Math.PI * percent / 100;
        var end = new Point(middle + radius * Math.Sin(angle), middle - radius * Math.Cos(angle));
        var segment = new ArcSegment(end, new Size(radius, radius), 0, percent > 50, SweepDirection.Clockwise, true);
        return new PathGeometry([new PathFigure(new Point(middle, middle - radius), [segment], false)]);
    }

    static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

static class Ui
{
    public static Expander Expander(string title, UIElement content) => new()
    {
        Header = new TextBlock { Text = title, FontSize = 13 }, Content = content, HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    /// <summary>Een pictogram van 16 bij 16, op ware plaats in het vak.</summary>
    public static Path Icon(string shape, double size) => new()
    {
        Data = Geometry.Combine(Geometry.Parse(shape), Geometry.Empty, GeometryCombineMode.Union, null),
        Width = 16, Height = 16, LayoutTransform = new ScaleTransform(size / 16, size / 16),
    };

    /// <summary>Een regel over de hele breedte die iets opent.</summary>
    public static Button Row(string text, Action open)
    {
        var arrow = new Path
        {
            Data = Geometry.Parse("M0 0L4 4L0 8"), StrokeThickness = 1.2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 2, 0),
        };
        arrow.SetResourceReference(Shape.StrokeProperty, "TextFillColorPrimaryBrush");
        DockPanel.SetDock(arrow, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(arrow);
        line.Children.Add(new TextBlock { Text = text, FontSize = 13 });
        var button = new Button
        {
            Content = line, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => open();
        return button;
    }

    public static TextBlock Text(double size, FontWeight? weight = null, bool secondary = false, string text = "")
    {
        var block = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        block.SetResourceReference(TextBlock.ForegroundProperty,
            secondary ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return block;
    }

    public static Border Card(UIElement child)
    {
        var card = new Border
        {
            Child = child, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 12, 0, 0),
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return card;
    }

    public static void Open(string address) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute = true });
}
