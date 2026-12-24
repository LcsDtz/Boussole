using System.Text.Json.Serialization;

namespace Boussole.Core;

/// <summary>Les cinq zones du plan, disposées en croix.</summary>
public enum Zone { Center, Up, Down, Left, Right }

public enum Direction { Up, Down, Left, Right }

/// <summary>Emplacements prédéfinis d'une fenêtre dans sa zone.</summary>
public enum Slot { Full, LeftHalf, RightHalf, TopLeft, BottomLeft, BigRight, Custom }

/// <summary>Rectangle en pixels physiques, coordonnées écran.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;

    public bool ContainsPoint(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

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

public static class Slots
{
    public static RelativeRect Rect(Slot slot) => slot switch
    {
        Slot.LeftHalf => new(0, 0, 0.5, 1),
        Slot.RightHalf => new(0.5, 0, 0.5, 1),
        Slot.TopLeft => new(0, 0, 0.3, 0.36),
        Slot.BottomLeft => new(0, 0.36, 0.3, 0.64),
        Slot.BigRight => new(0.3, 0, 0.7, 1),
        _ => new(0, 0, 1, 1),
    };

    public static string Label(Slot slot) => slot switch
    {
        Slot.Full => "Plein écran",
        Slot.LeftHalf => "Moitié gauche",
        Slot.RightHalf => "Moitié droite",
        Slot.TopLeft => "Petit, en haut à gauche",
        Slot.BottomLeft => "Moyen, en bas à gauche",
        Slot.BigRight => "Grand, à droite",
        _ => "Personnalisée",
    };
}

public static class ZoneMap
{
    /// <summary>Zone voisine dans la direction demandée, ou la zone de départ s'il n'y en a pas.</summary>
    public static Zone Move(Zone from, Direction direction) => (from, direction) switch
    {
        (Zone.Center, Direction.Up) => Zone.Up,
        (Zone.Center, Direction.Down) => Zone.Down,
        (Zone.Center, Direction.Left) => Zone.Left,
        (Zone.Center, Direction.Right) => Zone.Right,
        (Zone.Up, Direction.Down) => Zone.Center,
        (Zone.Down, Direction.Up) => Zone.Center,
        (Zone.Left, Direction.Right) => Zone.Center,
        (Zone.Right, Direction.Left) => Zone.Center,
        _ => from,
    };

    public static string Label(Zone zone) => zone switch
    {
        Zone.Up => "Haut",
        Zone.Down => "Bas",
        Zone.Left => "Gauche",
        Zone.Right => "Droite",
        _ => "Centre",
    };
}
