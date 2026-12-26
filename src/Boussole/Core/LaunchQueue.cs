namespace Boussole.Core;

/// <summary>
/// Rouvre les applications d'une scène et attend leurs fenêtres. Deux fenêtres d'une même application (et d'un même
/// profil) sont lancées l'une après l'autre : sinon on ne saurait pas laquelle va dans quelle case.
/// </summary>
public sealed class LaunchQueue(Board board, Func<AppLaunch, bool> start, Func<long>? clock = null)
{
    private const long Patience = 40_000;
    // Une fois la fenêtre trouvée, on la surveille encore : ce n'était peut-être qu'un écran de démarrage.
    private const long Settling = 6_000;

    private sealed class Item(WindowEntry entry)
    {
        public WindowEntry Entry => entry;
        public string Key => $"{entry.ProcessName}|{entry.AppId}".ToLowerInvariant();
        public long? Started;
        public long? Found;
    }

    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly List<Item> _items = [];

    /// <summary>Les applications qui ne se sont pas ouvertes, depuis la dernière demande.</summary>
    public List<WindowEntry> Failed { get; } = [];

    public bool Busy => _items.Count > 0;

    /// <summary>Celles qu'on attend encore.</summary>
    public IReadOnlyList<WindowEntry> Waiting => _items.Where(item => item.Found is null).Select(item => item.Entry).ToList();

    public void Start(IEnumerable<WindowEntry> entries)
    {
        Cancel();
        Failed.Clear();
        _items.AddRange(entries.Select(entry => new Item(entry)));
        Launch();
    }

    public void Cancel()
    {
        foreach (var item in _items) board.StopExpecting(item.Entry);
        _items.Clear();
    }

    /// <summary>On ne l'attend plus : l'utilisateur vient de la fermer.</summary>
    public void Forget(WindowEntry entry)
    {
        board.StopExpecting(entry);
        _items.RemoveAll(item => item.Entry == entry);
    }

    /// <summary>À appeler régulièrement tant que « Busy ».</summary>
    public void Tick()
    {
        if (!Busy) return;
        board.Refresh();
        var now = _clock();
        foreach (var item in _items.Where(item => item.Started is not null).ToList())
        {
            // La case a disparu (retirée, autre scène) : plus rien à attendre.
            var gone = !board.Config.Windows.Contains(item.Entry);
            if (!gone && board.HandleOf(item.Entry) != 0)
            {
                item.Found ??= now;
                if (now - item.Found < Settling) continue;
            }
            else
            {
                item.Found = null;
                if (!gone && now - item.Started < Patience) continue;
                if (!gone) Failed.Add(item.Entry);
            }
            board.StopExpecting(item.Entry);
            _items.Remove(item);
        }
        Launch();
    }

    private void Launch()
    {
        foreach (var item in _items.Where(item => item.Started is null).ToList())
        {
            if (_items.Any(other => other.Key == item.Key && other.Started is not null && other.Found is null)) continue;
            board.Expect(item.Entry);
            item.Started = _clock();
            if (item.Entry.Launch is { } launch && start(launch)) continue;
            board.StopExpecting(item.Entry);
            _items.Remove(item);
            Failed.Add(item.Entry);
        }
    }
}
