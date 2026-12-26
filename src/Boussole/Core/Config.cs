using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Boussole.Core;

/// <summary>Une fenêtre rangée sur le plan. Elle est retrouvée d'une session à l'autre par son programme et son titre.</summary>
public sealed class WindowEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Zone Zone { get; set; }
    public RelativeRect Rect { get; set; }

    /// <summary>La place qu'elle occupe vraiment : tout l'écran quand elle est agrandie.</summary>
    [JsonIgnore]
    public RelativeRect Area => Maximized ? new RelativeRect(0, 0, 1, 1) : Rect;

    public bool Maximized { get; set; }
    public string ProcessName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Title { get; set; } = "";

    /// <summary>L'identité de la fenêtre pour Windows. Chrome en donne une différente à chaque profil.</summary>
    public string AppId { get; set; } = "";

    /// <summary>De quoi la rouvrir si elle est fermée.</summary>
    public AppLaunch? Launch { get; set; }

    /// <summary>Position avant sa prise en charge, pour la lui rendre à la fermeture.</summary>
    public PixelRect? OriginalRect { get; set; }
    public bool OriginalMaximized { get; set; }

    /// <summary>Une copie à part, pour une scène : sans la position d'origine, propre à chaque session.</summary>
    public WindowEntry Copy() => new()
    {
        Zone = Zone,
        Rect = Rect,
        Maximized = Maximized,
        ProcessName = ProcessName,
        ClassName = ClassName,
        Title = Title,
        AppId = AppId,
        Launch = Launch,
    };
}

public enum HotkeyModifiers { CtrlAlt, CtrlAltShift, CtrlWinAlt }

/// <summary>Clair, sombre, ou comme Windows.</summary>
public enum Appearance { Auto, Light, Dark }

public sealed class AppConfig
{
    public const int SceneCount = 5;

    public List<WindowEntry> Windows { get; set; } = [];

    /// <summary>Toujours cinq emplacements ; vide quand rien n'y est enregistré.</summary>
    public List<Scene?> Scenes { get; set; } = [null, null, null, null, null];

    /// <summary>La dernière scène chargée ou enregistrée, -1 si aucune.</summary>
    public int ActiveScene { get; set; } = -1;

    public Appearance Appearance { get; set; }

    /// <summary>Vrai une fois la présentation du premier lancement vue.</summary>
    public bool Welcomed { get; set; }

    /// <summary>Applications à quitter complètement quand on les ferme, au lieu de les laisser en arrière-plan.</summary>
    public List<string> QuitFully { get; set; } = [];

    /// <summary>Demander à GitHub, au démarrage, s'il existe une version plus récente.</summary>
    public bool CheckUpdates { get; set; } = true;

    public HotkeyModifiers Modifiers { get; set; } = HotkeyModifiers.CtrlAlt;
    public bool EdgeNavigation { get; set; }
    public int EdgeDelayMs { get; set; } = 400;

    /// <summary>Distance parcourue par un appui bref, en écrans.</summary>
    public double ScrollStep { get; set; } = 0.5;
    public string? ScreenName { get; set; }

    /// <summary>Côtés coupés : on n'y va plus, et rien ne passe par ce bord de l'écran.</summary>
    public List<Zone> DisabledSides { get; set; } = [];

    /// <summary>Le milieu reste en place ; les autres écrans glissent par-dessus.</summary>
    public bool LockCenter { get; set; }

    /// <summary>Les raccourcis changés par l'utilisateur ; les autres gardent leur combinaison d'origine.</summary>
    public Dictionary<ShortcutAction, Shortcut> Shortcuts { get; set; } = [];

    /// <summary>Vrai tant que des fenêtres sont prises en charge. Resté vrai au lancement : arrêt brutal.</summary>
    public bool InUse { get; set; }

    public bool IsOpen(Zone zone) => zone == Zone.Center || !DisabledSides.Contains(zone);

    public Shortcut ShortcutFor(ShortcutAction action) =>
        Shortcuts.TryGetValue(action, out var chosen) ? chosen : Shortcut.Default(action, Modifiers);
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Boussole", "config.json");

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path)) return new AppConfig();
        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) ?? new AppConfig();
            while (config.Scenes.Count < AppConfig.SceneCount) config.Scenes.Add(null);
            return config;
        }
        catch (JsonException)
        {
            // Fichier abîmé : on le met de côté plutôt que de l'écraser sans trace.
            File.Copy(path, path + ".illisible", overwrite: true);
            return new AppConfig();
        }
    }

    public static void Save(string path, AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(config, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
