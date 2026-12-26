using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>
/// La « mini-application » d'une fenêtre sur la carte : son titre au milieu, le son en haut à gauche, la croix
/// en haut à droite. On la tient pour la déplacer, on tire un bord pour la redimensionner.
/// </summary>
internal sealed class WindowTile : Grid
{
    private const double Edge = 6;
    private const double Corner = 10;
    private static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Border _frame = new() { BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8) };
    private readonly StackPanel _text = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _app = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _title = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };

    public WindowEntry Entry { get; }
    public Thumb Body { get; } = MakeThumb(Cursors.SizeAll);
    public Button SoundButton { get; } = MakeButton("\uE767", "Primary", "PrimaryText");
    public Button CloseButton { get; } = MakeButton("\uE8BB", "Danger", null);

    /// <summary>Les poignées de redimensionnement, par bord ou coin.</summary>
    public Dictionary<Grip, Thumb> Handles { get; } = [];

    public WindowTile(WindowEntry entry, ImageSource? icon)
    {
        Entry = entry;

        // Un DockPanel, pour qu'un long nom soit coupé par des points plutôt que rogné.
        var name = new DockPanel { HorizontalAlignment = HorizontalAlignment.Center };
        if (icon is not null)
            name.Children.Add(new Image { Source = icon, Width = 14, Height = 14, Margin = new Thickness(0, 0, 5, 0) });
        name.Children.Add(_app);
        _text.Children.Add(name);
        _text.Children.Add(_title);
        _frame.Child = _text;
        _frame.SetResourceReference(Border.BackgroundProperty, "Surface");

        // La barre de titre de la mini-fenêtre.
        var bar = new Border { Height = 29, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(7, 7, 0, 0), Margin = new Thickness(1.5, 1.5, 1.5, 0) };
        bar.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");

        Children.Add(_frame);
        Children.Add(bar);
        Children.Add(Body);

        AddHandle(Grip.Left, Cursors.SizeWE, HorizontalAlignment.Left, VerticalAlignment.Stretch, Edge, double.NaN);
        AddHandle(Grip.Right, Cursors.SizeWE, HorizontalAlignment.Right, VerticalAlignment.Stretch, Edge, double.NaN);
        AddHandle(Grip.Top, Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, Edge);
        AddHandle(Grip.Bottom, Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, Edge);
        AddHandle(Grip.Left | Grip.Top, Cursors.SizeNWSE, HorizontalAlignment.Left, VerticalAlignment.Top, Corner, Edge);
        AddHandle(Grip.Right | Grip.Top, Cursors.SizeNESW, HorizontalAlignment.Right, VerticalAlignment.Top, Corner, Edge);
        AddHandle(Grip.Left | Grip.Bottom, Cursors.SizeNESW, HorizontalAlignment.Left, VerticalAlignment.Bottom, Corner, Corner);
        AddHandle(Grip.Right | Grip.Bottom, Cursors.SizeNWSE, HorizontalAlignment.Right, VerticalAlignment.Bottom, Corner, Corner);

        SoundButton.HorizontalAlignment = HorizontalAlignment.Left;
        CloseButton.HorizontalAlignment = HorizontalAlignment.Right;
        SoundButton.Margin = new Thickness(Edge, 5, 0, 0);
        CloseButton.Margin = new Thickness(0, 5, Edge, 0);
        Children.Add(SoundButton);
        Children.Add(CloseButton);
    }

    /// <summary>Adapte le texte à la place disponible.</summary>
    public void Fit(double width, double height)
    {
        Width = width;
        Height = height;
        _text.Visibility = height >= 46 ? Visibility.Visible : Visibility.Collapsed;
        _title.Visibility = height >= 72 ? Visibility.Visible : Visibility.Collapsed;
        _text.Margin = new Thickness(6, height >= 90 ? 8 : 26, 6, 0);
    }

    public void Update(string app, string title, string? problem, bool open, bool muted, bool warning)
    {
        _app.Text = app;
        _title.Text = problem ?? title;
        _title.SetResourceReference(TextBlock.ForegroundProperty, warning ? "Warning" : "Muted");
        _frame.SetResourceReference(Border.BorderBrushProperty, warning ? "Warning" : "Primary");
        _frame.Opacity = problem is null || warning ? 1 : 0.5;
        Body.ToolTip = $"{app}\n{problem ?? title}\n\nGlisse pour déplacer, tire un bord pour redimensionner.\nDouble-clic : aller la voir. Clic droit : autres choix.";
        SoundButton.Content = muted ? "\uE74F" : "\uE767";
        SoundButton.ToolTip = muted ? "Son coupé" : "Volume";
        CloseButton.ToolTip = open ? "Fermer l'application" : "Enlever cette case";
        AutomationProperties.SetName(Body, app);
        AutomationProperties.SetName(SoundButton, $"Son de {app}");
        AutomationProperties.SetName(CloseButton, $"Fermer {app}");
    }

    private void AddHandle(Grip grip, Cursor cursor, HorizontalAlignment horizontal, VerticalAlignment vertical, double width, double height)
    {
        var thumb = MakeThumb(cursor);
        thumb.HorizontalAlignment = horizontal;
        thumb.VerticalAlignment = vertical;
        thumb.Width = width;
        thumb.Height = height;
        Handles[grip] = thumb;
        Children.Add(thumb);
    }

    // Une poignée invisible : seul le curseur change.
    private static Thumb MakeThumb(Cursor cursor)
    {
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        return new Thumb { Cursor = cursor, Template = new ControlTemplate(typeof(Thumb)) { VisualTree = area } };
    }

    private static Button MakeButton(string glyph, string colour, string? foreground)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetResourceReference(Border.BackgroundProperty, colour);
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        label.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(label);

        var button = new Button
        {
            Content = glyph,
            Width = 22,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Top,
            FontFamily = Glyphs,
            FontSize = 11,
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = face },
        };
        if (foreground is not null) button.SetResourceReference(Control.ForegroundProperty, foreground);
        return button;
    }
}
