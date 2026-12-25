using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Boussole.Core;

namespace Boussole.UI;

/// <summary>Les cinq scènes : un clic charge celle qui est enregistrée, ou remplit un emplacement libre.</summary>
internal sealed class SceneBar : UniformGrid
{
    private static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public event Action<int>? LoadRequested;
    public event Action<int>? SaveRequested;
    public event Action<int>? RenameRequested;
    public event Action<int>? DeleteRequested;

    public SceneBar()
    {
        Columns = AppConfig.SceneCount;
    }

    public void Refresh(AppConfig config)
    {
        Children.Clear();
        for (var i = 0; i < AppConfig.SceneCount; i++) Children.Add(Slot(config, i));
    }

    private UIElement Slot(AppConfig config, int index)
    {
        var scene = config.Scenes[index];
        var active = scene is not null && config.ActiveScene == index;
        var shortcut = config.ShortcutFor(ShortcutAction.Scene1 + index);

        var name = new TextBlock
        {
            Text = scene?.Name ?? $"Scène {index + 1}",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var detail = new TextBlock
        {
            Text = scene is null ? "Libre : cliquer pour enregistrer" : shortcut.IsNone ? Count(scene) : ShortcutText.Of(shortcut),
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(detail);

        var face = new DockPanel();
        var picture = Thumbnail(scene);
        DockPanel.SetDock(picture, Dock.Left);
        face.Children.Add(picture);
        face.Children.Add(texts);

        var card = new Button
        {
            Content = face,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 8, scene is null ? 10 : 36, 8),
            BorderThickness = new Thickness(active ? 2 : 1),
            MinHeight = 62,
            ToolTip = scene is null
                ? "Enregistrer ici la disposition actuelle"
                : $"Charger « {scene.Name} » : {Count(scene)}",
        };
        card.SetResourceReference(Control.BackgroundProperty, active ? "AccentSoft" : "Surface");
        card.SetResourceReference(Control.BorderBrushProperty, active ? "Accent" : "Border");
        AutomationProperties.SetName(card, $"Scène {index + 1}");
        card.Click += (_, _) =>
        {
            if (config.Scenes[index] is null) SaveRequested?.Invoke(index);
            else LoadRequested?.Invoke(index);
        };

        var slot = new Grid { Margin = new Thickness(6, 0, 6, 0) };
        slot.Children.Add(card);
        if (scene is null) return slot;

        var save = Small("\uE74E", "Remplacer par la disposition actuelle", $"Enregistrer la scène {index + 1}");
        save.Click += (_, _) => SaveRequested?.Invoke(index);
        var more = Small("\uE712", "Renommer ou vider", $"Options de la scène {index + 1}");
        var menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom };
        menu.Items.Add(Item("Renommer", () => RenameRequested?.Invoke(index)));
        menu.Items.Add(Item("Vider cet emplacement", () => DeleteRequested?.Invoke(index)));
        more.Click += (_, _) => menu.IsOpen = true;
        card.ContextMenu = menu;

        var actions = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        actions.Children.Add(save);
        actions.Children.Add(more);
        slot.Children.Add(actions);
        return slot;
    }

    private static string Count(Scene scene) =>
        scene.Windows.Count == 1 ? "1 fenêtre" : $"{scene.Windows.Count} fenêtres";

    private static Button Small(string glyph, string tip, string name)
    {
        var button = new Button { Content = glyph, FontFamily = Glyphs, FontSize = 13, Width = 28, Height = 24, ToolTip = tip };
        button.SetResourceReference(StyleProperty, "QuietButton");
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, name);
        return button;
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    // La croix en miniature, avec les fenêtres à leur place : on reconnaît sa scène d'un coup d'œil.
    private static Canvas Thumbnail(Scene? scene)
    {
        const double width = 19, height = 13, gap = 2;
        var canvas = new Canvas { Width = 3 * width + 2 * gap, Height = 3 * height + 2 * gap, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var zone in Enum.GetValues<Zone>())
        {
            var (x, y) = ZoneMap.Offset(zone);
            double left = (x + 1) * (width + gap), top = (y + 1) * (height + gap);
            var cell = new Rectangle { Width = width, Height = height, RadiusX = 2, RadiusY = 2 };
            cell.SetResourceReference(Shape.FillProperty, "SurfaceAlt");
            if (scene is null)
            {
                cell.StrokeDashArray = [2, 2];
                cell.SetResourceReference(Shape.StrokeProperty, "Border");
            }
            Flowers.Add(canvas, cell, left, top);
            foreach (var entry in scene?.Windows.Where(w => w.Zone == zone) ?? [])
            {
                var area = entry.Area;
                var window = new Rectangle
                {
                    Width = Math.Max(2, Math.Min(area.Width, 1) * width - 1),
                    Height = Math.Max(2, Math.Min(area.Height, 1) * height - 1),
                    RadiusX = 1,
                    RadiusY = 1,
                };
                window.SetResourceReference(Shape.FillProperty, zone == Zone.Center ? "ZoneCenter" : "Primary");
                Flowers.Add(canvas, window, left + Math.Clamp(area.X, 0, 0.9) * width, top + Math.Clamp(area.Y, 0, 0.9) * height);
            }
        }
        return canvas;
    }
}
