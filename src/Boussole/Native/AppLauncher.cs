using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Boussole.Core;

namespace Boussole.Native;

internal static class AppLauncher
{
    public static bool Start(AppLaunch launch)
    {
        if (LaunchCommand.For(launch, File.Exists) is not var (file, arguments)) return false;
        try
        {
            // Boussole en administrateur : les applications rouvertes ne doivent pas l'être pour autant.
            if (IsElevated) return StartThroughExplorer(file, arguments);

            var start = new ProcessStartInfo(file) { UseShellExecute = true };
            if (Path.IsPathRooted(file)) start.WorkingDirectory = Path.GetDirectoryName(file)!;
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or
                                      UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    public static bool IsElevated =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    // L'Explorateur tourne avec les droits ordinaires : ce qu'il ouvre aussi. Un raccourci temporaire porte
    // les arguments.
    internal static bool StartThroughExplorer(string file, IReadOnlyList<string> arguments)
    {
        var target = Path.IsPathRooted(file) ? file : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), file);
        var link = Path.Combine(Path.GetTempPath(), $"boussole-{Guid.NewGuid():N}.lnk");
        ShellShortcut.Create(link, target, Quote(arguments));
        using var explorer = Process.Start("explorer.exe", $"\"{link}\"");
        _ = Task.Delay(10_000).ContinueWith(_ => File.Delete(link), TaskScheduler.Default);
        return true;
    }

    /// <summary>Les règles de Windows pour regrouper des arguments en une ligne.</summary>
    internal static string Quote(IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder();
        foreach (var argument in arguments)
        {
            if (line.Length > 0) line.Append(' ');
            if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
            {
                line.Append(argument);
                continue;
            }
            line.Append('"');
            var slashes = 0;
            foreach (var c in argument)
            {
                if (c == '\\') { slashes++; continue; }
                line.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            line.Append('\\', slashes * 2).Append('"');
        }
        return line.ToString();
    }
}
