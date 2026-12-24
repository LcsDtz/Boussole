using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Une zone sur la carte, avec les couleurs de la maquette.</summary>
internal sealed class ZoneCard : Border
{
    private readonly Brush _color;

    public StackPanel Rows { get; } = new();

    public ZoneCard(Zone zone, Action go, Action add)
    {
        _color = new SolidColorBrush(ColorOf(zone));
        Background = Brushes.White;
        BorderBrush = _color;
        CornerRadius = new CornerRadius(8);
        Margin = new Thickness(6);
        Padding = new Thickness(10, 8, 10, 8);

        var title = new TextBlock
        {
            Text = ZoneMap.Label(zone),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            ToolTip = "Afficher cette zone",
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.MouseLeftButtonUp += (_, _) => go();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var addButton = new Button { Content = "+ Ajouter", Padding = new Thickness(8, 2, 8, 2) };
        addButton.Click += (_, _) => add();
        var goButton = new Button { Content = "Aller", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0) };
        goButton.Click += (_, _) => go();
        DockPanel.SetDock(addButton, Dock.Right);
        DockPanel.SetDock(goButton, Dock.Right);
        header.Children.Add(addButton);
        header.Children.Add(goButton);
        header.Children.Add(title);

        var content = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        content.Children.Add(header);
        content.Children.Add(new ScrollViewer { Content = Rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Child = content;
    }

    public void SetCurrent(bool current)
    {
        BorderThickness = new Thickness(current ? 5 : 2);
        Background = current ? new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEB)) : Brushes.White;
    }

    private static Color ColorOf(Zone zone) => zone switch
    {
        Zone.Up => Color.FromRgb(0x7F, 0x7F, 0x7F),
        Zone.Down => Color.FromRgb(0x70, 0x92, 0xBE),
        Zone.Left => Color.FromRgb(0xA3, 0x49, 0xA4),
        Zone.Right => Color.FromRgb(0x99, 0xD9, 0xEA),
        _ => Color.FromRgb(0xED, 0x1C, 0x24),
    };
}
