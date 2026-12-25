using Boussole.Core;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>Les raccourcis écrits pour être lus.</summary>
internal static class ShortcutText
{
    private static readonly int[] Arrows = [0x26, 0x28, 0x25, 0x27]; // haut, bas, gauche, droite

    public static string Action(ShortcutAction action) => action switch
    {
        ShortcutAction.Up => "Défiler vers le haut",
        ShortcutAction.Down => "Défiler vers le bas",
        ShortcutAction.Left => "Défiler vers la gauche",
        ShortcutAction.Right => "Défiler vers la droite",
        ShortcutAction.JumpUp => "Un écran entier vers le haut",
        ShortcutAction.JumpDown => "Un écran entier vers le bas",
        ShortcutAction.JumpLeft => "Un écran entier vers la gauche",
        ShortcutAction.JumpRight => "Un écran entier vers la droite",
        ShortcutAction.Home => "Revenir au milieu",
        ShortcutAction.Map => "Afficher ou cacher la carte",
        >= ShortcutAction.Scene1 and <= ShortcutAction.Scene5 => $"Charger la scène {action - ShortcutAction.Scene1 + 1}",
        _ => "Verrouiller ou libérer le milieu",
    };

    public static string Of(Shortcut shortcut) =>
        shortcut.IsNone ? "Aucun" : Modifiers(shortcut.Modifiers) + Key(shortcut.Key);

    /// <summary>
    /// Les quatre directions à partir de <paramref name="up"/> : « Ctrl + Alt + flèches » quand elles suivent
    /// les flèches, sinon une par une.
    /// </summary>
    public static string Directions(Func<ShortcutAction, Shortcut> shortcutFor, ShortcutAction up)
    {
        var all = Enumerable.Range(0, 4).Select(i => shortcutFor(up + i)).ToList();
        var arrows = all.Select((s, i) => s.Key == Arrows[i] && s.Modifiers == all[0].Modifiers).All(same => same);
        return arrows ? Modifiers(all[0].Modifiers) + "flèches" : string.Join(", ", all.Select(Of));
    }

    private static string Modifiers(KeyModifiers modifiers)
    {
        (KeyModifiers Flag, string Name)[] names =
        [
            (KeyModifiers.Ctrl, "Ctrl"), (KeyModifiers.Win, "Win"), (KeyModifiers.Alt, "Alt"), (KeyModifiers.Shift, "Maj"),
        ];
        return string.Concat(names.Where(n => modifiers.HasFlag(n.Flag)).Select(n => n.Name + " + "));
    }

    private static string Key(int key) => key switch
    {
        0x25 => "←",
        0x26 => "↑",
        0x27 => "→",
        0x28 => "↓",
        0x24 => "Origine",
        0x23 => "Fin",
        0x21 => "Page préc.",
        0x22 => "Page suiv.",
        0x2D => "Inser",
        0x2E => "Suppr",
        0x20 => "Espace",
        0x0D => "Entrée",
        0x09 => "Tab",
        0x08 => "Retour arrière",
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)key).ToString(),
        >= 0x60 and <= 0x69 => $"Pavé {key - 0x60}",
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        _ => Character(key),
    };

    // Les autres touches dépendent du clavier : on demande à Windows ce qu'elles écrivent.
    private static string Character(int key)
    {
        var character = (char)(NativeMethods.MapVirtualKey((uint)key, 2) & 0xFFFF);
        return character > ' ' ? char.ToUpper(character).ToString() : $"Touche {key}";
    }
}
