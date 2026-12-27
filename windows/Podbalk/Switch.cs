using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;

namespace Podbalk;

/// <summary>Een schakelaar zoals in de instellingen van Windows; WPF heeft er zelf geen.</summary>
sealed class Switch : CheckBox
{
    static readonly ControlTemplate Look = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="CheckBox" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Grid Background="Transparent">
            <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
            <ContentPresenter VerticalAlignment="Center"/>
            <Border x:Name="Track" Grid.Column="1" Width="40" Height="20" CornerRadius="10" Margin="12,0,0,0"
                    VerticalAlignment="Center" BorderThickness="1" SnapsToDevicePixels="True"
                    BorderBrush="{DynamicResource ControlStrongStrokeColorDefaultBrush}"
                    Background="{DynamicResource ControlAltFillColorSecondaryBrush}">
              <Ellipse x:Name="Thumb" Width="12" Height="12" Margin="3,0,3,0" HorizontalAlignment="Left"
                       Fill="{DynamicResource TextFillColorSecondaryBrush}"/>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="{DynamicResource AccentFillColorDefaultBrush}"/>
              <Setter TargetName="Track" Property="BorderBrush" Value="{DynamicResource AccentFillColorDefaultBrush}"/>
              <Setter TargetName="Thumb" Property="Fill" Value="{DynamicResource TextOnAccentFillColorPrimaryBrush}"/>
              <Setter TargetName="Thumb" Property="HorizontalAlignment" Value="Right"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    public Switch(string title, TextBlock text, Action<bool> change)
    {
        Template = Look;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Margin = new Thickness(0, 6, 0, 6);
        var lines = new StackPanel();
        lines.Children.Add(Ui.Text(13, text: title));
        lines.Children.Add(text);
        foreach (TextBlock line in lines.Children)
            (line.HorizontalAlignment, line.TextAlignment) = (HorizontalAlignment.Left, TextAlignment.Left);
        Content = lines;
        Click += (_, _) => change(IsChecked == true);
        AutomationProperties.SetName(this, title);
    }
}
