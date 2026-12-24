using System.Windows;
using System.Windows.Controls;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Choix d'une fenêtre ouverte à ajouter à une zone.</summary>
internal sealed class PickerWindow : Window
{
    private readonly ListBox _list = new();

    public WindowInfo? Selected => (_list.SelectedItem as ListBoxItem)?.Tag as WindowInfo;

    public PickerWindow(IReadOnlyList<WindowInfo> windows, string zoneName)
    {
        Title = $"Ajouter dans la zone « {zoneName} »";
        Width = 560;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        foreach (var window in windows.OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3) };
            line.Children.Add(new Image
            {
                Source = WindowIcons.For(window.Handle),
                Width = 16,
                Height = 16,
                Margin = new Thickness(0, 0, 8, 0),
            });
            line.Children.Add(new TextBlock { Text = $"{window.Title}  —  {window.ProcessName}" });
            var item = new ListBoxItem { Content = line, Tag = window };
            item.MouseDoubleClick += (_, _) => DialogResult = true;
            _list.Items.Add(item);
        }

        var ok = new Button { Content = "Ajouter", IsDefault = true, Width = 90, Padding = new Thickness(0, 3, 0, 3), Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) =>
        {
            if (Selected is not null) DialogResult = true;
        };
        var cancel = new Button { Content = "Annuler", IsCancel = true, Width = 90, Padding = new Thickness(0, 3, 0, 3) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var hint = new TextBlock
        {
            Text = "Un onglet de navigateur doit d'abord être détaché dans sa propre fenêtre.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };

        var content = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(hint, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        content.Children.Add(hint);
        content.Children.Add(buttons);
        content.Children.Add(_list);
        Content = content;
    }
}
