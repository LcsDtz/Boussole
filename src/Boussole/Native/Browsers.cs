using System.IO;
using System.Text.Json;
using System.Windows.Automation;
using Boussole.Core;

namespace Boussole.Native;

/// <summary>Ce qu'il faut savoir d'une fenêtre de navigateur pour rouvrir le bon profil sur la bonne page.</summary>
internal static class Browsers
{
    private static readonly Dictionary<string, string> UsualData = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = @"Google\Chrome\User Data",
        ["msedge"] = @"Microsoft\Edge\User Data",
        ["brave"] = @"BraveSoftware\Brave-Browser\User Data",
        ["vivaldi"] = @"Vivaldi\User Data",
    };

    // Le bouton que la barre d'outils affiche en navigation privée.
    private static readonly string[] PrivateMarks =
        ["navigation privée", "incognito", "inprivate", "inkognito", "incógnito", "private browsing"];

    public static AppLaunch Describe(AppLaunch launch, string processName, string appId, string relaunch, string? commandLine)
    {
        if (!UsualData.TryGetValue(processName, out var relative)) return launch;

        var proposed = AppIdentity.Split(relaunch);
        var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), relative);
        var chosen = Value(proposed, "--user-data-dir") ?? Value(AppIdentity.Split(commandLine), "--user-data-dir");
        var data = chosen ?? usual;
        var profiles = ProfilesIn(data);
        var profile = Value(proposed, "--profile-directory") ?? ProfileFromAppId(appId, data, profiles.Keys);

        return launch with
        {
            UserDataDir = chosen is null || SamePath(chosen, usual) ? null : chosen,
            Profile = profile,
            // Un nom n'aide à s'y retrouver que s'il y en a plusieurs.
            ProfileName = profiles.Count > 1 && profile is not null ? profiles.GetValueOrDefault(profile) : null,
            WebAppId = Value(proposed, "--app-id"),
        };
    }

    /// <summary>
    /// Chromium compose l'identifiant d'une fenêtre avec le dossier des profils et le profil, sans espaces :
    /// « Chrome.UserData.Profile1 ». Sans ce suffixe, c'est le profil par défaut.
    /// </summary>
    public static string? ProfileFromAppId(string appId, string dataFolder, IEnumerable<string> profiles)
    {
        if (appId.Length == 0) return null;
        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(dataFolder)).Replace(" ", "");
        var known = profiles.ToList();
        return known.FirstOrDefault(profile =>
                   appId.EndsWith($".{folder}.{profile.Replace(" ", "")}", StringComparison.OrdinalIgnoreCase))
               ?? (known.Contains("Default") ? "Default" : null);
    }

    // Les profils et leurs noms, d'après le fichier « Local State » du navigateur.
    private static Dictionary<string, string> ProfilesIn(string dataFolder)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = new FileStream(Path.Combine(dataFolder, "Local State"), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.TryGetProperty("profile", out var profile) &&
                profile.TryGetProperty("info_cache", out var cache))
            {
                foreach (var entry in cache.EnumerateObject())
                    result[entry.Name] = entry.Value.TryGetProperty("name", out var name) ? name.GetString() ?? entry.Name : entry.Name;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Sans ce fichier, on rouvrira le navigateur sans préciser le profil.
        }
        return result;
    }

    private static string? Value(IReadOnlyList<string> arguments, string name) =>
        arguments.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..];

    private static bool SamePath(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    /// <summary>La page affichée, lue dans la barre d'adresse ; rien en navigation privée, ni en cas de doute.</summary>
    public static string? PageOf(nint window, TimeSpan patience)
    {
        // À part : un navigateur figé ne doit pas figer Boussole.
        var read = Task.Run(() => ReadAddressBar(window));
        return read.Wait(patience) ? read.Result : null;
    }

    private static string? ReadAddressBar(nint window)
    {
        try
        {
            var root = AutomationElement.FromHandle(window);
            var title = root.Current.Name;
            if (IsPrivate(title)) return null;

            var field = root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            if (field is null) return null;

            var toolbar = field;
            while (toolbar is not null && toolbar.Current.ControlType != ControlType.ToolBar)
                toolbar = TreeWalker.ControlViewWalker.GetParent(toolbar);
            if (toolbar is null) return null;
            var buttons = toolbar.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            if (buttons.Cast<AutomationElement>().Any(button => IsPrivate(button.Current.Name))) return null;

            return field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
                ? Address(((ValuePattern)pattern).Current.Value)
                : null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
                                      System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static bool IsPrivate(string name) => PrivateMarks.Any(mark => name.Contains(mark, StringComparison.OrdinalIgnoreCase));

    /// <summary>Rend une adresse complète à ce que la barre affiche (« twitch.tv/… » sans « https:// »).</summary>
    public static string? Address(string? shown)
    {
        var text = shown?.Trim() ?? "";
        if (text.Length == 0) return null;
        if (text.Length > 2 && char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] is '/' or '\\')
            return LaunchCommand.PageUrl("file:///" + text.Replace('\\', '/'));
        if (text.Contains(' ')) return null; // une recherche en cours de frappe

        if (!text.Contains("://"))
        {
            var host = text.Split('/', '?', '#')[0].Split(':')[0];
            var local = host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            if (!local && !host.Contains('.')) return null;
            text = (local ? "http://" : "https://") + text;
        }
        return LaunchCommand.PageUrl(text);
    }
}
