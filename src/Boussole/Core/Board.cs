namespace Boussole.Core;

/// <summary>
/// Le plan : cinq écrans en croix, sur lesquels la vue glisse. Les fenêtres ne sont jamais intégrées à
/// Boussole, elles sont déplacées : celles que la vue touche suivent son mouvement, les autres sont rangées.
/// </summary>
public sealed class Board
{
    // Après un mouvement, Windows envoie des changements de fenêtre active qui ne viennent pas de l'utilisateur.
    private const int QuietMs = 500;
    private const double Epsilon = 0.002;

    private readonly IWindowSystem windows;
    private readonly AppConfig config;
    private readonly Func<long> _clock;
    // La session précédente s'est arrêtée sans rendre les fenêtres : leur position actuelle n'est pas l'origine.
    private readonly bool _interrupted;
    private readonly Dictionary<Guid, nint> _handles = [];
    // Ce qu'on a obtenu après le dernier placement à l'arrêt : un écart signale un geste de l'utilisateur.
    private readonly Dictionary<Guid, (PixelRect Bounds, bool Maximized)> _settled = [];
    private readonly HashSet<Guid> _shown = [];
    private readonly HashSet<Guid> _blocked = [];
    // Après la croix d'une mini-fenêtre : les autres fenêtres déjà ouvertes, que la case ne doit pas accaparer.
    private readonly Dictionary<Guid, HashSet<nint>> _ignored = [];
    private nint _lastForeground;
    private nint _lastFocused;
    private nint _focusAfterMove;
    private long _quietUntil;

    public Board(IWindowSystem windows, AppConfig config, Func<long>? clock = null)
    {
        this.windows = windows;
        this.config = config;
        _clock = clock ?? (() => Environment.TickCount64);
        _interrupted = config.InUse;
        config.InUse = true;
    }

    public Camera Camera { get; } = new();
    public Zone Current => Camera.Nearest;
    public AppConfig Config => config;
    public event Action? Changed;

    public nint HandleOf(WindowEntry entry) => _handles.GetValueOrDefault(entry.Id);

    /// <summary>Vrai si Windows a refusé de déplacer la fenêtre.</summary>
    public bool IsBlocked(WindowEntry entry) => _blocked.Contains(entry.Id);

    public WindowEntry? EntryFor(nint handle) =>
        handle == 0 ? null : config.Windows.FirstOrDefault(entry => HandleOf(entry) == handle);

    public bool IsInView(WindowEntry entry) => ViewOf(entry) is not null;

    // ----- Mouvements de la vue -----

    /// <summary>Début d'un appui sur une flèche.</summary>
    public void Press(Direction direction)
    {
        Capture();
        _focusAfterMove = 0;
        Camera.Press(direction, config.ScrollStep);
    }

    public void Release() => Camera.Release();

    public void GlideTo(Zone zone, nint focus = 0)
    {
        Capture();
        _focusAfterMove = focus;
        Camera.GlideTo(zone);
    }

    public void JumpTo(Zone zone, nint focus = 0)
    {
        Capture();
        _focusAfterMove = focus;
        Camera.JumpTo(zone);
        Settle();
    }

    /// <summary>Une image du mouvement. Faux quand la vue est arrêtée.</summary>
    public bool Advance(double seconds)
    {
        if (!Camera.Advance(seconds)) return false;
        if (Camera.Moving)
        {
            Layout(settled: false);
            return true;
        }
        Settle();
        return false;
    }

    // ----- Contenu du plan -----

    public WindowEntry Add(WindowInfo window, Zone zone)
    {
        if (EntryFor(window.Handle) is { } existing)
        {
            Move(existing, zone, existing.Rect);
            return existing;
        }

        var handle = window.Handle;
        windows.Recover(handle);
        var (width, height) = PreferredSize(handle);
        var entry = new WindowEntry
        {
            Zone = zone,
            Rect = Editing.FindSpot(width, height, RectsIn(zone)),
            ProcessName = window.ProcessName,
            ClassName = window.ClassName,
            Title = window.Title,
        };
        RememberOriginal(entry, handle);
        config.Windows.Add(entry);
        _handles[entry.Id] = handle;
        Present(entry);
        Changed?.Invoke();
        return entry;
    }

    public IReadOnlyList<RelativeRect> RectsIn(Zone zone, WindowEntry? except = null) =>
        config.Windows.Where(e => e.Zone == zone && e != except).Select(e => e.Area).ToList();

