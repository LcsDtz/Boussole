using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Boussole.UI;

/// <summary>
/// Sakuras et lys dessinés au trait, sans image : ils suivent les couleurs du thème. Chaque dessin est centré sur
/// son point (0, 0) : on le pose avec Canvas.Left et Canvas.Top.
/// </summary>
internal static class Flowers
{
    // Un pétale de cerisier, pointe échancrée, long de 50.
    private const string Petal =
        "M 0,0 C -6,-10 -24,-22 -20,-40 C -18,-48 -10,-53 -5,-49 L 0,-42 L 5,-49 C 10,-53 18,-48 20,-40 C 24,-22 6,-10 0,0 Z";

    // Un tépale de lys, effilé, long de 66.
    private const string Tepal = "M 0,0 C -9,-10 -18,-34 0,-68 C 18,-34 9,-10 0,0 Z";

    public static Canvas Sakura(double size, double turn = 0)
    {
        var flower = New(size / 100);
        for (var i = 0; i < 5; i++) flower.Children.Add(Shape(Petal, "Petal", turn + 72 * i));
        for (var i = 0; i < 5; i++) flower.Children.Add(Shape(Petal, "PetalLight", turn + 72 * i, 0.55));
        for (var i = 0; i < 7; i++)
        {
            var angle = turn + 36 + 360.0 / 7 * i;
            flower.Children.Add(Stroke("M 0,0 L 0,-17", "Heart", 1.3, angle));
            flower.Children.Add(Dot(0, -18, 2.2, "Stamen", angle));
        }
        flower.Children.Add(Dot(0, 0, 5, "Heart", 0));
        return flower;
    }

    public static Canvas Lily(double size, double turn = 0)
    {
        var flower = New(size / 136);
        foreach (var angle in new[] { 60, 180, 300 }) flower.Children.Add(Shape(Tepal, "LilyShade", turn + angle, 0.92));
        foreach (var angle in new[] { 0, 120, 240 })
        {
            flower.Children.Add(Shape(Tepal, "Lily", turn + angle));
            flower.Children.Add(Stroke("M 0,-6 Q 2,-30 0,-56", "LilyVein", 1.1, turn + angle));
            foreach (var (x, y) in new[] { (-4.0, -20.0), (5.0, -25.0), (-2.0, -30.0), (3.0, -15.0) })
                flower.Children.Add(Dot(x, y, 1.3, "LilyVein", turn + angle));
        }
        foreach (var angle in new[] { 25, 100, 160, 215, 320 })
        {
            flower.Children.Add(Stroke("M 0,0 Q 8,-18 4,-36", "Leaf", 1.4, turn + angle));
            var anther = Dot(4, -37, 2.2, "Stamen", turn + angle);
            anther.Height = 7;
            flower.Children.Add(anther);
        }
        return flower;
    }

    public static Path Loose(double size, double turn)
    {
        var petal = Shape(Petal, "Petal", turn, size / 50);
        petal.Opacity = 0.8;
        return petal;
    }

    /// <summary>Un rameau fleuri qui part vers la droite et le bas, long d'environ 340.</summary>
    public static Canvas Branch()
    {
        var branch = New(1);
        branch.Children.Add(Stroke("M 0,8 C 60,14 96,52 150,56 C 206,60 244,44 318,72", "Branch", 6, 0));
        branch.Children.Add(Stroke("M 86,40 C 100,70 118,84 128,112", "Branch", 3.5, 0));
        branch.Children.Add(Stroke("M 176,56 C 196,34 214,24 236,16", "Branch", 3, 0));
        branch.Children.Add(Stroke("M 256,57 C 270,82 282,92 300,108", "Branch", 2.5, 0));

        foreach (var (x, y, turn) in new[] { (114.0, 74.0, 30.0), (210.0, 40.0, -20.0), (288.0, 70.0, 55.0) })
            Add(branch, Shape("M 0,0 C 8,-12 24,-12 32,0 C 24,12 8,12 0,0 Z", "Leaf", turn), x, y);
        foreach (var (x, y, r) in new[] { (238.0, 14.0, 6.0), (303.0, 111.0, 6.5), (20.0, 6.0, 5.0), (320.0, 70.0, 5.5) })
            Add(branch, Dot(0, 0, r, "Petal", 0), x, y);
        foreach (var (x, y, size, turn) in new[]
                 {
                     (66.0, 24.0, 62.0, 12.0), (130.0, 118.0, 54.0, -8.0), (160.0, 52.0, 70.0, 25.0),
                     (226.0, 22.0, 44.0, 40.0), (258.0, 62.0, 56.0, -20.0), (108.0, 62.0, 34.0, 5.0),
                 })
            Add(branch, Sakura(size, turn), x, y);
        return branch;
    }

    public static void Add(Canvas canvas, UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        canvas.Children.Add(element);
    }

    private static Canvas New(double scale) => new()
    {
        IsHitTestVisible = false,
        RenderTransform = new ScaleTransform(scale, scale),
    };

    private static Path Shape(string data, string colour, double angle, double scale = 1)
    {
        var path = new Path { Data = Geometry.Parse(data) };
        path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
        var transform = new TransformGroup();
        transform.Children.Add(new ScaleTransform(scale, scale));
        transform.Children.Add(new RotateTransform(angle));
        path.RenderTransform = transform;
        return path;
    }

    private static Path Stroke(string data, string colour, double width, double angle)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = width,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new RotateTransform(angle),
        };
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, colour);
        return path;
    }

    private static Path Dot(double x, double y, double radius, string colour, double angle)
    {
        var path = new Path { Data = new EllipseGeometry(new Point(x, y), radius, radius), RenderTransform = new RotateTransform(angle) };
        path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
        return path;
    }
}
