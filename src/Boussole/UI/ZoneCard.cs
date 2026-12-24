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
    private readonly TextBlock _neighbour = new()
    {
        Text = "⚠ écran voisin",
        Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 0, 0),
        Visibility = Visibility.Collapsed,
        ToolTip = "Un autre écran se trouve de ce côté : des fenêtres peuvent s'y montrer pendant un glissement.\n" +
                  "Désactive ce côté pour que rien n'y passe.",
    };
    private readonly Button _go = new() { Content = "Aller", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _add = new() { Content = "+ Ajouter", Padding = new Thickness(8, 2, 8, 2) };

    public Zone Zone { get; }

    /// <summary>La miniature de l'écran, où sont posées les mini-fenêtres.</summary>
    public Canvas Mini { get; } = new();

    /// <summary>Désactiver ou réactiver un côté ; au milieu, le verrouiller.</summary>
    public Button Option { get; } = new() { Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0) };

    public ZoneCard(Zone zone, Action go, Action add, Action option)
    {
        Zone = zone;
        Background = Brushes.White;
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
        _add.Click += (_, _) => add();
        _go.Click += (_, _) => go();
        Option.Click += (_, _) => option();
        System.Windows.Automation.AutomationProperties.SetName(_add, $"Ajouter à {ZoneMap.Label(zone)}");
        System.Windows.Automation.AutomationProperties.SetName(_go, $"Aller à {ZoneMap.Label(zone)}");
        foreach (var button in new[] { _add, _go, Option })
        {
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
        }
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        _neighbour.HorizontalAlignment = HorizontalAlignment.Left;
        header.Children.Add(_neighbour);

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

    /// <summary>Met les boutons et les messages en accord avec les réglages du plan.</summary>
    public void SetState(AppConfig config, bool neighbour)
    {
        var open = config.IsOpen(Zone);
        var center = Zone == Zone.Center;
        Option.Content = center
            ? config.LockCenter ? "🔒 Verrouillé" : "🔓 Verrouiller"
            : open ? "Désactiver" : "Réactiver";
        Option.FontWeight = center && config.LockCenter ? FontWeights.Bold : FontWeights.Normal;
        Option.ToolTip = center
            ? "Verrouillé, le milieu reste en place : les autres écrans glissent par-dessus."
            : "Côté désactivé : on n'y va plus, et rien ne passe par ce bord de l'écran. " +
              "Quand tu vas à l'opposé, le milieu reste en place.";
        System.Windows.Automation.AutomationProperties.SetName(Option, center
            ? "Verrouiller le milieu"
            : $"Activer ou désactiver {ZoneMap.Label(Zone)}");

        _go.Visibility = _add.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _neighbour.Visibility = open && neighbour ? Visibility.Visible : Visibility.Collapsed;
        _empty.Text = open ? "Vide" : "Côté désactivé";
        Mini.Opacity = open ? 1 : 0.35;
        BorderBrush = new SolidColorBrush(open ? ColorOf(Zone) : Color.FromRgb(0xD1, 0xD5, 0xDB));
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
