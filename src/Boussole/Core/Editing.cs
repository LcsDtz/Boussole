namespace Boussole.Core;

/// <summary>Ce qu'on tire sur une mini-fenêtre : un bord, un coin, ou tout le bloc.</summary>
[Flags]
public enum Grip { Left = 1, Top = 2, Right = 4, Bottom = 8, Move = Left | Top | Right | Bottom }

/// <summary>Calculs de la carte, en fractions d'écran : déplacer, redimensionner, trouver une place.</summary>
public static class Editing
{
    public const double MinSize = 0.15;
    private const double SnapDistance = 0.025;
    private static readonly double[] Marks = [0, 0.25, 1.0 / 3, 0.5, 2.0 / 3, 0.75, 1];

    /// <summary>Remet le rectangle entièrement dans l'écran, aimanté aux repères et aux bords des voisines.</summary>
    public static RelativeRect Place(RelativeRect rect, IReadOnlyCollection<RelativeRect> others)
    {
        var width = Math.Clamp(rect.Width, MinSize, 1);
        var height = Math.Clamp(rect.Height, MinSize, 1);
        var (guidesX, guidesY) = Guides(others);
        var x = SnapSpan(rect.X, width, guidesX);
        var y = SnapSpan(rect.Y, height, guidesY);
        return Tidy(Math.Clamp(x, 0, 1 - width), Math.Clamp(y, 0, 1 - height), width, height);
    }

    /// <summary>Tire les bords désignés de (dx, dy) ; les autres ne bougent pas.</summary>
    public static RelativeRect Resize(RelativeRect rect, Grip grip, double dx, double dy, IReadOnlyCollection<RelativeRect> others)
    {
        var (guidesX, guidesY) = Guides(others);
        double left = rect.X, top = rect.Y, right = rect.X + rect.Width, bottom = rect.Y + rect.Height;
        if (grip.HasFlag(Grip.Left)) left = Limit(Snap(left + dx, guidesX), 0, right - MinSize);
        if (grip.HasFlag(Grip.Right)) right = Limit(Snap(right + dx, guidesX), left + MinSize, 1);
        if (grip.HasFlag(Grip.Top)) top = Limit(Snap(top + dy, guidesY), 0, bottom - MinSize);
        if (grip.HasFlag(Grip.Bottom)) bottom = Limit(Snap(bottom + dy, guidesY), top + MinSize, 1);
        return Tidy(left, top, right - left, bottom - top);
    }

    // Évite les 0,49999999999999994 dans la configuration.
    private static RelativeRect Tidy(double x, double y, double width, double height) =>
        new(Math.Round(x, 6), Math.Round(y, 6), Math.Round(width, 6), Math.Round(height, 6));

    /// <summary>La place la moins encombrée pour une fenêtre de cette taille, au plus près du milieu.</summary>
    public static RelativeRect FindSpot(double width, double height, IReadOnlyCollection<RelativeRect> others)
    {
        var best = new RelativeRect((1 - width) / 2, (1 - height) / 2, width, height);
        var bestScore = double.MaxValue;
        for (var i = 0; i <= 4; i++)
        for (var j = 0; j <= 4; j++)
        {
            var candidate = new RelativeRect((1 - width) * i / 4, (1 - height) * j / 4, width, height);
            var score = others.Sum(other => Overlap(candidate, other)) * 100 + Math.Abs(i - 2) + Math.Abs(j - 2) * 1.01;
            if (score < bestScore) (best, bestScore) = (candidate, score);
        }
        return best;
    }

    private static double Overlap(RelativeRect a, RelativeRect b) =>
        Math.Max(0, Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X)) *
        Math.Max(0, Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y));

    private static (List<double> X, List<double> Y) Guides(IReadOnlyCollection<RelativeRect> others) => (
        [.. Marks, .. others.SelectMany(o => new[] { o.X, o.X + o.Width })],
        [.. Marks, .. others.SelectMany(o => new[] { o.Y, o.Y + o.Height })]);

    private static double Snap(double value, List<double> guides)
    {
        var nearest = guides.MinBy(guide => Math.Abs(guide - value));
        return Math.Abs(nearest - value) <= SnapDistance ? nearest : value;
    }

    // Aimante le bord de début ou celui de fin, selon celui qui est le plus près d'un repère.
    private static double SnapSpan(double start, double size, List<double> guides)
    {
        var atStart = Snap(start, guides) - start;
        var atEnd = Snap(start + size, guides) - (start + size);
        if (atStart == 0) return start + atEnd;
        if (atEnd == 0) return start + atStart;
        return start + (Math.Abs(atStart) <= Math.Abs(atEnd) ? atStart : atEnd);
    }

    private static double Limit(double value, double min, double max) => Math.Clamp(value, Math.Min(min, max), max);
}
