using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.Tests;

/// <summary>
/// Deux profils Chrome, avec le même titre de fenêtre, dans un dossier de profils jetable : le Chrome de
/// l'utilisateur n'est ni lu ni touché.
/// </summary>
internal static class ChromeTests
{
    public static void Run()
    {
        Console.WriteLine("Profils Chrome");
        var chrome = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            }
            .Select(folder => Path.Combine(folder, @"Google\Chrome\Application\chrome.exe"))
            .FirstOrDefault(File.Exists);
        if (chrome is null)
        {
            Console.WriteLine("  (Chrome n'est pas installé : essais sautés)");
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), $"boussole-chrome-{Guid.NewGuid():N}");
        var data = Path.Combine(root, "donnees");
        Directory.CreateDirectory(data);
        string Page(string name)
        {
            var file = Path.Combine(root, name + ".html");
            File.WriteAllText(file, "<!doctype html><meta charset=utf-8><title>Page commune</title><p>" + name);
            return new Uri(file).AbsoluteUri;
        }
        var (pageA, pageB, secret) = (Page("a"), Page("b"), Page("prive"));

        var system = new Win32WindowSystem();
        Process Launch(string profile, string page, params string[] extra)
        {
            var start = new ProcessStartInfo(chrome) { UseShellExecute = false };
            foreach (var argument in new[] { "--user-data-dir=" + data, "--profile-directory=" + profile, "--no-first-run", "--no-default-browser-check" }
                         .Concat(extra).Append("--new-window").Append(page))
                start.ArgumentList.Add(argument);
            return Process.Start(start)!;
        }

        var browser = Launch("Profile A", pageA);
        List<WindowInfo> Mine() => system.ListWindows().Where(w => w.ProcessId == browser.Id).ToList();
        WindowInfo Appeared(IReadOnlySet<nint> before)
        {
            for (var i = 0; i < 150; i++)
            {
                Thread.Sleep(100);
                if (Mine().FirstOrDefault(w => !before.Contains(w.Handle) && w.Title.StartsWith("Page commune")) is not null)
                {
                    Thread.Sleep(1500);
                    return Mine().First(w => !before.Contains(w.Handle) && w.Title.StartsWith("Page commune"));
                }
            }
            throw new InvalidOperationException("La fenêtre Chrome n'est pas apparue.");
        }
        IReadOnlySet<nint> Handles() => Mine().Select(w => w.Handle).ToHashSet();

        try
        {
            var a = Appeared(new HashSet<nint>());
            var before = Handles();
            Launch("Profile B", pageB).Dispose();
            var b = Appeared(before);
            // Le navigateur écrit la liste de ses profils avec un peu de retard.
            for (var i = 0; i < 200 && !KnowsBoth(data); i++) Thread.Sleep(100);
            AppLaunch describedA = null!, describedB = null!;

            Check.Run("deux fenêtres au même titre ont deux identités différentes", () =>
            {
                Check.Equal(a.Title, b.Title, "titres");
                Check.True(a.AppId.Length > 0 && b.AppId.Length > 0 && a.AppId != b.AppId, $"{a.AppId} / {b.AppId}");
            });

            Check.Run("chaque fenêtre dit son profil, son dossier et sa page", () =>
            {
                describedA = system.DescribeLaunch(a.Handle, withPage: true)!;
                describedB = system.DescribeLaunch(b.Handle, withPage: true)!;
                Check.Equal("Profile A", describedA.Profile, "profil A");
                Check.Equal("Profile B", describedB.Profile, "profil B");
                Check.True(string.Equals(data, describedB.UserDataDir, StringComparison.OrdinalIgnoreCase), $"dossier {describedB.UserDataDir}");
                Check.Equal(pageA, describedA.Url, "page A");
                Check.Equal(pageB, describedB.Url, "page B");
                Check.True(describedA.ProfileName is { Length: > 0 } && describedA.ProfileName != describedB.ProfileName,
                    $"noms « {describedA.ProfileName} » / « {describedB.ProfileName} »");
            });

            Check.Run("la page d'une navigation privée n'est jamais relevée", () =>
            {
                var known = Handles();
                Launch("Profile A", secret, "--incognito").Dispose();
                var hidden = Appeared(known);
                var launch = system.DescribeLaunch(hidden.Handle, withPage: true)!;
                Check.Equal(null, launch.Url, "page privée");
                PostMessage(hidden.Handle, 0x0010, 0, 0);
                Thread.Sleep(1000);
            });

            Check.Run("la scène rouvre le bon profil, sur la bonne page, à la bonne place", () =>
            {
                var config = new AppConfig();
                var board = new Board(system, config);
                var queue = new LaunchQueue(board, AppLauncher.Start);
                try
                {
                    var first = board.Add(Mine().First(w => w.Handle == a.Handle), Zone.Center);
                    var second = board.Add(Mine().First(w => w.Handle == b.Handle), Zone.Center);
                    board.Move(first, Zone.Center, new RelativeRect(0, 0, 0.5, 1));
                    board.Move(second, Zone.Center, new RelativeRect(0.5, 0, 0.5, 1));
                    Thread.Sleep(800);
                    board.SaveScene(0, "Deux profils");

                    PostMessage(b.Handle, 0x0010, 0, 0);
                    for (var i = 0; i < 100 && system.Exists(b.Handle); i++) Thread.Sleep(100);
                    board.Refresh();

                    var missing = board.LoadScene(0);
                    Check.Equal(1, missing.Count, "manquantes");
                    Check.Equal("Profile B", missing[0].Launch!.Profile, "profil à rouvrir");
                    queue.Start(missing);
                    for (var i = 0; i < 200 && queue.Busy; i++)
                    {
                        Thread.Sleep(200);
                        queue.Tick();
                    }
                    Check.True(queue.Failed.Count == 0 && !queue.Busy, "pas rouverte");

                    var reopened = board.Config.Windows.First(e => e.Launch!.Profile == "Profile B");
                    var handle = board.HandleOf(reopened);
                    Check.True(handle != 0 && handle != b.Handle, "aucune fenêtre");
                    Thread.Sleep(1500);
                    var now = system.DescribeLaunch(handle, withPage: true)!;
                    Check.Equal("Profile B", now.Profile, "profil rouvert");
                    Check.Equal(pageB, now.Url, "page rouverte");
                    Dummies.Near(new RelativeRect(0.5, 0, 0.5, 1).ToPixels(system.WorkArea), system.GetBounds(handle), "place");
                    Check.True(board.HandleOf(board.Config.Windows.First(e => e.Launch!.Profile == "Profile A")) == a.Handle, "A déplacée");
                }
                finally
                {
                    queue.Cancel();
                    board.RestoreAll();
                }
            });
        }
        finally
        {
            foreach (var window in Mine()) PostMessage(window.Handle, 0x0010, 0, 0);
            if (!browser.WaitForExit(8000)) browser.Kill(entireProcessTree: true);
            browser.Dispose();
            for (var i = 0; i < 20 && Directory.Exists(root); i++)
            {
                try
                {
                    Directory.Delete(root, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(500);
                }
            }
        }
    }

    private static bool KnowsBoth(string data)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(data, "Local State"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var text = new StreamReader(stream).ReadToEnd();
            return text.Contains("\"Profile A\"") && text.Contains("\"Profile B\"");
        }
        catch (IOException)
        {
            return false;
        }
    }

    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
}
