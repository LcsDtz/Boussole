using System.Text.Json.Serialization;

namespace Boussole.Core;

/// <summary>Les cinq écrans du plan, disposés en croix.</summary>
public enum Zone { Center, Up, Down, Left, Right }

public enum Direction { Up, Down, Left, Right }

/// <summary>Rectangle en pixels physiques, coordonnées écran.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;

    public bool ContainsPoint(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public bool Intersects(PixelRect other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public PixelRect Intersect(PixelRect other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        return new PixelRect(x, y, Math.Max(0, Math.Min(Right, other.Right) - x), Math.Max(0, Math.Min(Bottom, other.Bottom) - y));
    }

    public bool IsCloseTo(PixelRect other, int tolerance = 4) =>
        Math.Abs(X - other.X) <= tolerance && Math.Abs(Y - other.Y) <= tolerance &&
        Math.Abs(Width - other.Width) <= tolerance && Math.Abs(Height - other.Height) <= tolerance;
}

/// <summary>Rectangle exprimé en fractions de la zone de travail de l'écran (0 à 1).</summary>
public readonly record struct RelativeRect(double X, double Y, double Width, double Height)
{
    public PixelRect ToPixels(PixelRect area)
    {
        // Arrondir les bords (et non les tailles) évite les interstices entre deux cases voisines.
        var left = area.X + (int)Math.Round(X * area.Width);
        var top = area.Y + (int)Math.Round(Y * area.Height);
        var right = area.X + (int)Math.Round((X + Width) * area.Width);
        var bottom = area.Y + (int)Math.Round((Y + Height) * area.Height);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    public static RelativeRect FromPixels(PixelRect r, PixelRect area) => new(
        (r.X - area.X) / (double)area.Width,
        (r.Y - area.Y) / (double)area.Height,
        r.Width / (double)area.Width,
        r.Height / (double)area.Height);
}

public static class ZoneMap
{
    /// <summary>Place de l'écran sur le plan, en nombre d'écrans depuis le centre.</summary>
    public static (int X, int Y) Offset(Zone zone) => zone switch
    {
        Zone.Up => (0, -1),
        Zone.Down => (0, 1),
        Zone.Left => (-1, 0),
        Zone.Right => (1, 0),
        _ => (0, 0),
    };

    public static Zone? At(int x, int y) => (x, y) switch
    {
        (0, 0) => Zone.Center,
        (0, -1) => Zone.Up,
        (0, 1) => Zone.Down,
        (-1, 0) => Zone.Left,
        (1, 0) => Zone.Right,
        _ => null,
    };

    /// <summary>Les côtés de l'écran du plan où se trouve un autre écran : ce qui sort par là s'y verrait.</summary>
    public static IReadOnlyCollection<Zone> Neighbours(PixelRect plan, IEnumerable<PixelRect> others)
    {
        var sides = new HashSet<Zone>();
        foreach (var other in others)
        {
            var beside = other.Y < plan.Bottom && plan.Y < other.Bottom;
            var stacked = other.X < plan.Right && plan.X < other.Right;
            if (beside && other.Right <= plan.X) sides.Add(Zone.Left);
            if (beside && other.X >= plan.Right) sides.Add(Zone.Right);
            if (stacked && other.Bottom <= plan.Y) sides.Add(Zone.Up);
            if (stacked && other.Y >= plan.Bottom) sides.Add(Zone.Down);
        }
        return sides;
    }

    public static string Label(Zone zone) => zone switch
    {
        Zone.Up => "Haut",
        Zone.Down => "Bas",
        Zone.Left => "Gauche",
        Zone.Right => "Droite",
        _ => "Centre",
    };
}
