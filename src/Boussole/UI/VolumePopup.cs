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
    private bool _allMuted;

    public ToggleButton Mute { get; } = new() { Width = 30, Height = 26, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets") };
    public Slider Volume { get; } = new() { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

    /// <summary>Pour un navigateur : tout couper, puisque le bouton de gauche ne coupe alors que cette fenêtre.</summary>
    public Button All { get; } = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 3, 8, 3), FontSize = 11 };

    /// <summary>La fenêtre dont on règle le son, tant que le volet est ouvert.</summary>
    public WindowEntry? Entry { get; private set; }

    public event Action<WindowEntry, float>? VolumeChosen;
    public event Action<WindowEntry, bool>? MuteChosen;
    public event Action<WindowEntry, bool>? AllChosen;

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

        All.Click += (_, _) =>
        {
            if (Entry is { } entry) AllChosen?.Invoke(entry, !_allMuted);
        };

        var controls = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
        DockPanel.SetDock(Mute, Dock.Left);
        controls.Children.Add(Mute);
        controls.Children.Add(Volume);

        var content = new StackPanel { Width = 230 };
        content.Children.Add(_name);
        content.Children.Add(controls);
        content.Children.Add(_status);
        content.Children.Add(All);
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

    public void Open(WindowEntry entry, string app, UIElement under, AudioState? audio, MuteStatus? window)
    {
        Entry = entry;
        _name.Text = app;
        _popup.PlacementTarget = under;
        Update(audio, window);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>« window » : l'état de cette seule fenêtre, quand son navigateur sait la couper à part.</summary>
    public void Update(AudioState? audio, MuteStatus? window)
    {
        _updating = true;
        _allMuted = audio?.Muted == true;
        var muted = _allMuted || window is not (null or MuteStatus.None);
        Volume.IsEnabled = audio is not null;
        // Tout est coupé : rétablir une seule fenêtre ne ferait rien entendre.
        Mute.IsEnabled = window is null ? audio is not null : !_allMuted;
        All.Visibility = window is not null && audio is not null ? Visibility.Visible : Visibility.Collapsed;
        All.Content = _allMuted ? "Rétablir toutes ses fenêtres" : "Couper toutes ses fenêtres";
        // Ne pas déplacer le curseur sous la souris pendant qu'on le fait glisser.
        if (!Volume.IsMouseCaptureWithin) Volume.Value = (audio?.Volume ?? 0) * 100;
        Mute.IsChecked = muted;
        Mute.Content = muted ? "\uE74F" : "\uE767";
        Mute.ToolTip = (muted, window is null) switch
        {
            (true, true) => "Réactiver le son",
            (true, false) => "Réactiver le son de cette fenêtre",
            (false, true) => "Couper le son",
            (false, false) => "Couper le son de cette fenêtre seulement",
        };
        _status.Text = _allMuted && window is not null ? "Toutes ses fenêtres sont coupées."
            : window is MuteStatus.Muted ? "Cette fenêtre est coupée. Le volume règle toutes ses fenêtres."
            : window is MuteStatus.Waiting ? "Cette fenêtre sera coupée dès qu'elle jouera du son."
            : window is not null && audio is not null ? $"Volume de toutes ses fenêtres : {Volume.Value:0} %"
            : audio is null
            ? "Cette application n'a pas encore émis de son : fais-lui jouer quelque chose."
            : $"Volume : {Volume.Value:0} %{(audio.Muted ? " (coupé)" : "")}";
        _updating = false;
    }
}