    /// <summary>Déplace ou redimensionne une fenêtre depuis la carte.</summary>
    public void Move(WindowEntry entry, Zone zone, RelativeRect rect)
    {
        Capture();
        entry.Zone = zone;
        entry.Rect = rect;
        entry.Maximized = false;
        // La dernière touchée passe devant, sur la carte comme à l'écran.
        config.Windows.Remove(entry);
        config.Windows.Add(entry);
        Present(entry);
        if (_shown.Contains(entry.Id)) windows.Raise(HandleOf(entry));
        Changed?.Invoke();
    }

    /// <summary>Retire la fenêtre du plan sans la fermer.</summary>
    public void Remove(WindowEntry entry)
    {
        Release(entry);
        config.Windows.Remove(entry);
        Forget(entry.Id);
        _handles.Remove(entry.Id);
        Changed?.Invoke();
    }

    /// <summary>Rend toutes les fenêtres comme avant et vide les cinq écrans.</summary>
    public void Clear()
    {
        foreach (var entry in config.Windows) Release(entry);
        config.Windows.Clear();
        _handles.Clear();
        _settled.Clear();
        _shown.Clear();
        _blocked.Clear();
        Camera.JumpTo(Zone.Center);
        Changed?.Invoke();
    }

    /// <summary>Ferme l'application ; si elle l'est déjà, enlève sa case.</summary>
    public void Close(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0)
        {
            Remove(entry);
            return;
        }
        // On l'amène à l'écran d'abord : une demande de confirmation doit être visible.
        if (ViewOf(entry) is null) JumpTo(entry.Zone, handle);
        _ignored[entry.Id] = windows.ListWindows().Select(window => window.Handle).Where(h => h != handle).ToHashSet();
        windows.Close(handle);
    }

    // ----- Suivi de Windows -----

    /// <summary>Replace tout, par exemple après un changement d'écran.</summary>
    public void Reapply()
    {
        _settled.Clear();
        Layout(settled: true);
    }

    /// <summary>Oublie les fenêtres fermées et rattache celles qui viennent d'apparaître.</summary>
    public bool Refresh()
    {
        var changed = false;
        foreach (var (id, handle) in _handles.ToList())
        {
            if (windows.Exists(handle)) continue;
            _handles.Remove(id);
            Forget(id);
            changed = true;
        }

        WindowEntry? follow = null;
        var missing = config.Windows.Where(entry => !_handles.ContainsKey(entry.Id)).ToList();
        if (missing.Count > 0)
        {
            var taken = _handles.Values.ToHashSet();
            var open = windows.ListWindows().Where(window => !taken.Contains(window.Handle)).ToList();
            bool Allowed(WindowEntry entry, WindowInfo window) =>
                !_ignored.TryGetValue(entry.Id, out var ignored) || !ignored.Contains(window.Handle);
            foreach (var (entry, window) in WindowMatcher.Match(missing, open, Allowed))
            {
                _ignored.Remove(entry.Id);
                windows.Recover(window.Handle);
                _handles[entry.Id] = window.Handle;
                if (!_interrupted || entry.OriginalRect is null) RememberOriginal(entry, window.Handle);
                changed = true;
                if (Camera.Moving) continue;

                // Une application qu'on vient de lancer ne doit pas disparaître : on glisse vers son écran.
                if (ViewOf(entry) is null && windows.Foreground == window.Handle) follow = entry;
                else if (!windows.IsMinimized(window.Handle)) Present(entry);
            }
        }

        if (follow is not null) GlideTo(follow.Zone, HandleOf(follow));
        if (changed) Changed?.Invoke();
        return changed;
    }

    /// <summary>Une fenêtre est devenue active (clic dans la barre des tâches, Alt+Tab, lancement).</summary>
    public void HandleActivated(nint handle)
    {
        var root = windows.RootOwner(handle);
        if (EntryFor(root) is null && config.Windows.Any(e => !_handles.ContainsKey(e.Id))) Refresh();

        var previous = _lastForeground;
        _lastForeground = root;
        if (EntryFor(root) is not { } entry) return;
        _lastFocused = root;
        if (Camera.Moving || _clock() < _quietUntil) return;

        // Visible même en partie : on ne bouge pas la vue sous les yeux de l'utilisateur.
        if (ViewOf(entry) is not null)
        {
            if (!windows.IsMinimized(root) && !windows.IsShowing(root)) Present(entry);
            return;
        }
        // Posée à la main sur un autre écran : on la laisse s'y utiliser.
        if (!windows.IsMinimized(root) && windows.IsOnOtherScreen(windows.GetOuterBounds(root))) return;

        // Quand la fenêtre active est réduite ou fermée, Windows en active une autre de son choix,
        // parfois une fenêtre rangée. Ce n'est pas une demande de changer d'écran.
        var fallback = previous != 0 && previous != root &&
            (!windows.Exists(previous) || windows.IsMinimized(previous) || !windows.IsVisible(previous));
        if (fallback)
        {
            FocusView(0);
            return;
        }

        GlideTo(entry.Zone, root);
    }

    /// <summary>
    /// Reporte sur le plan les fenêtres que l'utilisateur a déplacées ou redimensionnées à l'écran.
    /// Une fenêtre poussée vers un écran voisin y est rattachée.
    /// </summary>
    public bool Capture()
    {
        if (Camera.Moving) return false;
        var area = windows.WorkArea;
        var changed = false;

        foreach (var entry in config.Windows)
        {
            var handle = HandleOf(entry);
            if (handle == 0 || !_settled.TryGetValue(entry.Id, out var before)) continue;
            if (!windows.Exists(handle) || !windows.IsVisible(handle) || windows.IsMinimized(handle)) continue;

            var now = windows.GetOuterBounds(handle);
            if (windows.IsMaximized(handle))
            {
                if (!entry.Maximized) changed = entry.Maximized = true;
                _settled[entry.Id] = (now, true);
                continue;
            }

            if (!before.Maximized && now.IsCloseTo(before.Bounds, 2)) continue;
            if (!windows.IsShowing(handle)) continue;
            // Emmenée sur un autre écran : sa place sur le plan ne change pas, et on la montre en entier.
            if (windows.IsOnOtherScreen(now) && !windows.IsOnOtherScreen(before.Bounds))
            {
                windows.Unclip(handle);
                continue;
            }

            // La position dans la vue : absolue quand elle quitte le plein écran, sinon décalée de ce qui a bougé.
            RelativeRect view;
            if (before.Maximized)
            {
                view = RelativeRect.FromPixels(windows.GetBounds(handle), area);
            }
            else
            {
                var old = InView(entry);
                view = new RelativeRect(
                    old.X + (now.X - before.Bounds.X) / (double)area.Width,
                    old.Y + (now.Y - before.Bounds.Y) / (double)area.Height,
                    old.Width + (now.Width - before.Bounds.Width) / (double)area.Width,
                    old.Height + (now.Height - before.Bounds.Height) / (double)area.Height);
            }

            entry.Maximized = false;
            Attach(entry, view);
            windows.UpdateClip(handle);
            _settled[entry.Id] = (windows.GetOuterBounds(handle), false);
            changed = true;
        }

        if (changed) Changed?.Invoke();
        return changed;
    }

    /// <summary>Rend toutes les fenêtres à l'écran. Appelé à la fermeture de Boussole.</summary>
    public void RestoreAll()
    {
        Capture();
        foreach (var entry in config.Windows) Release(entry);
        _settled.Clear();
        _shown.Clear();
        config.InUse = false;
    }

    // ----- Placement -----

    private RelativeRect InView(WindowEntry entry)
    {
        var (x, y) = ZoneMap.Offset(entry.Zone);
        var area = entry.Area;
        return area with { X = x + area.X - Camera.X, Y = y + area.Y - Camera.Y };
    }

    private RelativeRect? ViewOf(WindowEntry entry)
    {
        var view = InView(entry);
        var visible = view.X < 1 - Epsilon && view.X + view.Width > Epsilon &&
                      view.Y < 1 - Epsilon && view.Y + view.Height > Epsilon;
        return visible ? view : null;
    }

    // L'inverse de InView : reporte sur le plan un rectangle vu à l'écran.
    private void Attach(WindowEntry entry, RelativeRect view)
    {
        var worldX = view.X + Camera.X;
        var worldY = view.Y + Camera.Y;
        var zone = ZoneMap.At((int)Math.Floor(worldX + view.Width / 2), (int)Math.Floor(worldY + view.Height / 2));
        if (zone is { } found) entry.Zone = found;
        var (x, y) = ZoneMap.Offset(entry.Zone);
        entry.Rect = view with { X = worldX - x, Y = worldY - y };
    }

    private void Settle()
    {
        Layout(settled: true);
        FocusView(_focusAfterMove);
        _focusAfterMove = 0;
        _quietUntil = _clock() + QuietMs;
        Changed?.Invoke();
    }

    private void Layout(bool settled)
    {
        // Ce qui est visible d'abord, pour ne pas laisser de vide entre les deux.
        foreach (var entry in config.Windows)
        {
            var handle = HandleOf(entry);
            if (handle != 0 && !windows.IsMinimized(handle) && ViewOf(entry) is { } view) Show(entry, handle, view, settled);
        }
        foreach (var entry in config.Windows)
        {
            var handle = HandleOf(entry);
            if (handle != 0 && (windows.IsMinimized(handle) || ViewOf(entry) is null)) Hide(entry, handle);
        }
    }

    // Demande explicite : la fenêtre est rouverte si elle était réduite.
    private void Present(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0) return;
        if (ViewOf(entry) is { } view) Show(entry, handle, view, settled: !Camera.Moving);
        else Hide(entry, handle);
    }

    private void Show(WindowEntry entry, nint handle, RelativeRect view, bool settled)
    {
        if (!windows.Place(handle, view.ToPixels(windows.WorkArea), settled))
        {
            _blocked.Add(entry.Id);
            return;
        }
        _blocked.Remove(entry.Id);
        if (_shown.Add(entry.Id)) windows.Raise(handle);

        if (!settled)
        {
            _settled.Remove(entry.Id);
            return;
        }
        var (x, y) = ZoneMap.Offset(entry.Zone);
        var maximize = entry.Maximized && Math.Abs(Camera.X - x) < Epsilon && Math.Abs(Camera.Y - y) < Epsilon;
        if (maximize) windows.Maximize(handle);
        _settled[entry.Id] = (windows.GetOuterBounds(handle), maximize);
    }

    private void Hide(WindowEntry entry, nint handle)
    {
        var wasShown = _shown.Remove(entry.Id);
        _settled.Remove(entry.Id);
        if (windows.IsMinimized(handle) || (!wasShown && !windows.IsShowing(handle))) return;
        if (windows.Park(handle)) _blocked.Remove(entry.Id);
        else _blocked.Add(entry.Id);
    }

    private void Release(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0 || !windows.Exists(handle)) return;
        var target = entry.OriginalRect is { } original && windows.IsOnScreen(original)
            ? original
            : entry.Rect.ToPixels(windows.WorkArea);
        windows.Restore(handle, target, entry.OriginalMaximized);
    }

    private void Forget(Guid id)
    {
        _settled.Remove(id);
        _shown.Remove(id);
        _blocked.Remove(id);
    }

    private void FocusView(nint preferred)
    {
        var candidates = config.Windows
            .Select(entry => (Handle: HandleOf(entry), View: ViewOf(entry)))
            .Where(c => c.Handle != 0 && c.View is not null && windows.Exists(c.Handle) &&
                        windows.IsVisible(c.Handle) && !windows.IsMinimized(c.Handle))
            .OrderByDescending(c => VisibleArea(c.View!.Value))
            .Select(c => c.Handle)
            .ToList();

        var foreground = windows.Foreground;
        var target = candidates.Contains(preferred) ? preferred
            : candidates.Contains(foreground) ? foreground
            : candidates.Contains(_lastFocused) ? _lastFocused
            : candidates.FirstOrDefault();

        if (target == 0)
        {
            // Sans cela le clavier resterait dans une fenêtre rangée, donc invisible.
            windows.FocusDesktop();
            return;
        }
        windows.Raise(target);
        windows.Focus(target);
    }

    private static double VisibleArea(RelativeRect view) =>
        Math.Max(0, Math.Min(1, view.X + view.Width) - Math.Max(0, view.X)) *
        Math.Max(0, Math.Min(1, view.Y + view.Height) - Math.Max(0, view.Y));

    private void RememberOriginal(WindowEntry entry, nint handle)
    {
        if (windows.IsMinimized(handle)) return;
        var bounds = windows.GetBounds(handle);
        // Hors écran, elle a sans doute été rangée par une session interrompue : on garde l'ancienne valeur.
        if (!windows.IsOnScreen(bounds)) return;
        entry.OriginalRect = bounds;
        entry.OriginalMaximized = windows.IsMaximized(handle);
    }

    // Une fenêtre ajoutée garde à peu près sa taille, sans jamais prendre tout l'écran.
    private (double Width, double Height) PreferredSize(nint handle)
    {
        if (windows.IsMinimized(handle) || windows.IsMaximized(handle)) return (0.5, 0.65);
        var bounds = windows.GetBounds(handle);
        var area = windows.WorkArea;
        return (Math.Clamp(bounds.Width / (double)area.Width, 0.2, 0.6),
                Math.Clamp(bounds.Height / (double)area.Height, 0.25, 0.8));
    }
}
