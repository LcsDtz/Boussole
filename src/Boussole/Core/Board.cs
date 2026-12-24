namespace Boussole.Core;

/// <summary>
/// Le plan : cinq zones, dont une seule est à l'écran. Les fenêtres ne sont jamais intégrées à Boussole,
/// elles sont déplacées : celles de la zone affichée à leur case, les autres hors des écrans.
/// </summary>
public sealed class Board(IWindowSystem windows, AppConfig config, Func<long>? clock = null)
{
    // Après une navigation, Windows envoie des changements de fenêtre active qui ne viennent pas de l'utilisateur.
    private const int QuietMs = 500;

    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly Dictionary<Guid, nint> _handles = [];
    // Position réellement obtenue après placement : sert à repérer un déplacement fait à la main.
    private readonly Dictionary<Guid, PixelRect> _placed = [];
    private readonly Dictionary<Zone, nint> _lastFocused = [];
    private readonly HashSet<Guid> _blocked = [];
    private nint _lastForeground;
    private long _quietUntil;

    public Zone Current { get; private set; } = Zone.Center;
    public AppConfig Config => config;
    public event Action? Changed;

    public nint HandleOf(WindowEntry entry) => _handles.GetValueOrDefault(entry.Id);

    /// <summary>Vrai si Windows a refusé de déplacer la fenêtre.</summary>
    public bool IsBlocked(WindowEntry entry) => _blocked.Contains(entry.Id);

    public WindowEntry? EntryFor(nint handle) =>
        handle == 0 ? null : config.Windows.FirstOrDefault(entry => HandleOf(entry) == handle);

    public WindowEntry Add(WindowInfo window, Zone zone)
    {
        if (EntryFor(window.Handle) is { } existing)
        {
            MoveTo(existing, zone);
            return existing;
        }

        var slot = NextSlot(zone);
        var entry = new WindowEntry
        {
            Zone = zone,
            Slot = slot,
            Rect = Slots.Rect(slot),
            ProcessName = window.ProcessName,
            ClassName = window.ClassName,
            Title = window.Title,
        };
        RememberOriginal(entry, window.Handle);
        config.Windows.Add(entry);
        _handles[entry.Id] = window.Handle;
        ShowOrPark(entry);
        Changed?.Invoke();
        return entry;
    }

    public void MoveTo(WindowEntry entry, Zone zone)
    {
        if (entry.Zone == zone) return;
        Capture();
        var slot = NextSlot(zone);
        entry.Zone = zone;
        entry.Slot = slot;
        entry.Rect = Slots.Rect(slot);
        entry.Maximized = false;
        ShowOrPark(entry);
        Changed?.Invoke();
    }

    public void SetSlot(WindowEntry entry, Slot slot)
    {
        if (slot == Slot.Custom) return;
        entry.Slot = slot;
        entry.Rect = Slots.Rect(slot);
        entry.Maximized = false;
        if (entry.Zone == Current) Show(entry);
        Changed?.Invoke();
    }

    /// <summary>Retire la fenêtre du plan sans la fermer.</summary>
    public void Remove(WindowEntry entry)
    {
        Release(entry);
        config.Windows.Remove(entry);
        _handles.Remove(entry.Id);
        _placed.Remove(entry.Id);
        _blocked.Remove(entry.Id);
        Changed?.Invoke();
    }

