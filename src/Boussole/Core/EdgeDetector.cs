namespace Boussole.Core;

/// <summary>Détecte une souris maintenue contre un bord de l'écran.</summary>
public sealed class EdgeDetector
{
    private Direction? _edge;
    private long _since;
    private bool _fired;

    public Direction? Update(int x, int y, PixelRect screen, bool buttonDown, long now, int delayMs)
    {
        var edge = buttonDown ? null : EdgeAt(x, y, screen);
        if (edge != _edge)
        {
            _edge = edge;
            _since = now;
            _fired = false;
        }
        if (edge is null || _fired || now - _since < delayMs) return null;

        // Un seul déclenchement tant que la souris n'a pas quitté le bord.
        _fired = true;
        return edge;
    }

    // Seule la moitié centrale de chaque bord compte : les coins restent libres
    // (croix des fenêtres, menu Démarrer, horloge).
    private static Direction? EdgeAt(int x, int y, PixelRect s)
    {
        var middleX = x >= s.X + s.Width / 4 && x < s.Right - s.Width / 4;
        var middleY = y >= s.Y + s.Height / 4 && y < s.Bottom - s.Height / 4;
        if (middleY && x >= s.X && x <= s.X + 1) return Direction.Left;
        if (middleY && x >= s.Right - 2 && x < s.Right) return Direction.Right;
        if (middleX && y >= s.Y && y <= s.Y + 1) return Direction.Up;
        if (middleX && y >= s.Bottom - 2 && y < s.Bottom) return Direction.Down;
        return null;
    }
}
