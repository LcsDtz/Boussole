using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Une fenêtre ouverte, telle qu'on la propose à l'ajout.</summary>
internal sealed record Candidate(WindowInfo Window, ImageSource? Icon, string App);

/// <summary>Choix d'une fenêtre ouverte à ajouter à une zone.</summary>
internal sealed class PickerWindow : Window
{
    private readonly ListBox _list = new();

    public WindowInfo? Selected => (_list.SelectedItem as ListBoxItem)?.Tag as WindowInfo;

    public PickerWindow(IReadOnlyList<Candidate> candidates, string zoneName)
    {
        ThemeManager.Dress(this);
        Title = $"Ajouter dans la zone « {zoneName} »";
        Width = 560;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        foreach (var (window, icon, app) in candidates.OrderBy(c => c.App, StringComparer.CurrentCultureIgnoreCase))
        {
            var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var picture = new Image { Source = icon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(picture, Dock.Left);
            line.Children.Add(picture);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = window.Title, TextTrimming = TextTrimming.CharacterEllipsis });
            var detail = new TextBlock { Text = app, FontSize = 11 };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            texts.Children.Add(detail);
            line.Children.Add(texts);

            var item = new ListBoxItem { Content = line, Tag = window };
            System.Windows.Automation.AutomationProperties.SetName(item, $"{window.Title}  —  {app}");
            item.MouseDoubleClick += (_, _) => DialogResult = true;
            _list.Items.Add(item);
        }

        var ok = Dialogs.Primary("Ajouter");
        ok.Click += (_, _) =>
        {
            if (Selected is not null) DialogResult = true;
        };
        var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 96, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(10, 0, 0, 0) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var hint = new TextBlock
        {
            Text = "Un onglet de navigateur doit d'abord être détaché dans sa propre fenêtre.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };

        var content = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(hint, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        content.Children.Add(hint);
        content.Children.Add(buttons);
        content.Children.Add(_list);
        Content = content;
    }
}
