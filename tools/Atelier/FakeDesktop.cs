using System.Windows;
using System.Windows.Media;
using Boussole.Core;
using Boussole.Native;

namespace Atelier;

/// <summary>
/// Un bureau inventé : un écran de 1280×720 et quelques fausses applications. Rien n'est lu ni déplacé sur le
/// vrai PC.
/// </summary>
internal sealed class FakeDesktop : IDesktop
{
    public const int Width = 1280, Height = 720, TaskBar = 36;

    public sealed class Window(App app, nint handle, PixelRect bounds)
    {
        public App App => app;
        public nint Handle => handle;
        public PixelRect Bounds = bounds;
        public bool Minimized, Maximized;
        /// <summary>Instant de son apparition dans le film, pour l'animer.</summary>
        public int Born = -100;
    }

    private nint _next = 0x7F000000;
    private readonly PixelRect _screen = new(0, 0, Width, Height);

    /// <summary>La pile : la dernière est devant.</summary>
    public List<Window> Stack { get; } = [];

    public ScreenInfo Screen => new(@"\\.\DISPLAY1", _screen, WorkArea, true);
    public IReadOnlyList<ScreenInfo> AllScreens => [Screen];
    public PixelRect WorkArea => new(0, 0, Width, Height - TaskBar);
    public nint Foreground { get; private set; }

    public Window Open(App app, PixelRect? at = null)
    {
        var offset = 36 * Stack.Count;
        var window = new Window(app, _next++, at ?? new PixelRect(120 + offset, 60 + offset, 700, 480));
        Stack.Add(window);
        return window;
    }

    public Window Find(nint handle) => Stack.First(w => w.Handle == handle);
    public Window? Named(App app) => Stack.FirstOrDefault(w => w.App == app);

    public WindowInfo Info(Window w) => new(w.Handle, w.App.Title, w.App.Process, "Démo", (int)w.Handle);

    public IReadOnlyList<WindowInfo> ListWindows() => Stack.Select(Info).ToList();
    public bool IsOnScreen(PixelRect r) => _screen.ContainsPoint(r.X + r.Width / 2, r.Y + r.Height / 2);
    public bool IsShowing(nint handle) => !Find(handle).Minimized && _screen.Intersects(Find(handle).Bounds);
    public bool IsOnOtherScreen(PixelRect r) => false;
    public bool IsUnderPointer(nint handle) => false;
    public nint RootOwner(nint handle) => handle;
    public bool Exists(nint handle) => Stack.Any(w => w.Handle == handle);
    public bool IsVisible(nint handle) => Exists(handle);
    public bool IsMinimized(nint handle) => Exists(handle) && Find(handle).Minimized;
    public bool IsMaximized(nint handle) => Exists(handle) && Find(handle).Maximized;
    public PixelRect GetBounds(nint handle) => Find(handle).Bounds;
    public PixelRect GetOuterBounds(nint handle) => Find(handle).Bounds;

    public bool Place(nint handle, PixelRect bounds, bool settled)
    {
        var w = Find(handle);
        (w.Minimized, w.Maximized, w.Bounds) = (false, false, bounds);
        return true;
    }

    public void Unminimize(nint handle) => Find(handle).Minimized = false;
    public void Minimize(nint handle) => Find(handle).Minimized = true;

    public void Maximize(nint handle)
    {
        var w = Find(handle);
        (w.Maximized, w.Bounds) = (true, WorkArea);
    }

    public bool Park(nint handle)
    {
        var w = Find(handle);
        w.Bounds = w.Bounds with { Y = Height + 200 };
        return true;
    }

    public void Restore(nint handle, PixelRect bounds, bool maximized)
    {
        var w = Find(handle);
        (w.Bounds, w.Maximized) = (bounds, maximized);
    }

    public void Unclip(nint handle) { }
    public void UpdateClip(nint handle) { }
    public void Recover(nint handle) { }

    public void Raise(nint handle)
    {
        if (Stack.FirstOrDefault(w => w.Handle == handle) is not { } window) return;
        Stack.Remove(window);
        Stack.Add(window);
    }

    public void Focus(nint handle) => Foreground = handle;
    public void FocusDesktop() => Foreground = 0;
    public bool Close(nint handle) => Stack.RemoveAll(w => w.Handle == handle) > 0;
    public RunningApp? AppOf(nint handle) => null;
    public bool IsRunning(RunningApp app) => false;
    public bool HasWindows(RunningApp app) => false;
    public RunningApp AskToQuit(RunningApp app) => app;
    public void Quit(RunningApp app) { }

    public AppLaunch? DescribeLaunch(nint handle, bool withPage)
    {
        var app = Find(handle).App;
        return new AppLaunch { Path = app.Path, Url = withPage ? app.Url : null };
    }

    public string TitleOf(nint handle) => Exists(handle) ? Find(handle).App.Title : "";
    public int ProcessIdOf(nint handle) => (int)handle;
    public bool IsShown(nint handle) => true;
    public ImageSource? IconOf(nint handle) => Exists(handle) ? Find(handle).App.Icon : null;
    public string AppNameOf(nint handle, string processName) => App.ByProcess(processName).Name;
    public ImageSource? IconOfFile(string? path) => App.All.FirstOrDefault(a => a.Path == path)?.Icon;
    public string AppNameOfFile(string? path, string processName) => App.ByProcess(processName).Name;
}
