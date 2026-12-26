using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

/// <summary>Les processus d'une application, pour la quitter tout entière et elle seule.</summary>
internal static class AppProcesses
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public static RunningApp? Of(nint window)
    {
        var id = Win32WindowSystem.ProcessIdOf(window);
        if (id == Environment.ProcessId || Read(id) is not { } own || IsProtected(own.Path)) return null;

        // La fenêtre appartient parfois à un assistant du programme : celle de Steam est à « steamwebhelper ».
        var tree = ProcessTree.Snapshot();
        var root = own;
        while (Read(tree.ParentOf(root.Id)) is { } parent && parent.Id != Environment.ProcessId &&
               parent.Started <= root.Started && SameApp(root.Path, parent.Path))
            root = parent;

        var name = UI.AppNames.ForFile(root.Path, Path.GetFileNameWithoutExtension(root.Path));
        return new RunningApp(Path.GetFileName(root.Path).ToLowerInvariant(), name, root == own ? [own] : [root, own]);
    }

    // L'Explorateur est aussi le Bureau ; un navigateur a d'autres fenêtres, d'autres profils.
    private static bool IsProtected(string path) =>
        path.StartsWith(Windows + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
        WindowMatcher.Browsers.Contains(Path.GetFileNameWithoutExtension(path));

    // Même programme, ou même éditeur installé juste au-dessus. Un jeu lancé par Steam n'est pas Steam.
    private static bool SameApp(string child, string parent)
    {
        if (child.Equals(parent, StringComparison.OrdinalIgnoreCase)) return true;
        if (IsProtected(parent) || Path.GetDirectoryName(parent) is not { } folder ||
            !child.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        return Company(child) is { Length: > 0 } company && company.Equals(Company(parent), StringComparison.OrdinalIgnoreCase) &&
               !child.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase);
    }

    private static string? Company(string path)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(path).CompanyName?.Trim();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public static bool IsRunning(RunningApp app) => app.Processes.Any(IsAlive);

    private static bool IsAlive((int Id, long Started, string Path) process) => Read(process.Id) == process;

    /// <summary>
    /// Ses processus encore en vie : les siens et leurs descendants qui sont le même programme. Un navigateur ouvert
    /// depuis Discord, ou un jeu depuis Steam, n'en fait pas partie.
    /// </summary>
    public static IReadOnlySet<int> MembersOf(RunningApp app)
    {
        var tree = ProcessTree.Snapshot();
        var paths = app.Processes.Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return app.Processes.Where(IsAlive)
            .SelectMany(p => tree.FamilyOf(p.Id).Where(id => id == p.Id ||
                Read(id) is { } child && child.Started >= p.Started && paths.Contains(child.Path)))
            .Where(id => id != Environment.ProcessId)
            .ToHashSet();
    }

    public static RunningApp AskToQuit(RunningApp app)
    {
        var members = MembersOf(app);
        var whole = app with { Processes = [.. members.Select(Read).OfType<(int, long, string)>()] };
        // À part : une application lente à répondre ne doit pas figer Boussole.
        Task.Run(() =>
        {
            const nint CloseApp = 1; // ENDSESSION_CLOSEAPP : seule cette application s'arrête, pas Windows
            const uint AbortIfHung = 2;
            var asked = new List<nint>();
            EnumWindows((window, _) =>
            {
                if (members.Contains(Win32WindowSystem.ProcessIdOf(window))) asked.Add(window);
                return true;
            }, 0);
            // Comme Windows : un seul refus, et personne ne s'arrête. Une fenêtre qui ne répond pas ne refuse pas.
            var agreed = asked.All(window =>
                SendMessageTimeout(window, WM_QUERYENDSESSION, 0, CloseApp, AbortIfHung, 500, out var accepted) == 0 || accepted != 0);
            foreach (var window in asked)
                SendMessageTimeout(window, WM_ENDSESSION, agreed ? 1 : 0, CloseApp, AbortIfHung, 500, out _);
        });
        return whole;
    }

    public static void Quit(RunningApp app)
    {
        foreach (var id in MembersOf(app))
        {
            try
            {
                using var process = Process.GetProcessById(id);
                process.Kill();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // Déjà terminé, ou lancé en administrateur : on ne peut rien de plus.
            }
        }
    }

    private static (int Id, long Started, string Path)? Read(int id)
    {
        if (id <= 4 || AppIdentity.PathOf(id) is not { } path) return null;
        try
        {
            using var process = Process.GetProcessById(id);
            return process.HasExited ? null : (id, process.StartTime.Ticks, path);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }
}