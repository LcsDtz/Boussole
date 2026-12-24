using System.Windows.Interop;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

/// <summary>Raccourcis clavier actifs quelle que soit l'application au premier plan.</summary>
public sealed class HotkeyManager : IDisposable
{
    private const uint MOD_NOREPEAT = 0x4000;
    private const int ProbeId = 0xBFFF;

    private readonly nint _handle;
    private readonly HwndSource _source;

    public event Action<ShortcutAction>? Pressed;

    public HotkeyManager(nint handle)
    {
        _handle = handle;
        _source = HwndSource.FromHwnd(handle)!;
        _source.AddHook(OnMessage);
    }

    /// <summary>Enregistre les raccourcis et renvoie les actions dont la combinaison est déjà occupée.</summary>
    public List<ShortcutAction> Register(Func<ShortcutAction, Shortcut> shortcutFor)
    {
        Unregister();
        var taken = new List<ShortcutAction>();
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            var shortcut = shortcutFor(action);
            if (shortcut.IsNone) continue;
            if (!RegisterHotKey(_handle, (int)action, (uint)shortcut.Modifiers | MOD_NOREPEAT, (uint)shortcut.Key))
                taken.Add(action);
        }
        return taken;
    }

    public void Unregister()
    {
        foreach (var action in Enum.GetValues<ShortcutAction>()) UnregisterHotKey(_handle, (int)action);
    }

    /// <summary>Vrai si personne ne tient cette combinaison : essayée puis aussitôt rendue.</summary>
    public static bool IsFree(nint window, Shortcut shortcut)
    {
        if (!RegisterHotKey(window, ProbeId, (uint)shortcut.Modifiers, (uint)shortcut.Key)) return false;
        UnregisterHotKey(window, ProbeId);
        return true;
    }

    public void Dispose()
    {
        Unregister();
        _source.RemoveHook(OnMessage);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && Enum.IsDefined((ShortcutAction)(int)wParam))
        {
            handled = true;
            Pressed?.Invoke((ShortcutAction)(int)wParam);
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
