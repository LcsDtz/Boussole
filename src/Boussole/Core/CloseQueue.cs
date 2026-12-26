namespace Boussole.Core;

public enum CloseResult
{
    /// <summary>C'est parti (ou c'était déjà fait).</summary>
    Started,
    /// <summary>Windows interdit de fermer cette fenêtre : elle est lancée en administrateur.</summary>
    Refused,
    /// <summary>Déjà demandé deux fois, et la fenêtre est toujours là.</summary>
    Stubborn,
}

/// <summary>
/// Suit les applications qu'on ferme jusqu'au bout. Beaucoup (Discord, Steam…) se contentent de cacher leur fenêtre et
/// continuent de tourner près de l'horloge : on propose alors de les quitter pour de bon.
/// </summary>
public sealed class CloseQueue(Board board, IWindowSystem windows, Func<RunningApp, bool> mayQuit, Func<long>? clock = null)
{
    // Le temps normal d'une fermeture, avant de montrer la fenêtre : elle pose sans doute une question.
    private const long Reveal = 1_500;
    // Une application qui se termine met parfois quelques secondes à disparaître.
    private const long Grace = 4_000;
    private const long Politeness = 3_000;
    private const long Patience = 120_000;

    private sealed class Item(WindowEntry entry, nint handle)
    {
        public WindowEntry Entry => entry;
        public nint Handle => handle;
        public RunningApp? App;
        public long Since;
        public int Requests = 1;
        public bool Revealed;
        public long? Gone;
        public long? Asked;
    }

    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly List<Item> _items = [];

    public bool Busy => _items.Count > 0;

    /// <summary>La fenêtre tarde à se fermer : il faut la montrer.</summary>
    public event Action<WindowEntry>? StillOpen;

    public CloseResult Close(WindowEntry entry)
    {
        var handle = board.HandleOf(entry);
        if (handle != 0 && _items.FirstOrDefault(item => item.Handle == handle && item.Gone is null) is { } known)
        {
            if (_clock() - known.Since < Reveal) return CloseResult.Started; // double-clic
            // La question posée a peut-être été annulée depuis : on redemande une fois avant de parler de forcer.
            if (known.Requests >= 2) return CloseResult.Stubborn;
            known.Requests++;
            known.Revealed = false;
            known.Since = _clock();
            windows.Close(handle);
            return CloseResult.Started;
        }

        var app = handle == 0 ? null : windows.AppOf(handle);
        if (!board.Close(entry)) return CloseResult.Refused;
        if (handle != 0) _items.Add(new Item(entry, handle) { App = app, Since = _clock() });
        return CloseResult.Started;
    }

    /// <summary>Arrête de force l'application d'une fenêtre qui ne se ferme pas. Faux si on n'y touche pas.</summary>
    public bool Force(WindowEntry entry)
    {
        var item = _items.FirstOrDefault(item => item.Entry == entry);
        if (item?.App is not { } app) return false;
        windows.Quit(app);
        return true;
    }

    /// <summary>À appeler régulièrement tant que « Busy ».</summary>
    public void Tick()
    {
        if (!Busy) return;
        board.Refresh();
        foreach (var item in _items.ToList())
        {
            if (!Follow(item)) _items.Remove(item);
        }
    }

    // Faux quand il n'y a plus rien à suivre.
    private bool Follow(Item item)
    {
        var now = _clock();
        if (item.Gone is null)
        {
            if (windows.Exists(item.Handle) && windows.IsVisible(item.Handle))
            {
                // Retirée du plan, ou une autre scène est en place.
                if (!board.IsClosing(item.Entry)) return false;
                if (now - item.Since >= Patience)
                {
                    board.StopClosing(item.Entry);
                    return false;
                }
                if (!item.Revealed && now - item.Since >= Reveal)
                {
                    item.Revealed = true;
                    StillOpen?.Invoke(item.Entry);
                }
                return true;
            }
            item.Gone = now;
        }

        // Une autre de ses fenêtres est ouverte : on n'a fermé que celle-ci.
        if (item.App is not { } app || !windows.IsRunning(app) || windows.HasWindows(app)) return false;

        if (item.Asked is { } asked)
        {
            if (now - asked < Politeness) return true;
            windows.Quit(app);
            return false;
        }

        if (now - item.Gone < Grace) return true;
        // La réponse peut se faire attendre : entre-temps, l'application a pu finir ou se rouvrir.
        if (!mayQuit(app) || !windows.IsRunning(app) || windows.HasWindows(app)) return false;
        item.App = windows.AskToQuit(app);
        item.Asked = _clock();
        return true;
    }
}