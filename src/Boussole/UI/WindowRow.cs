using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>La ligne d'une fenêtre : où elle est, son volume, la retirer ou la fermer.</summary>
internal sealed class WindowRow : Border
{
    private readonly TextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = new() { FontSize = 11, Foreground = Brushes.Gray, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ToggleButton _mute = new() { Width = 28, Height = 24, FontFamily = new FontFamily("Segoe MDL2 Assets") };
    private readonly Slider _volume = new() { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
    private readonly Button _close = new() { Content = "Fermer", Padding = new Thickness(8, 1, 8, 1) };
    private bool _updating;

    public WindowEntry Entry { get; }
    public event Action<Slot>? SlotChosen;
    public event Action<Zone>? ZoneChosen;
    public event Action<float>? VolumeChosen;
    public event Action<bool>? MuteChosen;
    public event Action? RemoveRequested;
    public event Action? CloseRequested;

    public WindowRow(WindowEntry entry, ImageSource? icon)
    {
        Entry = entry;
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB));
        BorderThickness = new Thickness(0, 1, 0, 0);
        Padding = new Thickness(0, 6, 0, 8);

        var heading = new DockPanel();
        if (icon is not null)
        {
            var image = new Image { Source = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) };
            heading.Children.Add(image);
        }
        heading.Children.Add(_title);

        var choices = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var zones = Choice(Enum.GetValues<Zone>(), ZoneMap.Label, entry.Zone, zone => ZoneChosen?.Invoke(zone));
        zones.Margin = new Thickness(0, 0, 6, 0);
        zones.ToolTip = "Zone";
        // « Personnalisée » résulte d'un déplacement à la main : on ne la propose que quand c'est le cas.
        var available = Enum.GetValues<Slot>().Where(s => s != Slot.Custom || entry.Slot == Slot.Custom).ToArray();
        var slots = Choice(available, Slots.Label, entry.Slot, slot => SlotChosen?.Invoke(slot));
        slots.ToolTip = "Position dans la zone";
        Grid.SetColumn(slots, 1);
        choices.Children.Add(zones);
        choices.Children.Add(slots);

        var controls = new DockPanel();
        var remove = new Button { Content = "Retirer", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Enlever du plan sans fermer" };
        remove.Click += (_, _) => RemoveRequested?.Invoke();
        _close.Click += (_, _) => CloseRequested?.Invoke();
        // Checked et Unchecked plutôt que Click : les outils d'accessibilité basculent le bouton sans cliquer.
        RoutedEventHandler muteChanged = (_, _) =>
        {
            if (!_updating) MuteChosen?.Invoke(_mute.IsChecked == true);
        };
        _mute.Checked += muteChanged;
        _mute.Unchecked += muteChanged;
        _volume.ValueChanged += (_, e) =>
        {
            if (!_updating) VolumeChosen?.Invoke((float)(e.NewValue / 100));
        };
        DockPanel.SetDock(_mute, Dock.Left);
        DockPanel.SetDock(_close, Dock.Right);
        DockPanel.SetDock(remove, Dock.Right);
        controls.Children.Add(_mute);
        controls.Children.Add(_close);
        controls.Children.Add(remove);
        controls.Children.Add(_volume);

        var content = new StackPanel();
        content.Children.Add(heading);
        content.Children.Add(_status);
        content.Children.Add(choices);
        content.Children.Add(controls);
        Child = content;
    }

    public void Update(nint handle, bool blocked, AudioState? audio)
    {
        var open = handle != 0;
        _title.Text = open ? Win32WindowSystem.TitleOf(handle) : Entry.Title;
        _title.ToolTip = _title.Text;
        _title.Opacity = open ? 1 : 0.5;
        _status.Text = !open ? $"{Entry.ProcessName} · pas ouverte"
            : blocked ? $"⚠ {Entry.ProcessName} · lancée en administrateur, déplacement refusé"
            : !NativeMethods.IsWindowVisible(handle) ? $"{Entry.ProcessName} · masquée (zone de notification)"
            : Entry.ProcessName;
        _status.Foreground = blocked ? Brushes.DarkOrange : Brushes.Gray;
        _close.IsEnabled = open && !blocked;

        _updating = true;
        _volume.IsEnabled = _mute.IsEnabled = audio is not null;
        _volume.ToolTip = audio is null ? "Cette application n'a pas encore émis de son" : $"Volume : {audio.Volume * 100:0} %";
        // Ne pas déplacer le curseur sous la souris pendant qu'on le fait glisser.
        if (!_volume.IsMouseCaptureWithin) _volume.Value = (audio?.Volume ?? 0) * 100;
        _mute.IsChecked = audio?.Muted == true;
        _mute.Content = audio?.Muted == true ? "\uE74F" : "\uE767";
        _mute.ToolTip = audio?.Muted == true ? "Réactiver le son" : "Couper le son";
        _updating = false;
    }

    private static ComboBox Choice<T>(T[] values, Func<T, string> label, T selected, Action<T> chosen) where T : struct, Enum
    {
        var box = new ComboBox();
        foreach (var value in values) box.Items.Add(label(value));
        box.SelectedIndex = Array.IndexOf(values, selected);
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) chosen(values[box.SelectedIndex]);
        };
        return box;
    }
}
