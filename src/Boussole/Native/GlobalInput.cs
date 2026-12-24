using System.Windows.Interop;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

public enum HotkeyAction { Up = 1, Down, Left, Right, Home, Map }

/// <summary>Raccourcis clavier actifs quelle que soit l'application au premier plan.</summary>
public sealed class HotkeyManager : IDisposable
{
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    private static readonly (HotkeyAction Action, uint Key, string Name)[] Keys =
    [
        (HotkeyAction.Up, 0x26, "↑"),
        (HotkeyAction.Down, 0x28, "↓"),
        (HotkeyAction.Left, 0x25, "←"),
        (HotkeyAction.Right, 0x27, "→"),
        (HotkeyAction.Home, 0x24, "Origine"),
        (HotkeyAction.Map, 0x23, "Fin"),
    ];

    private readonly nint _handle;
    private readonly HwndSource _source;

    public event Action<HotkeyAction>? Pressed;

    public HotkeyManager(nint handle)
    {
        _handle = handle;
        _source = HwndSource.FromHwnd(handle)!;
        _source.AddHook(OnMessage);
    }

    /// <summary>Touche du raccourci, pour savoir quand elle est relâchée.</summary>
    public static int KeyOf(HotkeyAction action) => (int)Keys.First(k => k.Action == action).Key;

    public static string Label(HotkeyModifiers modifiers) => modifiers switch
    {
        HotkeyModifiers.CtrlAltShift => "Ctrl+Alt+Maj",
        HotkeyModifiers.CtrlWinAlt => "Ctrl+Win+Alt",
        _ => "Ctrl+Alt",
    };

    /// <summary>Enregistre les raccourcis et renvoie ceux qu'un autre programme occupe déjà.</summary>
    public List<string> Register(HotkeyModifiers modifiers)
    {
        Unregister();
        var flags = MOD_NOREPEAT | MOD_CONTROL | MOD_ALT | modifiers switch
        {
            HotkeyModifiers.CtrlAltShift => MOD_SHIFT,
            HotkeyModifiers.CtrlWinAlt => MOD_WIN,
            _ => 0u,
        };
        return Keys
            .Where(k => !RegisterHotKey(_handle, (int)k.Action, flags, k.Key))
            .Select(k => $"{Label(modifiers)}+{k.Name}")
            .ToList();
    }

    public void Dispose()
    {
        Unregister();
        _source.RemoveHook(OnMessage);
    }

    private void Unregister()
    {
        foreach (var key in Keys) UnregisterHotKey(_handle, (int)key.Action);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && Enum.IsDefined((HotkeyAction)(int)wParam))
        {
            handled = true;
            Pressed?.Invoke((HotkeyAction)(int)wParam);
        }
        return 0;
    }
}

/// <summary>Signale les changements de fenêtre active. À créer sur le fil de l'interface.</summary>
public sealed class ForegroundWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x3, EVENT_SYSTEM_MINIMIZEEND = 0x17;

    private readonly WinEventProc _callback; // gardé en champ pour que le ramasse-miettes ne le libère pas
    private readonly nint[] _hooks;

    public ForegroundWatcher(Action<nint> activated)
    {
        _callback = (_, _, window, idObject, _, _, _) =>
        {
            if (window != 0 && idObject == 0) activated(window);
        };
        _hooks =
        [
            SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _callback, 0, 0, 0),
            SetWinEventHook(EVENT_SYSTEM_MINIMIZEEND, EVENT_SYSTEM_MINIMIZEEND, 0, _callback, 0, 0, 0),
        ];
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) UnhookWinEvent(hook);
    }
}
