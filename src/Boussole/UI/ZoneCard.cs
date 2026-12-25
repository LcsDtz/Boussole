using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Un écran du plan sur la carte : son titre et sa miniature, à la couleur de son côté.</summary>
internal sealed class ZoneCard : Border
{
    private static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly TextBlock _empty = new()
    {
        Text = "Vide",
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _neighbour = new()
    {
        Text = "⚠ écran voisin",
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 0, 0),
        Visibility = Visibility.Collapsed,
        ToolTip = "Un autre écran se trouve de ce côté : des fenêtres peuvent s'y montrer pendant un glissement.\n" +
                  "Désactive ce côté pour que rien n'y passe.",
    };
    // La fleur qui marque l'écran qu'on regarde.
    private readonly Canvas _flower = new() { Width = 24, Height = 22, Visibility = Visibility.Collapsed };
    private readonly TextBlock _glyph = new() { FontFamily = Glyphs, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
    private readonly TextBlock _optionText = new();
    private readonly Button _go = new() { Content = "Aller", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _add = new() { Content = "+ Ajouter", Padding = new Thickness(10, 2, 10, 2) };

    public Zone Zone { get; }

    /// <summary>La miniature de l'écran, où sont posées les mini-fenêtres.</summary>
    public Canvas Mini { get; } = new();

    /// <summary>Désactiver ou réactiver un côté ; au milieu, le verrouiller.</summary>
    public Button Option { get; } = new() { Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0) };

    public ZoneCard(Zone zone, Action go, Action add, Action option)
    {
        Zone = zone;
        CornerRadius = new CornerRadius(14);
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
        Flowers.Add(_flower, Flowers.Sakura(22), 10, 12);
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _neighbour.SetResourceReference(TextBlock.ForegroundProperty, "Warning");

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        _add.Click += (_, _) => add();
        _go.Click += (_, _) => go();
        Option.Click += (_, _) => option();
        var face = new StackPanel { Orientation = Orientation.Horizontal };
        if (zone == Zone.Center) face.Children.Add(_glyph);
        face.Children.Add(_optionText);
        Option.Content = face;
        AutomationProperties.SetName(_add, $"Ajouter à {ZoneMap.Label(zone)}");
        AutomationProperties.SetName(_go, $"Aller à {ZoneMap.Label(zone)}");
        foreach (var button in new[] { _add, _go, Option })
        {
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
        }
        DockPanel.SetDock(_flower, Dock.Left);
        header.Children.Add(_flower);
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        _neighbour.HorizontalAlignment = HorizontalAlignment.Left;
        header.Children.Add(_neighbour);

        var screen = new Grid();
        var glass = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(-1) };
        glass.SetResourceReference(BackgroundProperty, "Screen");
        glass.SetResourceReference(BorderBrushProperty, "Border");
        screen.Children.Add(glass);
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
        BorderThickness = new Thickness(current ? 4 : 2);
        Padding = new Thickness(current ? 8 : 10);
        SetResourceReference(BackgroundProperty, current ? "Current" : "Surface");
        _flower.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Met les boutons et les messages en accord avec les réglages du plan.</summary>
    public void SetState(AppConfig config, bool neighbour)
    {
        var open = config.IsOpen(Zone);
        var center = Zone == Zone.Center;
        _optionText.Text = center
            ? config.LockCenter ? "Verrouillé" : "Verrouiller"
            : open ? "Désactiver" : "Réactiver";
        _glyph.Text = config.LockCenter ? "\uE72E" : "\uE785";
        Option.FontWeight = center && config.LockCenter ? FontWeights.Bold : FontWeights.Normal;
        Option.ToolTip = center
            ? "Verrouillé, le milieu reste en place : les autres écrans glissent par-dessus."
            : "Côté désactivé : on n'y va plus, et rien ne passe par ce bord de l'écran. " +
              "Quand tu vas à l'opposé, le milieu reste en place.";
        AutomationProperties.SetName(Option, center
            ? "Verrouiller le milieu"
            : $"Activer ou désactiver {ZoneMap.Label(Zone)}");

        _go.Visibility = _add.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _neighbour.Visibility = open && neighbour ? Visibility.Visible : Visibility.Collapsed;
        _empty.Text = open ? "Vide" : "Côté désactivé";
        Mini.Opacity = open ? 1 : 0.35;
        SetResourceReference(BorderBrushProperty, open ? $"Zone{Zone}" : "Border");
    }

    public void SetEmpty(bool empty) => _empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
}