    public void Close(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0) return;
        // On l'amène à l'écran d'abord : une demande de confirmation doit être visible.
        GoTo(entry.Zone, handle);
        windows.Close(handle);
    }

    public bool Move(Direction direction)
    {
        var target = ZoneMap.Move(Current, direction);
        if (target == Current) return false;
        GoTo(target);
        return true;
    }

    public void GoTo(Zone zone, nint focus = 0)
    {
        Capture();
        Current = zone;
        Apply();
        FocusZone(focus);
        _quietUntil = _clock() + QuietMs;
        Changed?.Invoke();
    }

    /// <summary>Replace tout, par exemple après un changement d'écran.</summary>
    public void Reapply()
    {
        _placed.Clear();
        Apply();
    }

    /// <summary>Oublie les fenêtres fermées et rattache celles qui viennent d'apparaître.</summary>
    public bool Refresh()
    {
        var changed = false;
        foreach (var (id, handle) in _handles.ToList())
        {
            if (windows.Exists(handle)) continue;
            _handles.Remove(id);
            _placed.Remove(id);
            _blocked.Remove(id);
            changed = true;
        }

        var missing = config.Windows.Where(entry => !_handles.ContainsKey(entry.Id)).ToList();
        if (missing.Count == 0)
        {
            if (changed) Changed?.Invoke();
            return changed;
        }

        var taken = _handles.Values.ToHashSet();
        var open = windows.ListWindows().Where(window => !taken.Contains(window.Handle)).ToList();
        Zone? follow = null;
        nint followHandle = 0;
        foreach (var (entry, window) in WindowMatcher.Match(missing, open))
        {
            _handles[entry.Id] = window.Handle;
            RememberOriginal(entry, window.Handle);
            changed = true;

            // Une application qu'on vient de lancer ne doit pas disparaître : on va à sa zone.
            if (entry.Zone != Current && windows.Foreground == window.Handle)
            {
                follow = entry.Zone;
                followHandle = window.Handle;
            }
            else
            {
                ShowOrPark(entry, restoreMinimized: false);
            }
        }

        if (follow is { } zone) GoTo(zone, followHandle);
        else if (changed) Changed?.Invoke();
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
        _lastFocused[entry.Zone] = root;
        if (_clock() < _quietUntil) return;

        if (entry.Zone == Current)
        {
            // Restaurée depuis la barre des tâches alors que sa dernière position était hors écran.
            if (!windows.IsMinimized(root) && !windows.IsOnScreen(windows.GetBounds(root))) Show(entry);
            return;
        }

        // Quand la fenêtre active est réduite ou fermée, Windows en active une autre de son choix,
        // parfois une fenêtre rangée. Ce n'est pas une demande de changer de zone.
        var fallback = previous != 0 && previous != root &&
            (!windows.Exists(previous) || windows.IsMinimized(previous) || !windows.IsVisible(previous));
        if (fallback)
        {
            FocusZone(0);
            return;
        }

        GoTo(entry.Zone, root);
    }

    /// <summary>Retient les positions que l'utilisateur a changées à la main dans la zone affichée.</summary>
    public void Capture()
    {
        foreach (var entry in config.Windows.Where(e => e.Zone == Current))
        {
            var handle = HandleOf(entry);
            if (handle == 0 || !_placed.TryGetValue(entry.Id, out var placed)) continue;
            if (!windows.Exists(handle) || !windows.IsVisible(handle) || windows.IsMinimized(handle)) continue;

            if (windows.IsMaximized(handle))
            {
                entry.Maximized = true;
                continue;
            }

            var bounds = windows.GetBounds(handle);
            if (!entry.Maximized && bounds.IsCloseTo(placed)) continue;
            if (!windows.IsOnScreen(bounds)) continue;

            entry.Maximized = false;
            entry.Slot = Slot.Custom;
            entry.Rect = RelativeRect.FromPixels(bounds, windows.WorkArea);
            _placed[entry.Id] = bounds;
        }
    }

    /// <summary>Rend toutes les fenêtres à l'écran. Appelé à la fermeture de Boussole.</summary>
    public void RestoreAll()
    {
        Capture();
        foreach (var entry in config.Windows) Release(entry);
        _placed.Clear();
    }

    private void Apply()
    {
        // La zone affichée d'abord, pour ne pas laisser l'écran vide entre les deux.
        foreach (var entry in config.Windows.Where(e => e.Zone == Current))
        {
            var handle = HandleOf(entry);
            if (handle != 0 && !windows.IsMinimized(handle)) Show(entry);
        }
        foreach (var entry in config.Windows.Where(e => e.Zone != Current)) Park(entry);
    }

    private void ShowOrPark(WindowEntry entry, bool restoreMinimized = true)
    {
        if (entry.Zone != Current)
        {
            Park(entry);
            return;
        }
        var handle = HandleOf(entry);
        if (handle != 0 && (restoreMinimized || !windows.IsMinimized(handle))) Show(entry);
    }

    private void Show(WindowEntry entry)
    {
        var handle = HandleOf(entry);
        if (handle == 0) return;
        if (windows.Place(handle, entry.Rect.ToPixels(windows.WorkArea), entry.Maximized))
        {
            _blocked.Remove(entry.Id);
            _placed[entry.Id] = windows.GetBounds(handle);
        }
        else
        {
            _blocked.Add(entry.Id);
        }
        windows.Raise(handle);
    }

    private void Park(WindowEntry entry)
    {
        _placed.Remove(entry.Id);
        var handle = HandleOf(entry);
        if (handle == 0 || windows.IsMinimized(handle)) return;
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

    private void FocusZone(nint preferred)
    {
        var candidates = config.Windows
            .Where(e => e.Zone == Current)
            .Select(HandleOf)
            .Where(h => h != 0 && windows.Exists(h) && windows.IsVisible(h) && !windows.IsMinimized(h))
            .ToList();

        var last = _lastFocused.GetValueOrDefault(Current);
        var target = candidates.Contains(preferred) ? preferred
            : candidates.Contains(last) ? last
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

    private void RememberOriginal(WindowEntry entry, nint handle)
    {
        if (windows.IsMinimized(handle)) return;
        var bounds = windows.GetBounds(handle);
        // Hors écran, elle a sans doute été rangée par une session interrompue : on garde l'ancienne valeur.
        if (!windows.IsOnScreen(bounds)) return;
        entry.OriginalRect = bounds;
        entry.OriginalMaximized = windows.IsMaximized(handle);
    }

    // Au centre, les trois premières fenêtres reprennent la disposition de la maquette d'origine.
    private Slot NextSlot(Zone zone)
    {
        if (zone != Zone.Center) return Slot.Full;
        var used = config.Windows.Where(e => e.Zone == zone).Select(e => e.Slot).ToHashSet();
        Slot[] order = [Slot.BigRight, Slot.TopLeft, Slot.BottomLeft];
        return order.Where(slot => !used.Contains(slot)).DefaultIfEmpty(Slot.Full).First();
    }
}
