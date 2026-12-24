using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>Le nom sous lequel on connaît une application (« Google Chrome » plutôt que « chrome »).</summary>
internal static class AppNames
{
    private static readonly Dictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string For(nint window, string processName)
    {
        if (Cache.TryGetValue(processName, out var known)) return known;
        var fallback = processName.Length == 0 ? "Application" : char.ToUpperInvariant(processName[0]) + processName[1..];
        if (window == 0) return fallback;

        try
        {
            using var process = Process.GetProcessById(Win32WindowSystem.ProcessIdOf(window));
            var description = process.MainModule?.FileVersionInfo.FileDescription?.Trim();
            // L'hôte des applications du Store ne dit rien de l'application elle-même.
            if (string.IsNullOrEmpty(description) || description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                return fallback;
            return Cache[processName] = description;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            return fallback; // application lancée en administrateur ou déjà fermée
        }
    }

    /// <summary>Le titre sans le nom de l'application répété à la fin.</summary>
    public static string ShortTitle(string title, string app)
    {
        foreach (var separator in new[] { " - ", " — ", " – " })
            if (title.EndsWith(separator + app, StringComparison.OrdinalIgnoreCase))
                return title[..^(separator.Length + app.Length)];
        return title;
    }
}
