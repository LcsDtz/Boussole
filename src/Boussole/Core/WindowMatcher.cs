namespace Boussole.Core;

/// <summary>Retrouve, parmi les fenêtres ouvertes, celles qui ont été rangées sur le plan.</summary>
public static class WindowMatcher
{
    public static readonly IReadOnlySet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi",
    };

    // Ces programmes hébergent des contenus sans rapport entre eux : un mot du titre doit coïncider.
    private static readonly HashSet<string> SharedHosts = new(Browsers, StringComparer.OrdinalIgnoreCase)
    {
        "ApplicationFrameHost",
    };

    private static readonly HashSet<string> ProfileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Personnel", "Personal", "Profil 1", "Profile 1",
    };

    private static readonly string[] Separators = [" - ", " — ", " – ", " | "];

    /// <summary>
    /// Vrai si la fenêtre peut être celle de l'entrée : même programme, et pour un navigateur même profil.
    /// </summary>
    public static bool SameApp(WindowEntry entry, WindowInfo window) =>
        entry.ProcessName.Equals(window.ProcessName, StringComparison.OrdinalIgnoreCase) &&
        (!Browsers.Contains(entry.ProcessName) || entry.AppId.Length == 0 ||
         entry.AppId.Equals(window.AppId, StringComparison.OrdinalIgnoreCase));

    public static int Score(WindowEntry entry, WindowInfo window)
    {
        if (!SameApp(entry, window)) return 0;

        var score = entry.ClassName == window.ClassName ? 3 : 1;
        if (entry.AppId.Length > 0 && entry.AppId.Equals(window.AppId, StringComparison.OrdinalIgnoreCase)) score += 2;
        if (entry.Title == window.Title) return score + 1000;

        var sharedHost = SharedHosts.Contains(entry.ProcessName);
        var common = Keywords(entry.Title, sharedHost)
            .Intersect(Keywords(window.Title, sharedHost), StringComparer.OrdinalIgnoreCase)
            .Count();
        if (common == 0 && sharedHost) return 0;
        return score + 10 * common;
    }

    /// <summary>Associe chaque entrée à au plus une fenêtre, les meilleures ressemblances d'abord.</summary>
    public static List<(WindowEntry Entry, WindowInfo Window)> Match(
        IEnumerable<WindowEntry> entries, IReadOnlyList<WindowInfo> windows,
        Func<WindowEntry, WindowInfo, bool>? allowed = null, Func<WindowEntry, WindowInfo, int>? score = null)
    {
        var candidates =
            from entry in entries
            from window in windows
            where allowed?.Invoke(entry, window) ?? true
            let points = (score ?? Score)(entry, window)
            where points > 0
            orderby points descending
            select (entry, window);

        var result = new List<(WindowEntry, WindowInfo)>();
        var usedEntries = new HashSet<Guid>();
        var usedWindows = new HashSet<nint>();
        foreach (var (entry, window) in candidates)
        {
            if (usedEntries.Contains(entry.Id) || usedWindows.Contains(window.Handle)) continue;
            usedEntries.Add(entry.Id);
            usedWindows.Add(window.Handle);
            result.Add((entry, window));
        }
        return result;
    }

    private static IEnumerable<string> Keywords(string title, bool dropApplicationName)
    {
        var parts = title.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // « Page - Google Chrome » : la dernière partie est le nom du navigateur, commune à toutes ses fenêtres.
        if (dropApplicationName && parts.Length > 1) parts = parts[..^1];
        return parts.Where(part => !ProfileNames.Contains(part));
    }
}
