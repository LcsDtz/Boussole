using Boussole.Core;

namespace Boussole.Tests;

/// <summary>Un Windows imaginaire : un écran de 2000×1040 avec une barre des tâches de 40 pixels.</summary>
internal sealed class FakeWindows : IWindowSystem
{
    public enum OnClose { Exits, HidesInTray, AsksFirst, Lingers }

    /// <summary>Les applications qui tournent encore, par la poignée de leur fenêtre d'origine.</summary>
    public HashSet<nint> Running { get; } = [];

    public sealed class Window
    {
        public required nint Handle;
        public required string Title;
        public required string Process;
        public PixelRect Bounds;
        public bool Minimized, Maximized, Refuses;
        public bool Visible = true;
        /// <summary>Ce que fait l'application quand on la ferme.</summary>
        public OnClose WhenClosed;
        public string AppId = "";
        public AppLaunch? Launch;
        public string? Url;
    }

    private static readonly PixelRect Screen = new(0, 0, 2000, 1040);
    private nint _next = 100;

    public Dictionary<nint, Window> All { get; } = [];
    public List<string> Log { get; } = [];
    public PixelRect WorkArea => new(0, 0, 2000, 1000);
    public nint Foreground { get; set; }

    /// <summary>Un second écran, quand un essai en a besoin.</summary>
    public PixelRect? OtherScreen { get; set; }

    /// <summary>La fenêtre sous la souris.</summary>
    public nint Pointer { get; set; }

    // La pile des fenêtres : la dernière est devant.
    private readonly List<nint> _stack = [];

    public bool Above(Window front, Window back) => _stack.IndexOf(front.Handle) > _stack.IndexOf(back.Handle);

    public Window Open(string title, string process, PixelRect? at = null)
    {
        var window = new Window { Handle = _next++, Title = title, Process = process, Bounds = at ?? new PixelRect(100, 100, 800, 600) };
        All[window.Handle] = window;
        Running.Add(window.Handle);
        _stack.Add(window.Handle);
        return window;
    }

    public bool IsUnderPointer(nint handle) => Pointer == handle;

    public WindowInfo Info(Window w) => new(w.Handle, w.Title, w.Process, "Classe", (int)w.Handle, w.AppId);

    public void Minimize(nint handle) => All[handle].Minimized = true;

    public AppLaunch? DescribeLaunch(nint handle, bool withPage)
    {
        var w = All[handle];
        return w.Launch is { } launch ? launch with { Url = withPage ? w.Url : null } : null;
    }

    public void Remove(Window w) => All.Remove(w.Handle);

    public IReadOnlyList<WindowInfo> ListWindows() => All.Values.Where(w => w.Visible).Select(Info).ToList();
    public bool IsOnScreen(PixelRect r) => Screen.ContainsPoint(r.X + r.Width / 2, r.Y + r.Height / 2);
    public bool IsShowing(nint handle) =>
        Screen.Intersects(All[handle].Bounds) || OtherScreen?.Intersects(All[handle].Bounds) == true;
    public bool IsOnOtherScreen(PixelRect r) => OtherScreen?.ContainsPoint(r.X + r.Width / 2, r.Y + r.Height / 2) == true;
    public void Unclip(nint handle) { }
    public nint RootOwner(nint handle) => handle;
    public bool Exists(nint handle) => All.ContainsKey(handle);
    public bool IsVisible(nint handle) => All.TryGetValue(handle, out var w) && w.Visible;
    public bool IsMinimized(nint handle) => All.TryGetValue(handle, out var w) && w.Minimized;
    public bool IsMaximized(nint handle) => All.TryGetValue(handle, out var w) && w.Maximized;
    public PixelRect GetBounds(nint handle) => All[handle].Bounds;
    public PixelRect GetOuterBounds(nint handle) => All[handle].Bounds;

    public bool Place(nint handle, PixelRect bounds, bool settled)
    {
        var w = All[handle];
        if (w.Refuses) return false;
        w.Minimized = false;
        w.Maximized = false;
        w.Bounds = bounds;
        return true;
    }

    public void Unminimize(nint handle) => All[handle].Minimized = false;

    public void Maximize(nint handle)
    {
        All[handle].Maximized = true;
        All[handle].Bounds = WorkArea;
    }

    public bool Park(nint handle)
    {
        var w = All[handle];
        if (w.Refuses) return false;
        w.Maximized = false;
        w.Bounds = w.Bounds with { Y = 1240 };
        _stack.Remove(handle);
        _stack.Insert(0, handle);
        return true;
    }

    public void Restore(nint handle, PixelRect bounds, bool maximized)
    {
        var w = All[handle];
        w.Bounds = bounds;
        w.Maximized = maximized;
    }

    public void UpdateClip(nint handle) { }
    public void Recover(nint handle) { }
    public void Raise(nint handle)
    {
        _stack.Remove(handle);
        _stack.Add(handle);
    }

    public void Focus(nint handle) => Foreground = handle;

    public void FocusDesktop()
    {
        Foreground = 0;
        Log.Add("bureau");
    }

    public bool Close(nint handle)
    {
        var w = All[handle];
        if (w.Refuses) return false;
        Log.Add($"fermer {w.Title}");
        if (w.WhenClosed == OnClose.HidesInTray) w.Visible = false;
        if (w.WhenClosed is OnClose.Exits or OnClose.Lingers) All.Remove(handle);
        if (w.WhenClosed == OnClose.Exits) Running.Remove(handle);
        return true;
    }

    public RunningApp? AppOf(nint handle) => WindowMatcher.Browsers.Contains(All[handle].Process)
        ? null
        : new RunningApp(All[handle].Process, All[handle].Process, [((int)handle, 0, All[handle].Process)]);

    public bool IsRunning(RunningApp app) => Running.Contains(app.Processes[0].Id);
    public bool HasWindows(RunningApp app) => All.Values.Any(w => w.Visible && w.Process == app.Key);
    public RunningApp AskToQuit(RunningApp app)
    {
        Log.Add($"demander à {app.Name} de quitter");
        return app;
    }

    public void Quit(RunningApp app)
    {
        Log.Add($"arrêter {app.Name}");
        Running.Remove(app.Processes[0].Id);
        All.Remove(app.Processes[0].Id);
    }
}
