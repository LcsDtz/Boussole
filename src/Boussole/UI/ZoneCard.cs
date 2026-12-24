using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Un écran du plan sur la carte : son titre et sa miniature, avec les couleurs de la maquette.</summary>
internal sealed class ZoneCard : Border
{
    private readonly TextBlock _empty = new()
    {
        Text = "Vide",
        Foreground = Brushes.Gray,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public Zone Zone { get; }

    /// <summary>La miniature de l'écran, où sont posées les mini-fenêtres.</summary>
    public Canvas Mini { get; } = new();

    public ZoneCard(Zone zone, Action go, Action add)
    {
        Zone = zone;
        Background = Brushes.White;
        BorderBrush = new SolidColorBrush(ColorOf(zone));
        CornerRadius = new CornerRadius(8);
        Margin = new Thickness(6);

        var title = new TextBlock
        {
            Text = ZoneMap.Label(zone),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            ToolTip = "Afficher cet écran",
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.MouseLeftButtonUp += (_, _) => go();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var addButton = new Button { Content = "+ Ajouter", Padding = new Thickness(8, 2, 8, 2) };
        addButton.Click += (_, _) => add();
        var goButton = new Button { Content = "Aller", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0) };
        goButton.Click += (_, _) => go();
        System.Windows.Automation.AutomationProperties.SetName(addButton, $"Ajouter à {ZoneMap.Label(zone)}");
        System.Windows.Automation.AutomationProperties.SetName(goButton, $"Aller à {ZoneMap.Label(zone)}");
        DockPanel.SetDock(addButton, Dock.Right);
        DockPanel.SetDock(goButton, Dock.Right);
        header.Children.Add(addButton);
        header.Children.Add(goButton);
        header.Children.Add(title);

        var screen = new Grid();
        screen.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF3)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xC7, 0xCC, 0xD4)),
            BorderThickness = new Thickness(1),
        });
        screen.Children.Add(_empty);
        screen.Children.Add(Mini);

        var content = new StackPanel();
        content.Children.Add(header);
        content.Children.Add(screen);
        Child = content;
        SetCurrent(false);
    }

    public void SetCurrent(bool current)
    {
        // Bordure et marge intérieure se compensent : la miniature ne bouge pas d'un pixel.
        BorderThickness = new Thickness(current ? 5 : 2);
        Padding = new Thickness(current ? 7 : 10);
        Background = current ? new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEB)) : Brushes.White;
    }

    public void SetEmpty(bool empty) => _empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;

    private static Color ColorOf(Zone zone) => zone switch
    {
        Zone.Up => Color.FromRgb(0x7F, 0x7F, 0x7F),
        Zone.Down => Color.FromRgb(0x70, 0x92, 0xBE),
        Zone.Left => Color.FromRgb(0xA3, 0x49, 0xA4),
        Zone.Right => Color.FromRgb(0x99, 0xD9, 0xEA),
        _ => Color.FromRgb(0xED, 0x1C, 0x24),
    };
}
