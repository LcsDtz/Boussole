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
    // Fermées par la croix de leur mini-fenêtre : la case part avec la fenêtre.
    private readonly HashSet<Guid> _closing = [];
    // Fenêtres réduites à rouvrir pendant ce mouvement : celles des écrans où l'on arrive.
    private readonly HashSet<Guid> _reopen = [];
    // Applications en cours de lancement, avec les fenêtres qui existaient avant : la leur sera une nouvelle.
    private readonly Dictionary<Guid, HashSet<nint>> _expected = [];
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
        Camera.IsOpen = config.IsOpen;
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
    public void Press(Direction direction) => Press(direction, config.ScrollStep);

    public void Release() => Camera.Release();

    /// <summary>Un écran entier d'un coup.</summary>
    public void Jump(Direction direction)
    {
        Press(direction, 1);
        Release();
    }

    private void Press(Direction direction, double step)
    {
        Capture();
        _focusAfterMove = 0;
        // Réduite sous les yeux de l'utilisateur, une fenêtre le reste : seules reviennent celles qu'on retrouve.
        Reopen(entry => ViewOf(entry) is null);
        Camera.Press(direction, step);
    }

    public void GlideTo(Zone zone, nint focus = 0)
    {
        Capture();
        _focusAfterMove = focus;
        Reopen(entry => entry.Zone == zone || ViewOf(entry) is null);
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

    private void Reopen(Func<WindowEntry, bool> chosen)
    {
        foreach (var entry in config.Windows.Where(chosen))
        {
            var handle = HandleOf(entry);
            // Cachée (zone de notification) n'est pas réduite : celle-là, son application l'a voulue ainsi.
            if (handle != 0 && windows.IsMinimized(handle) && windows.IsVisible(handle)) _reopen.Add(entry.Id);
        }
    }

    // ----- Réglages du plan -----

    /// <summary>Verrouillé, le milieu ne bouge plus : les autres écrans glissent par-dessus.</summary>
    public void SetLock(bool locked)
    {
        if (config.LockCenter == locked) return;
        Capture();
        config.LockCenter = locked;
        Rearrange();
    }

    /// <summary>Coupe ou rouvre un côté. Coupé, ses fenêtres retrouvent leur place et restent sur le plan.</summary>
    public void SetSide(Zone side, bool open)
    {
        if (side == Zone.Center || config.IsOpen(side) == open) return;
        Capture();
        var there = config.Windows.Where(entry => entry.Zone == side).ToList();
        if (open)
        {
            config.DisabledSides.Remove(side);
            foreach (var entry in there)
            {
                if (HandleOf(entry) is var handle && handle != 0) RememberOriginal(entry, handle);
            }
        }
        else
        {
            // La vue quitte d'abord le côté qu'on coupe.
            var (x, y) = ZoneMap.Offset(side);
            if (Camera.X * x + Camera.Y * y > 0) Camera.JumpTo(Zone.Center);
            foreach (var entry in there)
            {
                Release(entry);
                Forget(entry.Id);
            }
            config.DisabledSides.Add(side);
        }
        Rearrange();
    }

    private void Rearrange()
    {
        if (!Camera.Moving) Layout(settled: true);
        Changed?.Invoke();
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
        // Réduite, sa place d'origine ne se lit pas : on la rouvre d'abord.
        if (windows.IsMinimized(handle)) windows.Unminimize(handle);
        var (width, height) = PreferredSize(handle);
        var entry = new WindowEntry
        {
            Zone = zone,
            Rect = Editing.FindSpot(width, height, RectsIn(zone)),
            ProcessName = window.ProcessName,
            ClassName = window.ClassName,
            Title = window.Title,
            AppId = window.AppId,
            Launch = windows.DescribeLaunch(handle, withPage: false),
        };
        RememberOriginal(entry, handle);
        config.Windows.Add(entry);
        _handles[entry.Id] = handle;
        Present(entry);
        KeepOverlayOnTop();
        Changed?.Invoke();
        return entry;
    }

    public IReadOnlyList<RelativeRect> RectsIn(Zone zone, WindowEntry? except = null) =>
        config.Windows.Where(e => e.Zone == zone && e != except).Select(e => e.Area).ToList();

    /// <summary>Déplace ou redimensionne une fenêtre depuis la carte.</summary>
    public void Move(WindowEntry entry, Zone zone, RelativeRect rect)
    {
        if (!config.IsOpen(zone)) return;
        Capture();
        // Sortie d'un côté coupé, elle redevient la nôtre : on note d'abord où elle est.
        if (!config.IsOpen(entry.Zone) && HandleOf(entry) is var handle && handle != 0) RememberOriginal(entry, handle);
        entry.Zone = zone;
        entry.Rect = rect;
        entry.Maximized = false;
        // La dernière touchée passe devant, sur la carte comme à l'écran.
        config.Windows.Remove(entry);
        config.Windows.Add(entry);
        Present(entry);
        if (_shown.Contains(entry.Id)) windows.Raise(HandleOf(entry));
        KeepOverlayOnTop();
        Changed?.Invoke();
    }

    /// <summary>Retire la fenêtre du plan sans la fermer.</summary>
    public void Remove(WindowEntry entry)
    {
        Release(entry);
        config.Windows.Remove(entry);
        Forget(entry.Id);
        _handles.Remove(entry.Id);
        _expected.Remove(entry.Id);
        _closing.Remove(entry.Id);
        Changed?.Invoke();
    }

    /// <summary>Rend toutes les fenêtres comme avant et vide les cinq écrans. Les scènes enregistrées restent.</summary>
    public void Clear()
    {
        foreach (var entry in config.Windows) Release(entry);
        config.Windows.Clear();
        _handles.Clear();
        _settled.Clear();
        _shown.Clear();
        _blocked.Clear();
        _expected.Clear();
        _closing.Clear();
        config.ActiveScene = -1;
        Camera.JumpTo(Zone.Center);
        Changed?.Invoke();
    }

    // ----- Scènes -----

    /// <summary>Enregistre la disposition actuelle dans un des cinq emplacements.</summary>
    public void SaveScene(int index, string name)
    {
        Capture();
        var open = windows.ListWindows().ToDictionary(window => window.Handle);
        foreach (var entry in config.Windows)
        {
            if (!open.TryGetValue(HandleOf(entry), out var window)) continue;
            var launch = windows.DescribeLaunch(window.Handle, withPage: true) ?? entry.Launch;
            // La page n'a pas pu être lue alors que rien n'a changé : on garde celle qu'on connaissait.
            if (launch is { Url: null } && entry.Title == window.Title) launch = launch with { Url = entry.Launch?.Url };
            entry.Title = window.Title;
            entry.AppId = window.AppId;
            entry.Launch = launch;
        }

        config.Scenes[index] = new Scene
        {
            Name = name,
            Windows = config.Windows.Select(entry => entry.Copy()).ToList(),
            LockCenter = config.LockCenter,
            DisabledSides = [.. config.DisabledSides],
        };
        config.ActiveScene = index;
        Changed?.Invoke();
    }

    /// <summary>
    /// Met en place une scène enregistrée. Les fenêtres qu'elle ne contient pas sont réduites et retrouveront leur
    /// place d'origine. Rend les cases dont l'application n'est pas ouverte.
    /// </summary>
    public IReadOnlyList<WindowEntry> LoadScene(int index)
    {
        if (index < 0 || index >= config.Scenes.Count || config.Scenes[index] is not { } scene) return [];
        Capture();
        _expected.Clear();
        _closing.Clear();

        var held = config.Windows.Where(entry => HandleOf(entry) is var handle && handle != 0 && windows.Exists(handle))
            .ToDictionary(HandleOf);
        var positioned = held.Where(pair => config.IsOpen(pair.Value.Zone)).Select(pair => pair.Key).ToHashSet();

        // Les fenêtres ouvertes, plus celles qu'on tient mais qui sont cachées (zone de notification).
        var open = windows.ListWindows().ToList();
        var listed = open.Select(window => window.Handle).ToHashSet();
        open.AddRange(held.Where(pair => !listed.Contains(pair.Key)).Select(pair => new WindowInfo(
            pair.Key, pair.Value.Title, pair.Value.ProcessName, pair.Value.ClassName, 0, pair.Value.AppId)));

        // Une fenêtre déjà en main reste celle de sa case, même si son titre a changé depuis (un autre onglet).
        int ScoreOf(WindowEntry wanted, WindowInfo window) => held.TryGetValue(window.Handle, out var current)
            ? Math.Max(WindowMatcher.Score(wanted, window), WindowMatcher.Score(wanted, window with { Title = current.Title }))
            : WindowMatcher.Score(wanted, window);

        var next = scene.Windows.Select(entry => entry.Copy()).ToList();
        var matched = WindowMatcher.Match(next, open, score: ScoreOf)
            .ToDictionary(pair => pair.Entry.Id, pair => pair.Window.Handle);

        foreach (var (handle, entry) in held)
        {
            if (matched.ContainsValue(handle) || !positioned.Contains(handle)) continue;
            // Réduite avant d'être rendue : elle ne repasse pas par l'écran.
            windows.Minimize(handle);
            GiveBack(entry);
        }

        config.Windows.Clear();
        config.Windows.AddRange(next);
        _handles.Clear();
        _settled.Clear();
        _shown.Clear();
        _blocked.Clear();
        config.LockCenter = scene.LockCenter;
        config.DisabledSides = [.. scene.DisabledSides];
        config.ActiveScene = index;
        Camera.JumpTo(Zone.Center);

        foreach (var entry in next)
        {
            if (!matched.TryGetValue(entry.Id, out var handle)) continue;
            _handles[entry.Id] = handle;
            if (held.TryGetValue(handle, out var current) && current.OriginalRect is not null)
            {
                entry.OriginalRect = current.OriginalRect;
                entry.OriginalMaximized = current.OriginalMaximized;
            }
            else
            {
                windows.Recover(handle);
                if (windows.IsMinimized(handle)) windows.Unminimize(handle);
                RememberOriginal(entry, handle);
            }

            if (!config.IsOpen(entry.Zone))
            {
                // Côté coupé par cette scène : la fenêtre retrouve sa place et on n'y touche plus.
                if (positioned.Contains(handle)) GiveBack(entry);
            }
            else if (windows.IsMinimized(handle)) windows.Unminimize(handle);
        }

        Settle();
        return next.Where(entry => !_handles.ContainsKey(entry.Id) && config.IsOpen(entry.Zone)).ToList();
    }

    /// <summary>On va lancer l'application de cette case : seule une fenêtre apparue ensuite pourra la remplir.</summary>
    public void Expect(WindowEntry entry) =>
        _expected[entry.Id] = windows.ListWindows().Select(window => window.Handle).ToHashSet();

    public void StopExpecting(WindowEntry entry) => _expected.Remove(entry.Id);

    /// <summary>
    /// Demande à l'application de se fermer ; sa case part avec sa fenêtre. Faux si Windows refuse.
    /// La suite (application restée en arrière-plan…) est l'affaire de <see cref="CloseQueue"/>.
    /// </summary>
    public bool Close(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0)
        {
            Remove(entry);
            return true;
        }
        _closing.Add(entry.Id);
        if (windows.Close(handle)) return true;
        _closing.Remove(entry.Id);
        return false;
    }

    public bool IsClosing(WindowEntry entry) => _closing.Contains(entry.Id);

    /// <summary>L'utilisateur a renoncé à fermer.</summary>
    public void StopClosing(WindowEntry entry) => _closing.Remove(entry.Id);

    /// <summary>Amène la fenêtre à l'écran, pour que l'on voie la question qu'elle pose.</summary>
    public void Reveal(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0 || !config.IsOpen(entry.Zone)) return;
        if (ViewOf(entry) is null || Covered(entry) || windows.IsMinimized(handle)) JumpTo(entry.Zone, handle);
        else FocusView(handle);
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
            // Une application qu'on lance montre parfois un écran de démarrage, caché ensuite. Une application
            // qu'on ferme se contente parfois de se cacher.
            var closing = _closing.Contains(id);
            if (windows.Exists(handle) && (!(closing || _expected.ContainsKey(id)) || windows.IsVisible(handle))) continue;
            if (closing && config.Windows.FirstOrDefault(entry => entry.Id == id) is { } closed)
            {
                Remove(closed);
                continue;
            }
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

            // D'abord les applications qu'on vient de lancer : la nouvelle fenêtre est la leur, quel que soit son titre.
            var matches = new List<(WindowEntry Entry, WindowInfo Window)>();
            foreach (var entry in missing.Where(e => _expected.ContainsKey(e.Id)))
            {
                var before = _expected[entry.Id];
                var newest = open
                    .Where(w => !before.Contains(w.Handle) && WindowMatcher.SameApp(entry, w) && matches.All(m => m.Window.Handle != w.Handle))
                    .OrderByDescending(w => WindowMatcher.Score(entry, w))
                    .FirstOrDefault();
                if (newest is not null) matches.Add((entry, newest));
            }

            var used = matches.Select(m => m.Window.Handle).ToHashSet();
            bool Allowed(WindowEntry entry, WindowInfo window) => !used.Contains(window.Handle);
            matches.AddRange(WindowMatcher.Match(missing.Where(e => !_expected.ContainsKey(e.Id)), open, Allowed));

            foreach (var (entry, window) in matches)
            {
                var launched = _expected.ContainsKey(entry.Id);
                windows.Recover(window.Handle);
                _handles[entry.Id] = window.Handle;
                if (window.AppId.Length > 0) entry.AppId = window.AppId;
                entry.Launch ??= windows.DescribeLaunch(window.Handle, withPage: false);
                if (!_interrupted || entry.OriginalRect is null) RememberOriginal(entry, window.Handle);
                changed = true;
                // Côté coupé : elle reste où elle est, sauf rangée hors écran par un arrêt brutal.
                if (!config.IsOpen(entry.Zone))
                {
                    if (!windows.IsMinimized(window.Handle) && !windows.IsShowing(window.Handle)) GiveBack(entry);
                    continue;
                }
                if (Camera.Moving) continue;

                // Une application qu'on vient de lancer ne doit pas disparaître : on glisse vers son écran.
                // Sauf si c'est une scène qui l'ouvre : la vue reste où elle est.
                if (!launched && (ViewOf(entry) is null || Covered(entry)) && windows.Foreground == window.Handle) follow = entry;
                else if (!windows.IsMinimized(window.Handle))
                {
                    Present(entry);
                    // Le clavier ne doit pas rester dans une fenêtre rangée.
                    if (launched && ViewOf(entry) is null && windows.Foreground == window.Handle) FocusView(0);
                }
            }
            KeepOverlayOnTop();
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
        if (EntryFor(root) is not { } entry || !config.IsOpen(entry.Zone)) return;
        if (_expected.ContainsKey(entry.Id) && ViewOf(entry) is null)
        {
            // Ouverte par une scène sur un autre écran : la vue ne la suit pas.
            FocusView(0);
            return;
        }
        _lastFocused = root;
        if (Camera.Moving || _clock() < _quietUntil) return;

        // Quand la fenêtre active est réduite ou fermée, Windows en active une autre de son choix,
        // parfois une fenêtre rangée. Ce n'est pas une demande de changer d'écran.
        var fallback = previous != 0 && previous != root &&
            (!windows.Exists(previous) || windows.IsMinimized(previous) || !windows.IsVisible(previous));

        // Visible même en partie : on ne bouge pas la vue sous les yeux de l'utilisateur.
        if (ViewOf(entry) is not null)
        {
            if (!windows.IsMinimized(root) && !windows.IsShowing(root)) Present(entry);
            if (Covered(entry))
            {
                // Le milieu retenu, recouvert : cliqué sur un bout resté visible, il prend le clavier et les écrans
                // glissés restent devant ; appelé d'ailleurs (barre des tâches, Alt+Tab), on revient le montrer.
                if (fallback) FocusView(0);
                else if (windows.IsUnderPointer(root)) KeepOverlayOnTop();
                else GlideTo(entry.Zone, root);
            }
            return;
        }
        // Posée à la main sur un autre écran : on la laisse s'y utiliser.
        if (!windows.IsMinimized(root) && windows.IsOnOtherScreen(windows.GetOuterBounds(root))) return;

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

    // D'où l'on regarde un écran : le milieu verrouillé, ou retenu par un côté coupé, ne suit pas la vue.
    private (double X, double Y) ViewpointOf(Zone zone)
    {
        if (zone != Zone.Center) return (Camera.X, Camera.Y);
        if (config.LockCenter) return (0, 0);
        // Le milieu sort par le bord opposé à celui qu'on regarde : coupé, ce bord le retient.
        return (config.IsOpen(Camera.X > 0 ? Zone.Left : Zone.Right) ? Camera.X : 0,
                config.IsOpen(Camera.Y > 0 ? Zone.Up : Zone.Down) ? Camera.Y : 0);
    }

    private bool CenterPinned => ViewpointOf(Zone.Center) != (Camera.X, Camera.Y);

    private RelativeRect InView(WindowEntry entry)
    {
        var (x, y) = ZoneMap.Offset(entry.Zone);
        var (fromX, fromY) = ViewpointOf(entry.Zone);
        var area = entry.Area;
        return area with { X = x + area.X - fromX, Y = y + area.Y - fromY };
    }

    private RelativeRect? ViewOf(WindowEntry entry)
    {
        if (!config.IsOpen(entry.Zone)) return null;
        var view = InView(entry);
        var visible = view.X < 1 - Epsilon && view.X + view.Width > Epsilon &&
                      view.Y < 1 - Epsilon && view.Y + view.Height > Epsilon;
        return visible ? view : null;
    }

    // L'inverse de InView : reporte sur le plan un rectangle vu à l'écran.
    private void Attach(WindowEntry entry, RelativeRect view)
    {
        // Une fenêtre du milieu retenu reste au milieu, où qu'on regarde.
        if (entry.Zone != Zone.Center || !CenterPinned)
        {
            var zone = ZoneMap.At((int)Math.Floor(view.X + Camera.X + view.Width / 2),
                (int)Math.Floor(view.Y + Camera.Y + view.Height / 2));
            if (zone is { } found && config.IsOpen(found)) entry.Zone = found;
        }
        var (x, y) = ZoneMap.Offset(entry.Zone);
        var (fromX, fromY) = ViewpointOf(entry.Zone);
        entry.Rect = view with { X = view.X + fromX - x, Y = view.Y + fromY - y };
    }

    private void Settle()
    {
        // Arrivé pile sur un écran, on y retrouve tout, même ce qui était resté à demi visible en chemin.
        Reopen(entry => ZoneMap.Offset(entry.Zone) is var (x, y) && Camera.X == x && Camera.Y == y);
        Layout(settled: true);
        _reopen.Clear();
        FocusView(_focusAfterMove);
        _focusAfterMove = 0;
        _quietUntil = _clock() + QuietMs;
        Changed?.Invoke();
    }

    private void Layout(bool settled)
    {
        // Ce qui est visible d'abord, pour ne pas laisser de vide entre les deux ; le milieu retenu avant le reste,
        // qui doit passer par-dessus.
        var pinned = CenterPinned;
        var raisedBelow = false;
        foreach (var entry in config.Windows.OrderBy(e => pinned && e.Zone == Zone.Center ? 0 : 1))
        {
            var handle = HandleOf(entry);
            if (handle == 0 || ViewOf(entry) is not { } view) continue;
            if (windows.IsMinimized(handle))
            {
                if (!_reopen.Contains(entry.Id)) continue;
                _shown.Remove(entry.Id); // rouverte, elle repasse devant
            }
            var raised = Show(entry, handle, view, settled);
            if (!pinned) continue;
            if (entry.Zone == Zone.Center) raisedBelow |= raised;
            else if (!raised && (raisedBelow || settled)) windows.Raise(handle);
        }
        foreach (var entry in config.Windows)
        {
            var handle = HandleOf(entry);
            // Un côté coupé : ses fenêtres ont été rendues, on n'y touche plus.
            if (handle != 0 && config.IsOpen(entry.Zone) && (windows.IsMinimized(handle) || ViewOf(entry) is null))
                Hide(entry, handle);
        }
    }

    // Demande explicite : la fenêtre est rouverte si elle était réduite.
    private void Present(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0 || !config.IsOpen(entry.Zone)) return;
        if (ViewOf(entry) is { } view) Show(entry, handle, view, settled: !Camera.Moving);
        else Hide(entry, handle);
    }

    // Vrai si la fenêtre vient de passer devant les autres.
    private bool Show(WindowEntry entry, nint handle, RelativeRect view, bool settled)
    {
        var (x, y) = ZoneMap.Offset(entry.Zone);
        var (fromX, fromY) = ViewpointOf(entry.Zone);
        var maximize = entry.Maximized && Math.Abs(fromX - x) < Epsilon && Math.Abs(fromY - y) < Epsilon;

        // Déjà agrandie à sa place (le milieu retenu, par exemple) : la replacer la ferait clignoter.
        var inPlace = maximize && windows.IsMaximized(handle) && !windows.IsOnOtherScreen(windows.GetBounds(handle));
        if (!inPlace && !windows.Place(handle, view.ToPixels(windows.WorkArea), settled))
        {
            _blocked.Add(entry.Id);
            return false;
        }
        _blocked.Remove(entry.Id);
        var raised = _shown.Add(entry.Id);
        if (raised) windows.Raise(handle);

        if (!settled)
        {
            _settled.Remove(entry.Id);
            return raised;
        }
        if (maximize && !inPlace) windows.Maximize(handle);
        _settled[entry.Id] = (windows.GetOuterBounds(handle), maximize);
        return raised;
    }

    // Les fenêtres des autres écrans que l'on voit en ce moment, avec leur place à l'écran.
    private List<(nint Handle, RelativeRect View)> Sliding() =>
        config.Windows
            .Where(entry => entry.Zone != Zone.Center)
            .Select(entry => (Handle: HandleOf(entry), View: ViewOf(entry)))
            .Where(c => c.Handle != 0 && c.View is not null && !windows.IsMinimized(c.Handle))
            .Select(c => (c.Handle, c.View!.Value))
            .ToList();

    // Vrai si un écran glissé par-dessus le milieu retenu cache un bout de cette fenêtre.
    private bool Covered(WindowEntry entry) =>
        entry.Zone == Zone.Center && CenterPinned && ViewOf(entry) is { } view &&
        Sliding().Any(over => Overlap(view, over.View) > Epsilon);

    private void KeepOverlayOnTop()
    {
        if (!CenterPinned) return;
        foreach (var (handle, _) in Sliding()) windows.Raise(handle);
    }

    private void Hide(WindowEntry entry, nint handle)
    {
        var wasShown = _shown.Remove(entry.Id);
        _settled.Remove(entry.Id);
        if (windows.IsMinimized(handle) || (!wasShown && !windows.IsShowing(handle))) return;
        if (windows.Park(handle)) _blocked.Remove(entry.Id);
        else _blocked.Add(entry.Id);
    }

    // Les fenêtres d'un côté coupé ont déjà été rendues.
    private void Release(WindowEntry entry)
    {
        if (config.IsOpen(entry.Zone)) GiveBack(entry);
    }

    private void GiveBack(WindowEntry entry)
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
            .Select(entry => (Entry: entry, Handle: HandleOf(entry), View: ViewOf(entry)))
            .Where(c => c.Handle != 0 && c.View is not null && windows.Exists(c.Handle) &&
                        windows.IsVisible(c.Handle) && !windows.IsMinimized(c.Handle))
            // Recouverte par un écran glissé : lui rendre le clavier la ferait repasser devant.
            .Where(c => !Covered(c.Entry))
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

    private static double VisibleArea(RelativeRect view) => Overlap(view, new RelativeRect(0, 0, 1, 1));

    private static double Overlap(RelativeRect a, RelativeRect b) =>
        Math.Max(0, Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X)) *
        Math.Max(0, Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y));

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
