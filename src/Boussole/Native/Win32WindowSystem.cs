using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

public sealed record ScreenInfo(string Name, PixelRect Bounds, PixelRect WorkArea, bool Primary);

public sealed class Win32WindowSystem(Func<string?>? preferredScreen = null) : IDesktop
{
    public IReadOnlyList<ScreenInfo> AllScreens => Screens();

    // Explicites : TitleOf et ProcessIdOf existent aussi en version statique.
    string IDesktop.TitleOf(nint handle) => TitleOf(handle);
    int IDesktop.ProcessIdOf(nint handle) => ProcessIdOf(handle);
    bool IDesktop.IsShown(nint handle) => IsWindowVisible(handle);
    ImageSource? IDesktop.IconOf(nint handle) => UI.WindowIcons.For(handle);
    string IDesktop.AppNameOf(nint handle, string processName) => UI.AppNames.For(handle, processName);
    ImageSource? IDesktop.IconOfFile(string? path) => UI.WindowIcons.ForFile(path);
    string IDesktop.AppNameOfFile(string? path, string processName) => UI.AppNames.ForFile(path, processName);

    // Marge entre le bas du dernier écran et les fenêtres rangées.
    private const int ParkingGap = 200;

    private static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
    ];

    // Fenêtres que nous avons masquées en partie, et bordures invisibles mesurées.
    private readonly HashSet<nint> _clipped = [];
    private readonly Dictionary<nint, (int Left, int Top, int Right, int Bottom)> _borders = [];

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

    public bool IsShowing(nint handle)
    {
        var rect = GetOuterBounds(handle);
        return Screens().Any(s => s.Bounds.Intersects(rect));
    }

    public IReadOnlyList<WindowInfo> ListWindows()
    {
        var processes = ProcessTree.Snapshot();
        var result = new List<WindowInfo>();
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out var processId);
            if (processId == Environment.ProcessId || !IsApplicationWindow(handle)) return true;
            result.Add(new WindowInfo(handle, TitleOf(handle), processes.NameOf((int)processId), ClassOf(handle),
                (int)processId, AppIdentity.OfWindow(handle)));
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
    private static bool IsApplicationWindow(nint handle, bool otherDesktops = false)
    {
        const int ByShell = 2; // Windows la masque parce qu'elle est sur un autre bureau virtuel
        if (!IsWindowVisible(handle) || TitleOf(handle).Length == 0) return false;
        if (DwmGetWindowAttribute(handle, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0 &&
            !(otherDesktops && cloaked == ByShell)) return false;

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

    public PixelRect GetOuterBounds(nint handle)
    {
        GetWindowRect(handle, out var rect);
        return rect.ToPixelRect();
    }

    public bool Place(nint handle, PixelRect bounds, bool settled)
    {
        // Une application figée bloquerait Boussole : on la laisse où elle est.
        if (IsHungAppWindow(handle)) return true;
        if (!MoveFrame(handle, bounds, settled, out var outer)) return false;
        Clip(handle, bounds, outer);
        return true;
    }

    public bool IsUnderPointer(nint handle) =>
        GetCursorPos(out var cursor) && GetAncestor(WindowFromPoint(cursor), GA_ROOTOWNER) == handle;

    // Sortir une fenêtre de l'état agrandi ou réduit la ferait repasser par son ancienne place, parfois sur un
    // autre écran : on lui indique d'abord celle où elle doit réapparaître.
    private static void Unfold(nint handle, PixelRect target)
    {
        var placement = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(handle, ref placement))
        {
            ShowWindow(handle, SW_SHOWNOACTIVATE);
            return;
        }
        placement.NormalPosition = ToWorkspace(target);
        placement.ShowCmd = SW_SHOWNOACTIVATE;
        placement.Flags = 0;
        SetWindowPlacement(handle, ref placement);
    }

    // Windows compte ces positions-là à partir de la zone de travail de l'écran principal.
    private static RECT ToWorkspace(PixelRect rect)
    {
        var primary = Screens().First(s => s.Primary);
        return RECT.From(rect with
        {
            X = rect.X - (primary.WorkArea.X - primary.Bounds.X),
            Y = rect.Y - (primary.WorkArea.Y - primary.Bounds.Y),
        });
    }

    private bool MoveFrame(nint handle, PixelRect bounds, bool settled, out PixelRect outer)
    {
        if (IsIconic(handle) || IsZoomed(handle)) Unfold(handle, bounds);

        var (left, top, right, bottom) = InvisibleBorders(handle);
        outer = new PixelRect(bounds.X - left, bounds.Y - top, bounds.Width + left + right, bounds.Height + top + bottom);
        var current = GetOuterBounds(handle);
        if (current != outer)
        {
            var flags = SWP_NOZORDER | SWP_NOACTIVATE;
            // Pendant un glissement, on n'attend pas les applications lentes.
            if (!settled) flags |= SWP_ASYNCWINDOWPOS;
            // Sans changement de taille, l'application n'a rien à redessiner : le mouvement reste fluide.
            var sameSize = current.Width == outer.Width && current.Height == outer.Height;
            if (!SetWindowPos(handle, 0, outer.X, outer.Y, outer.Width, outer.Height, flags | (sameSize ? SWP_NOSIZE : 0)))
                return false;

            // En changeant d'écran, une application peut se redimensionner elle-même : on insiste une fois.
            if (settled && !GetOuterBounds(handle).IsCloseTo(outer, 1))
                SetWindowPos(handle, 0, outer.X, outer.Y, outer.Width, outer.Height, flags);
        }

        return true;
    }

    public void UpdateClip(nint handle)
    {
        var outer = GetOuterBounds(handle);
        var (left, top, right, bottom) = InvisibleBorders(handle);
        Clip(handle, new PixelRect(outer.X + left, outer.Y + top, outer.Width - left - right, outer.Height - top - bottom), outer);
    }

    // Une fenêtre à cheval sur le bord du plan se montrerait sur l'écran voisin : on n'en garde que
    // la partie située sur l'écran du plan.
    private void Clip(nint handle, PixelRect visible, PixelRect outer)
    {
        var screen = Screen;
        if (!Screens().Any(other => other.Name != screen.Name && other.Bounds.Intersects(visible)))
        {
            Unclip(handle);
            return;
        }

        var kept = outer.Intersect(screen.Bounds);
        var region = CreateRectRgn(kept.X - outer.X, kept.Y - outer.Y, kept.Right - outer.X, kept.Bottom - outer.Y);
        // En cas de succès, la région appartient désormais à Windows.
        if (SetWindowRgn(handle, region, true) != 0) _clipped.Add(handle);
        else DeleteObject(region);
    }

    public void Unclip(nint handle)
    {
        if (_clipped.Remove(handle)) SetWindowRgn(handle, 0, true);
    }

    public bool IsOnOtherScreen(PixelRect rect)
    {
        var plan = Screen.Name;
        return Screens().Any(s => s.Name != plan && s.Bounds.ContainsPoint(rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
    }

    public void Recover(nint handle)
    {
        if (IsZoomed(handle) || IsIconic(handle) || GetWindowRgnBox(handle, out _) == 0) return;
        // Un masquage posé par nous concerne toujours une fenêtre qui dépasse de l'écran.
        var outer = GetOuterBounds(handle);
        if (Screen.Bounds.Intersect(outer) != outer) SetWindowRgn(handle, 0, true);
    }

    // Windows 10 et 11 ajoutent autour des fenêtres une bordure invisible qu'il faut compenser.
    // Mesurée une fois : pendant un glissement les deux mesures ne sont pas synchrones.
    private (int Left, int Top, int Right, int Bottom) InvisibleBorders(nint handle)
    {
        if (_borders.TryGetValue(handle, out var known)) return known;
        if (_clipped.Contains(handle) || !GetWindowRect(handle, out var outer)) return default;
        var frame = GetBounds(handle);
        var borders = (frame.X - outer.Left, frame.Y - outer.Top, outer.Right - frame.Right, outer.Bottom - frame.Bottom);
        var plausible = new[] { borders.Item1, borders.Item2, borders.Item3, borders.Item4 }.All(v => v is >= 0 and <= 32);
        if (!plausible) return default;
        return _borders[handle] = borders;
    }

    public void Maximize(nint handle) => ShowWindow(handle, SW_MAXIMIZE);

    public void Unminimize(nint handle)
    {
        if (!IsHungAppWindow(handle)) ShowWindow(handle, SW_RESTORE);
    }

    public void Minimize(nint handle)
    {
        if (!IsHungAppWindow(handle) && IsWindowVisible(handle) && !IsIconic(handle)) ShowWindow(handle, SW_SHOWMINNOACTIVE);
    }

    public AppLaunch? DescribeLaunch(nint handle, bool withPage)
    {
        var processId = ProcessIdOf(handle);
        var processName = ProcessTree.Snapshot().NameOf(processId);
        var windowId = AppIdentity.OfWindow(handle);

        // Une application du Store se rouvre par son identifiant ; la fenêtre le porte quand un hôte l'affiche.
        var package = AppIdentity.PackageOf(processId) ?? (windowId.Contains('!') ? windowId : null);
        if (package is not null) return new AppLaunch { PackageId = package };
        if (processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) ||
            AppIdentity.PathOf(processId) is not { } path) return null;

        var launch = new AppLaunch { Path = path };
        if (!WindowMatcher.Browsers.Contains(processName)) return launch;
        launch = Browsers.Describe(launch, processName, windowId, AppIdentity.RelaunchOfWindow(handle),
            AppIdentity.CommandLineOf(processId));
        return withPage ? launch with { Url = Browsers.PageOf(handle, TimeSpan.FromSeconds(3)) } : launch;
    }

    public bool Park(nint handle)
    {
        if (IsHungAppWindow(handle) || IsIconic(handle)) return true;
        if (IsZoomed(handle)) Unfold(handle, GetBounds(handle));
        if (!GetWindowRect(handle, out var rect)) return true;

        var below = Screens().Max(s => s.Bounds.Bottom) + ParkingGap;
        // Au fond de la pile pour que Windows ne l'active pas à la place d'une fenêtre visible,
        // sauf si elle est « toujours au premier plan » : ce réglage ne doit pas être perdu.
        var flags = SWP_NOSIZE | SWP_NOACTIVATE | (IsTopmost(handle) ? SWP_NOZORDER : 0);
        var moved = SetWindowPos(handle, HWND_BOTTOM, rect.Left, below, 0, 0, flags);
        Unclip(handle);
        return moved;
    }

    public void Restore(nint handle, PixelRect bounds, bool maximized)
    {
        Unclip(handle);
        var hidden = !IsWindowVisible(handle);
        if (!IsIconic(handle) && !hidden)
        {
            // Sans masquage : sa place d'origine est peut-être sur un autre écran.
            if (!IsHungAppWindow(handle)) MoveFrame(handle, bounds, settled: true, out _);
            if (maximized) Maximize(handle);
            return;
        }

        // Réduite, ou cachée près de l'horloge : on corrige seulement l'endroit où elle réapparaîtra.
        var placement = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(handle, ref placement)) return;
        placement.NormalPosition = ToWorkspace(bounds);
        placement.ShowCmd = hidden ? SW_HIDE : SW_SHOWMINNOACTIVE;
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

    public bool Close(nint handle) => PostMessage(handle, WM_CLOSE, 0, 0) || !IsWindow(handle);

    public RunningApp? AppOf(nint handle) => AppProcesses.Of(handle);
    public bool IsRunning(RunningApp app) => AppProcesses.IsRunning(app);
    public RunningApp AskToQuit(RunningApp app) => AppProcesses.AskToQuit(app);
    public void Quit(RunningApp app) => AppProcesses.Quit(app);

    public bool HasWindows(RunningApp app)
    {
        var members = AppProcesses.MembersOf(app);
        var found = false;
        EnumWindows((handle, _) =>
        {
            found = members.Contains(ProcessIdOf(handle)) && IsApplicationWindow(handle, otherDesktops: true);
            return !found;
        }, 0);
        return found;
    }

    /// <summary>Ramène à l'écran les fenêtres restées hors champ (après un arrêt brutal, par exemple).</summary>
    public int Rescue(Func<WindowInfo, bool>? only = null)
    {
        var area = WorkArea;
        var count = 0;
        foreach (var window in ListWindows().Where(w => only?.Invoke(w) ?? true))
        {
            Recover(window.Handle);
            if (IsIconic(window.Handle) || IsOnScreen(GetBounds(window.Handle))) continue;
            var step = 40 * (count % 8);
            if (Place(window.Handle, new PixelRect(area.X + step, area.Y + step, area.Width * 2 / 3, area.Height * 2 / 3), true))
                count++;
        }
        return count;
    }
}
