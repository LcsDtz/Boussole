using System.Diagnostics;
using System.Runtime.InteropServices;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.Tests;

/// <summary>Les fenêtres cobayes, et de quoi vérifier où elles sont.</summary>
internal sealed class Dummies : IDisposable
{
    private readonly List<Process> _processes = [];
    private readonly Win32WindowSystem _system = new();

    public WindowInfo Open(string title, params string[] options)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--dummy");
        start.ArgumentList.Add(title);
        foreach (var option in options) start.ArgumentList.Add(option);
        var process = Process.Start(start)!;
        _processes.Add(process);

        for (var i = 0; i < 100; i++)
        {
            Thread.Sleep(100);
            var window = _system.ListWindows().FirstOrDefault(w => w.ProcessId == process.Id && w.Title == title);
            if (window is null) continue;
            Thread.Sleep(600);
            return window;
        }
        throw new InvalidOperationException($"La fenêtre {title} n'est pas apparue.");
    }

    public bool Exited(WindowInfo window) => _processes.First(p => p.Id == window.ProcessId).WaitForExit(5000);

    public void Dispose()
    {
        foreach (var process in _processes.Where(p => !p.HasExited)) process.Kill();
    }

    public static void Near(PixelRect expected, PixelRect actual, string what) =>
        Check.True(expected.IsCloseTo(actual, 3), $"{what} : attendu {expected}, obtenu {actual}");

    public static void Hidden(Win32WindowSystem system, WindowInfo window, string what) =>
        Check.True(!system.IsShowing(window.Handle), $"{what} visible sur un écran : {system.GetOuterBounds(window.Handle)}");

    /// <summary>Le programme dont la fenêtre occupe ce point de l'écran, masquage compris.</summary>
    public static nint At(int x, int y) => GetAncestor(WindowFromPoint(new Point { X = x, Y = y }), 2 /* GA_ROOT */);

    public static bool HasRegion(nint window) => GetWindowRgnBox(window, out _) != 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern int GetWindowRgnBox(nint window, out Box box);
}
