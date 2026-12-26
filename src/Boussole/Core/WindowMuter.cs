namespace Boussole.Core;

/// <summary>Un onglet qui joue du son, ou dont le son est coupé. « CanToggle » : le navigateur accepte qu'on y touche.</summary>
public sealed record SoundTab(string Id, bool Muted, bool CanToggle);

public interface ITabSounds
{
    /// <summary>Les onglets sonores d'une fenêtre ; rien si la fenêtre n'existe plus.</summary>
    IReadOnlyList<SoundTab>? Read(nint window);

    /// <summary>Coupe ou rétablit un onglet. Vrai si c'est fait.</summary>
    bool Toggle(nint window, string tab);
}

public enum MuteStatus
{
    /// <summary>Rien n'est demandé pour cette fenêtre.</summary>
    None,
    Muted,
    /// <summary>Aucun son en ce moment : elle sera coupée dès qu'elle jouera.</summary>
    Waiting,
    /// <summary>Le navigateur n'a pas l'option qui permet de couper un onglet.</summary>
    Locked,
}

/// <summary>
/// Coupe le son d'une seule fenêtre de navigateur. Windows n'en est pas capable : pour lui, toutes les fenêtres d'un
/// navigateur sont une seule application. On coupe donc ses onglets, y compris ceux qui se mettent à jouer ensuite.
/// </summary>
public sealed class WindowMuter(ITabSounds tabs)
{
    private sealed class Wish
    {
        public bool Muted;
        public MuteStatus Status = MuteStatus.Waiting;
        /// <summary>Les onglets coupés par nous : les seuls qu'on rétablira.</summary>
        public readonly HashSet<string> Ours = [];
        /// <summary>Rétablis à la main dans le navigateur : l'utilisateur a choisi, on n'y revient pas.</summary>
        public readonly HashSet<string> Spared = [];
    }

    private readonly Dictionary<nint, Wish> _wishes = [];
    private readonly Lock _lock = new();
    private readonly Lock _applying = new();

    public bool Busy
    {
        get { lock (_lock) return _wishes.Count > 0; }
    }

    public MuteStatus StatusOf(nint window)
    {
        lock (_lock) return _wishes.TryGetValue(window, out var wish) && wish.Muted ? wish.Status : MuteStatus.None;
    }

    public void SetMuted(nint window, bool muted)
    {
        lock (_lock)
        {
            if (!_wishes.TryGetValue(window, out var wish))
            {
                if (!muted) return;
                _wishes[window] = wish = new Wish();
            }
            if (muted && !wish.Muted) wish.Spared.Clear();
            wish.Muted = muted;
            if (muted) wish.Status = MuteStatus.Waiting;
        }
    }

    /// <summary>Met chaque fenêtre dans l'état demandé. Peut prendre un moment : à appeler hors de l'interface.</summary>
    public void Apply()
    {
        lock (_applying)
        {
            List<KeyValuePair<nint, Wish>> wishes;
            lock (_lock) wishes = [.. _wishes];
            foreach (var (window, wish) in wishes)
            {
                var read = tabs.Read(window);
                if (read is null || !Apply(window, wish, read))
                    lock (_lock)
                    {
                        // Redemandée pendant ce temps : on la garde.
                        if (read is null || !wish.Muted) _wishes.Remove(window);
                    }
            }
        }
    }

    // Faux quand il n'y a plus rien à faire pour cette fenêtre.
    private bool Apply(nint window, Wish wish, IReadOnlyList<SoundTab> read)
    {
        if (!wish.Muted)
        {
            // Un onglet en pause n'a plus de bouton : on le rétablira quand il rejouera.
            foreach (var tab in read.Where(tab => wish.Ours.Contains(tab.Id)))
                if (!tab.Muted || tab.CanToggle && tabs.Toggle(window, tab.Id)) wish.Ours.Remove(tab.Id);
            return wish.Ours.Count > 0;
        }

        var status = read.Any(tab => tab.Muted) ? MuteStatus.Muted : MuteStatus.Waiting;
        foreach (var tab in read.Where(tab => !tab.Muted))
        {
            if (wish.Ours.Remove(tab.Id)) wish.Spared.Add(tab.Id);
            if (wish.Spared.Contains(tab.Id)) continue;
            if (!tab.CanToggle) status = MuteStatus.Locked;
            else if (tabs.Toggle(window, tab.Id))
            {
                wish.Ours.Add(tab.Id);
                if (status != MuteStatus.Locked) status = MuteStatus.Muted;
            }
        }
        lock (_lock) wish.Status = status;
        return true;
    }
}