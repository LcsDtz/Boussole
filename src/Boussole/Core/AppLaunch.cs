namespace Boussole.Core;

/// <summary>De quoi rouvrir une application fermée, et pour un navigateur : le bon profil, la bonne page.</summary>
public sealed record AppLaunch
{
    /// <summary>Le programme.</summary>
    public string Path { get; init; } = "";

    /// <summary>Application du Microsoft Store : son identifiant, à la place du chemin.</summary>
    public string? PackageId { get; init; }

    /// <summary>Dossier des profils, seulement s'il n'est pas à sa place habituelle.</summary>
    public string? UserDataDir { get; init; }

    /// <summary>Dossier du profil (« Default », « Profile 1 »).</summary>
    public string? Profile { get; init; }

    /// <summary>Le nom que l'utilisateur a donné au profil, quand il y en a plusieurs.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Site installé comme application (PWA).</summary>
    public string? WebAppId { get; init; }

    /// <summary>La page à rouvrir.</summary>
    public string? Url { get; init; }
}

/// <summary>La commande qui rouvre une application, construite morceau par morceau (jamais une ligne toute faite).</summary>
public static class LaunchCommand
{
    public static (string File, IReadOnlyList<string> Arguments)? For(AppLaunch launch, Func<string, bool> exists)
    {
        if (launch.PackageId is { Length: > 0 } package)
        {
            // Un identifiant du Store n'a ni espace, ni guillemet, ni barre oblique.
            return package.Any(c => char.IsWhiteSpace(c) || c is '"' or '\\' or '/')
                ? null
                : ("explorer.exe", [@"shell:AppsFolder\" + package]);
        }

        if (launch.Path.Length == 0 || !launch.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;

        // Discord, Slack… s'installent dans « app-1.2.3 », qui change à chaque mise à jour : on passe par Update.exe.
        var folder = System.IO.Path.GetDirectoryName(launch.Path);
        if (folder is not null && System.IO.Path.GetFileName(folder).StartsWith("app-", StringComparison.OrdinalIgnoreCase) &&
            System.IO.Path.GetDirectoryName(folder) is { } parent)
        {
            var updater = System.IO.Path.Combine(parent, "Update.exe");
            if (exists(updater)) return (updater, ["--processStart", System.IO.Path.GetFileName(launch.Path)]);
        }

        if (!exists(launch.Path)) return null;

        var arguments = new List<string>();
        if (launch.UserDataDir is { Length: > 0 } data) arguments.Add("--user-data-dir=" + data);
        if (launch.Profile is { Length: > 0 } profile) arguments.Add("--profile-directory=" + profile);
        if (launch.WebAppId is { Length: > 0 } webApp) arguments.Add("--app-id=" + webApp);
        else if (PageUrl(launch.Url) is { } url)
        {
            arguments.Add("--new-window");
            arguments.Add(url);
        }
        else if (launch.Profile is not null) arguments.Add("--new-window");
        return (launch.Path, arguments);
    }

    /// <summary>L'adresse, seulement si c'est une page : rien d'autre ne doit pouvoir passer par ici.</summary>
    public static string? PageUrl(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file"
            ? uri.AbsoluteUri
            : null;
}
