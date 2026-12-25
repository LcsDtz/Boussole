using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>Le volet de volume qui s'ouvre sous le bouton son d'une mini-fenêtre.</summary>
internal sealed class VolumePopup
{
    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly TextBlock _name = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _status = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private bool _updating;

    public ToggleButton Mute { get; } = new() { Width = 30, Height = 26, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets") };
    public Slider Volume { get; } = new() { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

    /// <summary>La fenêtre dont on règle le son, tant que le volet est ouvert.</summary>
    public WindowEntry? Entry { get; private set; }

    public event Action<WindowEntry, float>? VolumeChosen;
    public event Action<WindowEntry, bool>? MuteChosen;

    public VolumePopup()
    {
        System.Windows.Automation.AutomationProperties.SetName(Volume, "Volume");
        System.Windows.Automation.AutomationProperties.SetName(Mute, "Couper le son");
        _status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        // Checked et Unchecked plutôt que Click : les outils d'accessibilité basculent le bouton sans cliquer.
        RoutedEventHandler muteChanged = (_, _) =>
        {
            if (!_updating && Entry is { } entry) MuteChosen?.Invoke(entry, Mute.IsChecked == true);
        };
        Mute.Checked += muteChanged;
        Mute.Unchecked += muteChanged;
        Volume.ValueChanged += (_, e) =>
        {
            if (!_updating && Entry is { } entry) VolumeChosen?.Invoke(entry, (float)(e.NewValue / 100));
        };

        var controls = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
        DockPanel.SetDock(Mute, Dock.Left);
        controls.Children.Add(Mute);
        controls.Children.Add(Volume);

        var content = new StackPanel { Width = 230 };
        content.Children.Add(_name);
        content.Children.Add(controls);
        content.Children.Add(_status);
        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = content,
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Surface");
        frame.SetResourceReference(Border.BorderBrushProperty, "Primary");
        // Le volet n'hérite de rien : on lui redonne la couleur du texte.
        frame.SetResourceReference(TextElement.ForegroundProperty, "Text");
        _popup.Child = frame;
        _popup.Closed += (_, _) => Entry = null;
    }

    public void Open(WindowEntry entry, string app, UIElement under, AudioState? audio)
    {
        Entry = entry;
        _name.Text = app;
        _popup.PlacementTarget = under;
        Update(audio);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    public void Update(AudioState? audio)
    {
        _updating = true;
        Volume.IsEnabled = Mute.IsEnabled = audio is not null;
        // Ne pas déplacer le curseur sous la souris pendant qu'on le fait glisser.
        if (!Volume.IsMouseCaptureWithin) Volume.Value = (audio?.Volume ?? 0) * 100;
        Mute.IsChecked = audio?.Muted == true;
        Mute.Content = audio?.Muted == true ? "\uE74F" : "\uE767";
        Mute.ToolTip = audio?.Muted == true ? "Réactiver le son" : "Couper le son";
        _status.Text = audio is null
            ? "Cette application n'a pas encore émis de son : fais-lui jouer quelque chose."
            : $"Volume : {Volume.Value:0} %{(audio.Muted ? " (coupé)" : "")}";
        _updating = false;
    }
}
