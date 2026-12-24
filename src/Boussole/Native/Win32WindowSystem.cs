using System.Runtime.InteropServices;
using System.Text;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

public sealed record ScreenInfo(string Name, PixelRect Bounds, PixelRect WorkArea, bool Primary);

public sealed class Win32WindowSystem(Func<string?>? preferredScreen = null) : IWindowSystem
{
    // Marge entre le bas du dernier écran et les fenêtres rangées.
    private const int ParkingGap = 200;

    private static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
    ];

    public static IReadOnlyList<ScreenInfo> Screens()
    {
        var screens = new List<ScreenInfo>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(monitor, ref info))
                screens.Add(new ScreenInfo(info.Device, info.Monitor.ToPixelRect(), info.Work.ToPixelRect(), (info.Flags & 1) != 0));
            return true;
        }, 0);
        return screens;
    }

    /// <summary>L'écran choisi dans les réglages, sinon l'écran principal.</summary>
    public ScreenInfo Screen
    {
        get
        {
            var screens = Screens();
            return screens.FirstOrDefault(s => s.Name == preferredScreen?.Invoke())
                   ?? screens.FirstOrDefault(s => s.Primary)
                   ?? screens[0];
        }
    }

    public PixelRect WorkArea => Screen.WorkArea;

    public bool IsOnScreen(PixelRect rect) =>
        Screens().Any(s => s.Bounds.ContainsPoint(rect.X + rect.Width / 2, rect.Y + rect.Height / 2));

    public IReadOnlyList<WindowInfo> ListWindows()
    {
        var processes = ProcessTree.Snapshot();
        var result = new List<WindowInfo>();
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out var processId);
            if (processId == Environment.ProcessId || !IsApplicationWindow(handle)) return true;
            result.Add(new WindowInfo(handle, TitleOf(handle), processes.NameOf((int)processId), ClassOf(handle), (int)processId));
            return true;
        }, 0);
        return result;
    }

    public static string TitleOf(nint handle)
    {
        var text = new StringBuilder(512);
        GetWindowText(handle, text, text.Capacity);
        return text.ToString();
    }

    public static int ProcessIdOf(nint handle)
    {
        GetWindowThreadProcessId(handle, out var processId);
        return (int)processId;
    }

    private static string ClassOf(nint handle)
    {
        var text = new StringBuilder(256);
        GetClassName(handle, text, text.Capacity);
        return text.ToString();
    }

    // Les mêmes règles, à peu près, que la barre des tâches.
    private static bool IsApplicationWindow(nint handle)
    {
        if (!IsWindowVisible(handle) || TitleOf(handle).Length == 0) return false;
        if (DwmGetWindowAttribute(handle, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

        var style = (long)GetWindowLongPtr(handle, GWL_EXSTYLE);
        if ((style & WS_EX_NOACTIVATE) != 0) return false;
        if ((style & WS_EX_APPWINDOW) == 0 && ((style & WS_EX_TOOLWINDOW) != 0 || GetWindow(handle, GW_OWNER) != 0)) return false;
        return !ShellClasses.Contains(ClassOf(handle));
    }

    public nint Foreground => GetForegroundWindow();
    public nint RootOwner(nint handle) => GetAncestor(handle, GA_ROOTOWNER);
    public bool Exists(nint handle) => IsWindow(handle);
    public bool IsVisible(nint handle) => IsWindowVisible(handle);
    public bool IsMinimized(nint handle) => IsIconic(handle);
    public bool IsMaximized(nint handle) => IsZoomed(handle);

    public PixelRect GetBounds(nint handle)
    {
        if (DwmGetWindowAttribute(handle, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0)
            GetWindowRect(handle, out frame);
        return frame.ToPixelRect();
    }

    public bool Place(nint handle, PixelRect bounds, bool maximized)
    {
        // Une application figée bloquerait Boussole : on la laisse où elle est.
        if (IsHungAppWindow(handle)) return true;
        if (IsIconic(handle) || IsZoomed(handle)) ShowWindow(handle, SW_SHOWNOACTIVATE);

        var (left, top, right, bottom) = InvisibleBorders(handle);
        var x = bounds.X - left;
        var y = bounds.Y - top;
        var width = bounds.Width + left + right;
        var height = bounds.Height + top + bottom;

        if (!SetWindowPos(handle, 0, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE)) return false;

        // En changeant d'écran, une application peut se redimensionner elle-même : on insiste une fois.
        if (GetWindowRect(handle, out var actual) && !actual.ToPixelRect().IsCloseTo(new PixelRect(x, y, width, height), 1))
            SetWindowPos(handle, 0, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);

        if (maximized) ShowWindow(handle, SW_MAXIMIZE);
        return true;
    }

    // Windows 10 et 11 ajoutent autour des fenêtres une bordure invisible qu'il faut compenser.
    private (int Left, int Top, int Right, int Bottom) InvisibleBorders(nint handle)
    {
        if (!GetWindowRect(handle, out var outer)) return default;
        var frame = GetBounds(handle);
        var borders = (frame.X - outer.Left, frame.Y - outer.Top, outer.Right - frame.Right, outer.Bottom - frame.Bottom);
        var plausible = new[] { borders.Item1, borders.Item2, borders.Item3, borders.Item4 }.All(v => v is >= 0 and <= 32);
        return plausible ? borders : default;
    }

    public bool Park(nint handle)
    {
        if (IsHungAppWindow(handle) || IsIconic(handle)) return true;
        if (IsZoomed(handle)) ShowWindow(handle, SW_SHOWNOACTIVATE);
        if (!GetWindowRect(handle, out var rect)) return true;

        var below = Screens().Max(s => s.Bounds.Bottom) + ParkingGap;
        // Au fond de la pile pour que Windows ne l'active pas à la place d'une fenêtre visible,
        // sauf si elle est « toujours au premier plan » : ce réglage ne doit pas être perdu.
        var flags = SWP_NOSIZE | SWP_NOACTIVATE | (IsTopmost(handle) ? SWP_NOZORDER : 0);
        return SetWindowPos(handle, HWND_BOTTOM, rect.Left, below, 0, 0, flags);
    }

    public void Restore(nint handle, PixelRect bounds, bool maximized)
    {
        if (!IsIconic(handle))
        {
            Place(handle, bounds, maximized);
            return;
        }

        // Réduite : on corrige seulement l'endroit où elle réapparaîtra.
        var placement = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(handle, ref placement)) return;
        var primary = Screens().First(s => s.Primary);
        var offsetX = primary.WorkArea.X - primary.Bounds.X;
        var offsetY = primary.WorkArea.Y - primary.Bounds.Y;
        placement.NormalPosition = RECT.From(bounds with { X = bounds.X - offsetX, Y = bounds.Y - offsetY });
        placement.ShowCmd = SW_SHOWMINNOACTIVE;
        placement.Flags = maximized ? 0x2 /* se rouvre agrandie */ : 0;
        SetWindowPlacement(handle, ref placement);
    }

    private static bool IsTopmost(nint handle) => ((long)GetWindowLongPtr(handle, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

    public void Raise(nint handle)
    {
        if (IsTopmost(handle)) return;
        const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
        SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, flags);
        SetWindowPos(handle, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
    }

    public void Focus(nint handle)
    {
        if (SetForegroundWindow(handle)) return;
        // Windows réserve ce droit au programme qui a reçu la dernière entrée :
        // une touche sans effet (0xE8, non attribuée) suffit à l'obtenir.
        keybd_event(0xE8, 0, 0, 0);
        keybd_event(0xE8, 0, 2, 0);
        SetForegroundWindow(handle);
    }

    public void FocusDesktop() => Focus(GetShellWindow());

    public void Close(nint handle) => PostMessage(handle, WM_CLOSE, 0, 0);

    /// <summary>Ramène à l'écran les fenêtres restées hors champ (après un arrêt brutal, par exemple).</summary>
    public int Rescue()
    {
        var area = WorkArea;
        var count = 0;
        foreach (var window in ListWindows())
        {
            if (IsIconic(window.Handle) || IsOnScreen(GetBounds(window.Handle))) continue;
            var step = 40 * (count % 8);
            if (Place(window.Handle, new PixelRect(area.X + step, area.Y + step, area.Width * 2 / 3, area.Height * 2 / 3), false))
                count++;
        }
        return count;
    }
}
