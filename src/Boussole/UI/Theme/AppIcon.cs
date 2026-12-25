using System.Windows;
using System.Windows.Media;

namespace Boussole.UI;

/// <summary>
/// L'icône : cinq petites fenêtres en croix (le plan), celle du milieu fleurie d'un sakura. Dessinée en 256×256 ;
/// en petit, les détails disparaissent pour que la croix reste lisible.
/// </summary>
internal static class AppIcon
{
    public static DrawingGroup Draw(bool detailed)
    {
        var icon = new DrawingGroup();
        using var context = icon.Open();

        var background = new LinearGradientBrush(Color.FromRgb(0x9B, 0x6B, 0xEB), Color.FromRgb(0x4A, 0x1F, 0x8F), 60);
        context.DrawRoundedRectangle(background, null, new Rect(4, 4, 248, 248), 58, 58);

        // En petit, des cases plus grosses et moins d'espace.
        double size = detailed ? 66 : 70, gap = detailed ? 8 : 6, middle = 128 - size / 2;
        foreach (var (x, y) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
            Window(context, new Rect(middle + x * (size + gap), middle + y * (size + gap), size, size),
                Color.FromRgb(0xD8, 0xC3, 0xFA), Color.FromRgb(0xB3, 0x8E, 0xEE), detailed);
        var center = new Rect(middle, middle, size, size);
        Window(context, center, Colors.White, Color.FromRgb(0xF4, 0x8F, 0xB1), detailed);

        if (detailed) Blossom(context, new Point(128, center.Top + 41), 21);
        else context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xE0, 0x57, 0x8B)), null, new Point(128, 128), 17, 17);
        return icon;
    }

    private static void Window(DrawingContext context, Rect place, Color body, Color bar, bool detailed)
    {
        context.PushClip(new RectangleGeometry(place, 14, 14));
        context.DrawRectangle(new SolidColorBrush(body), null, place);
        if (detailed) context.DrawRectangle(new SolidColorBrush(bar), null, new Rect(place.X, place.Y, place.Width, 16));
        context.Pop();
    }

    private static void Blossom(DrawingContext context, Point at, double radius)
    {
        var petal = Geometry.Parse(
            "M 0,0 C -6,-10 -24,-22 -20,-40 C -18,-48 -10,-53 -5,-49 L 0,-42 L 5,-49 C 10,-53 18,-48 20,-40 C 24,-22 6,-10 0,0 Z");
        var pink = new SolidColorBrush(Color.FromRgb(0xF0, 0x80, 0xAB));
        for (var i = 0; i < 5; i++)
        {
            var transform = new TransformGroup();
            transform.Children.Add(new ScaleTransform(radius / 50, radius / 50));
            transform.Children.Add(new RotateTransform(72 * i));
            transform.Children.Add(new TranslateTransform(at.X, at.Y));
            context.PushTransform(transform);
            context.DrawGeometry(pink, null, petal);
            context.Pop();
        }
        context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x6E)), null, at, radius * 0.22, radius * 0.22);
    }
}
