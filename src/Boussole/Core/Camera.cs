namespace Boussole.Core;

/// <summary>
/// Ce que l'écran regarde sur le plan, en nombre d'écrans : (0, 0) le centre, (1, 0) l'écran de droite,
/// (0.5, 0) à cheval entre les deux. La vue suit la croix : ligne du milieu ou colonne du milieu.
/// </summary>
public sealed class Camera
{
    /// <summary>En dessous de cette durée, c'est un appui bref.</summary>
    public const double TapSeconds = 0.2;

    private const double Speed = 1.1;   // écrans par seconde quand la touche est maintenue
    private const double Easing = 14;   // vivacité de la fin du glissement
    private const double Magnet = 0.06; // on se cale sur un écran si on s'arrête tout près

    private Direction? _held;
    private double _heldFor;
    private (double X, double Y) _tapTarget;
    private (double X, double Y)? _target;

    public double X { get; private set; }
    public double Y { get; private set; }
    public bool Moving => _held is not null || _target is not null;

    /// <summary>L'écran le plus proche de ce qu'on regarde.</summary>
    public Zone Nearest => ZoneMap.At(Round(X), Math.Abs(X) >= 0.5 ? 0 : Round(Y)) ?? Zone.Center;

    /// <summary>Les écrans où la vue peut aller : devant un côté coupé, elle s'arrête au milieu.</summary>
    public Func<Zone, bool> IsOpen { get; set; } = _ => true;

    /// <summary>Début d'un appui : la vue part tout de suite ; <see cref="Release"/> décide où elle s'arrête.</summary>
    public void Press(Direction direction, double step)
    {
        step = Math.Clamp(step, 0.1, 1);
        // Deux appuis rapprochés s'additionnent : on repart de la destination prévue.
        var from = _target ?? (X, Y);
        var (dx, dy) = Vector(direction);
        // Rien de ce côté : la touche ne sert alors qu'à en revenir.
        if (from.X * dx + from.Y * dy >= 0 && !IsOpen(Side(direction))) return;
        _tapTarget = dx != 0 ? (ClampX(NextStop(from.X, dx, step)), 0) : (0, ClampY(NextStop(from.Y, dy, step)));
        _held = direction;
        _heldFor = 0;
        _target = null;
    }

    public void Release()
    {
        if (_held is null) return;
        _held = null;
        _target = _heldFor <= TapSeconds ? _tapTarget : (Settled(X), Settled(Y));
    }

    public void GlideTo(Zone zone)
    {
        if (!IsOpen(zone)) return;
        _held = null;
        var (x, y) = ZoneMap.Offset(zone);
        _target = (x, y);
    }

    public void JumpTo(Zone zone)
    {
        if (!IsOpen(zone)) return;
        _held = null;
        _target = null;
        (X, Y) = ZoneMap.Offset(zone);
    }

    /// <summary>Fait avancer la vue ; faux si elle était déjà à l'arrêt.</summary>
    public bool Advance(double seconds)
    {
        if (_held is { } direction)
        {
            _heldFor += seconds;
            var distance = Speed * seconds;
            var (dx, dy) = Vector(direction);
            if (_heldFor <= TapSeconds)
            {
                // Pendant la durée d'un appui bref, on ne dépasse pas la destination de cet appui.
                Travel(_tapTarget, distance);
            }
            else if (dx != 0)
            {
                // Vers les côtés depuis le haut ou le bas : on revient d'abord sur la ligne du milieu.
                if (Y != 0) Y = Approach(Y, 0, distance * 2);
                else X = ClampX(X + dx * distance);
            }
            else
            {
                if (X != 0) X = Approach(X, 0, distance * 2);
                else Y = ClampY(Y + dy * distance);
            }
            return true;
        }

        if (_target is not { } target) return false;
        var remaining = OnOtherArm(target)
            ? Math.Abs(X) + Math.Abs(Y) + Math.Abs(target.X) + Math.Abs(target.Y)
            : Math.Abs(target.X - X) + Math.Abs(target.Y - Y);
        var eased = remaining * (1 - Math.Exp(-Easing * seconds));
        if (remaining - eased < 0.003)
        {
            (X, Y) = target;
            _target = null;
        }
        else
        {
            Travel(target, eased);
        }
        return true;
    }

    private bool OnOtherArm((double X, double Y) target) => X != target.X && Y != target.Y;

    private double ClampX(double x) => Math.Clamp(x, IsOpen(Zone.Left) ? -1 : 0, IsOpen(Zone.Right) ? 1 : 0);

    private double ClampY(double y) => Math.Clamp(y, IsOpen(Zone.Up) ? -1 : 0, IsOpen(Zone.Down) ? 1 : 0);

    private static Zone Side(Direction direction) => direction switch
    {
        Direction.Up => Zone.Up,
        Direction.Down => Zone.Down,
        Direction.Left => Zone.Left,
        _ => Zone.Right,
    };

    // Avance le long de la croix : d'une branche à l'autre, on passe par le centre, jamais en diagonale.
    private void Travel((double X, double Y) target, double distance)
    {
        if (OnOtherArm(target))
        {
            var leg = Math.Min(distance, Math.Abs(X) + Math.Abs(Y));
            X = Approach(X, 0, leg);
            Y = Approach(Y, 0, leg);
            distance -= leg;
        }
        X = Approach(X, target.X, distance);
        Y = Approach(Y, target.Y, distance);
    }

    private static (int X, int Y) Vector(Direction direction) => direction switch
    {
        Direction.Up => (0, -1),
        Direction.Down => (0, 1),
        Direction.Left => (-1, 0),
        _ => (1, 0),
    };

    // Le prochain multiple du pas dans la direction demandée : les arrêts restent réguliers.
    private static double NextStop(double from, int sign, double step)
    {
        var units = from / step;
        var next = sign > 0 ? Math.Floor(units + 1e-6) + 1 : Math.Ceiling(units - 1e-6) - 1;
        return Math.Clamp(next * step, -1, 1);
    }

    private static double Approach(double value, double target, double distance) =>
        value < target ? Math.Min(value + distance, target) : Math.Max(value - distance, target);

    private static double Settled(double value) => Math.Abs(value - Math.Round(value)) < Magnet ? Math.Round(value) : value;

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
