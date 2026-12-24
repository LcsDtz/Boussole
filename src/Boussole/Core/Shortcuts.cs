using System.Text.Json.Serialization;

namespace Boussole.Core;

/// <summary>Ce qu'un raccourci peut déclencher. Les quatre directions se suivent dans le même ordre.</summary>
public enum ShortcutAction { Up = 1, Down, Left, Right, JumpUp, JumpDown, JumpLeft, JumpRight, Home, Map, Lock }

/// <summary>Les touches qui accompagnent un raccourci ; les valeurs sont celles qu'attend Windows.</summary>
[Flags]
public enum KeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>Une combinaison de touches. Sans touche, l'action n'a pas de raccourci.</summary>
public readonly record struct Shortcut(KeyModifiers Modifiers, int Key)
{
    private const int End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, L = 0x4C;

    [JsonIgnore] public bool IsNone => Key == 0;

    /// <summary>La combinaison d'origine. <paramref name="chosen"/> est le réglage des versions précédentes.</summary>
    public static Shortcut Default(ShortcutAction action, HotkeyModifiers chosen)
    {
        var usual = KeyModifiers.Ctrl | KeyModifiers.Alt | chosen switch
        {
            HotkeyModifiers.CtrlAltShift => KeyModifiers.Shift,
            HotkeyModifiers.CtrlWinAlt => KeyModifiers.Win,
            _ => KeyModifiers.None,
        };
        // Le saut d'un écran entier : la même chose avec Maj, ou avec Win quand Maj sert déjà.
        var jump = KeyModifiers.Ctrl | KeyModifiers.Alt |
                   (usual.HasFlag(KeyModifiers.Shift) ? KeyModifiers.Win : KeyModifiers.Shift);

        return action switch
        {
            ShortcutAction.Up => new(usual, Up),
            ShortcutAction.Down => new(usual, Down),
            ShortcutAction.Left => new(usual, Left),
            ShortcutAction.Right => new(usual, Right),
            ShortcutAction.JumpUp => new(jump, Up),
            ShortcutAction.JumpDown => new(jump, Down),
            ShortcutAction.JumpLeft => new(jump, Left),
            ShortcutAction.JumpRight => new(jump, Right),
            ShortcutAction.Home => new(usual, Home),
            ShortcutAction.Map => new(usual, End),
            ShortcutAction.Lock => new(usual, L),
            _ => default,
        };
    }
}
