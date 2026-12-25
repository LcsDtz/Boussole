using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Ce que propose la présentation au sujet de l'installation.</summary>
internal enum InstallOffer { None, Install, Update }

/// <summary>La présentation du premier lancement : trois gestes, et l'installation si elle reste à faire.</summary>
internal sealed class WelcomeWindow : Window
{
    private readonly CheckBox _desktop = new() { Content = "Ajouter une icône sur le Bureau", IsChecked = true };
    private readonly CheckBox _startup = new() { Content = "Lancer Boussole au démarrage de Windows", Margin = new Thickness(0, 8, 0, 0) };

    public bool InstallRequested { get; private set; }
    public bool DesktopShortcut => _desktop.IsChecked == true;
    public bool StartWithWindows => _startup.IsChecked == true;

    public WelcomeWindow(Func<ShortcutAction, Shortcut> shortcutFor, InstallOffer offer)
    {
        ThemeManager.Dress(this);
        Title = "Bienvenue dans Boussole";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var content = new StackPanel { Margin = new Thickness(26, 20, 26, 22) };

        var art = new Canvas { Height = 88 };
        var branch = Flowers.Branch();
        branch.RenderTransform = new ScaleTransform(0.68, 0.68);
        Flowers.Add(art, branch, 190, -8);
        Flowers.Add(art, new Image { Source = new DrawingImage(AppIcon.Draw(detailed: true)), Width = 72, Height = 72 }, 0, 4);
        content.Children.Add(art);

        content.Children.Add(new TextBlock { Text = "Un bureau plus grand que ton écran", FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14) });

        content.Children.Add(Step("\uE710", "Range tes fenêtres",
            "Sur la carte, clique sur « Ajouter » dans un des cinq écrans et choisis une fenêtre ouverte."));
        content.Children.Add(Step("\uE7C2", "Glisse d'un écran à l'autre",
            $"{ShortcutText.Directions(shortcutFor, ShortcutAction.Up)} : maintiens pour faire défiler. " +
            $"{ShortcutText.Of(shortcutFor(ShortcutAction.Map))} rouvre la carte."));
        content.Children.Add(Step("\uE74E", "Enregistre des scènes",
            "Jusqu'à cinq dispositions (travail, jeu, stream…). Boussole propose de rouvrir les applications fermées."));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        if (offer == InstallOffer.None)
        {
            var go = Dialogs.Primary("C'est parti");
            go.IsCancel = true;
            go.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(go);
        }
        else
        {
            var box = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 6, 0, 0) };
            box.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            var choices = new StackPanel();
            choices.Children.Add(new TextBlock
            {
                Text = offer == InstallOffer.Install
                    ? "Installe Boussole pour la retrouver dans le menu Démarrer. Aucun droit d'administrateur n'est demandé."
                    : "Une version est déjà installée : celle-ci la remplacera. Tes scènes et réglages sont gardés.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
            });
            choices.Children.Add(_desktop);
            choices.Children.Add(_startup);
            box.Child = choices;
            content.Children.Add(box);

            var install = Dialogs.Primary(offer == InstallOffer.Install ? "Installer" : "Mettre à jour");
            install.Click += (_, _) =>
            {
                InstallRequested = true;
                DialogResult = true;
            };
            var later = new Button { Content = "Utiliser sans installer", IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(10, 0, 0, 0) };
            buttons.Children.Add(install);
            buttons.Children.Add(later);
        }
        content.Children.Add(buttons);
        Content = content;
    }

    private static UIElement Step(string glyph, string title, string text)
    {
        var icon = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
        var symbol = new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 17,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        symbol.SetResourceReference(TextBlock.ForegroundProperty, "Primary");
        icon.Child = symbol;

        var description = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        description.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold });
        texts.Children.Add(description);

        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        line.Children.Add(texts);
        return line;
    }
}
