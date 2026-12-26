using System.Diagnostics;
using System.IO;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.Tests;

/// <summary>Couper une seule fenêtre de navigateur : la logique, puis de vrais navigateurs aux profils jetables.</summary>
internal static class TabSoundTests
{
    private sealed class FakeTabs : ITabSounds
    {
        public Dictionary<nint, List<SoundTab>> Windows { get; } = [];
        public int Toggles { get; private set; }
        public IReadOnlyList<SoundTab>? Read(nint window) => Windows.TryGetValue(window, out var tabs) ? [.. tabs] : null;

        public bool Toggle(nint window, string tab)
        {
            Toggles++;
            Flip(window, tab);
            return true;
        }

        public void Flip(nint window, string tab)
        {
            var i = Windows[window].FindIndex(t => t.Id == tab);
            Windows[window][i] = Windows[window][i] with { Muted = !Windows[window][i].Muted };
        }
    }

    public static void Logic()
    {
        Check.Run("couper une fenêtre laisse jouer les autres, et suit les nouveaux onglets", () =>
        {
            var tabs = new FakeTabs();
            tabs.Windows[1] = [new SoundTab("a", false, true)];
            tabs.Windows[2] = [new SoundTab("b", false, true)];
            var muter = new WindowMuter(tabs);
            muter.SetMuted(1, true);
            muter.Apply();
            Check.True(tabs.Windows[1][0].Muted && !tabs.Windows[2][0].Muted, "une seule");
            tabs.Windows[1].Add(new SoundTab("c", false, true));
            muter.Apply();
            Check.True(tabs.Windows[1][1].Muted, "nouvel onglet");
            Check.Equal(MuteStatus.Muted, muter.StatusOf(1), "état");
            Check.Equal(MuteStatus.None, muter.StatusOf(2), "l'autre");
        });

        Check.Run("rétablir ne touche que nos onglets, même en pause ; un choix fait à la main est respecté", () =>
        {
            var tabs = new FakeTabs();
            tabs.Windows[1] = [new SoundTab("a", false, true), new SoundTab("b", false, true), new SoundTab("déjà", true, true)];
            var muter = new WindowMuter(tabs);
            muter.SetMuted(1, true);
            muter.Apply();
            tabs.Flip(1, "b"); // rétabli dans le navigateur
            muter.Apply();
            muter.Apply();
            Check.True(!tabs.Windows[1][1].Muted, "recoupé malgré l'utilisateur");
            var paused = tabs.Windows[1][0];
            tabs.Windows[1].RemoveAt(0);
            muter.SetMuted(1, false);
            muter.Apply();
            Check.True(muter.Busy, "l'onglet en pause est oublié");
            tabs.Windows[1].Add(paused);
            muter.Apply();
            Check.True(!tabs.Windows[1].First(t => t.Id == "a").Muted, "pas rétabli");
            Check.True(tabs.Windows[1].First(t => t.Id == "déjà").Muted, "coupé par l'utilisateur, il doit le rester");
            Check.True(!muter.Busy, "suivi terminé");
        });

        Check.Run("sans son, elle attend ; sans l'option du navigateur, on le sait ; fermée, elle est oubliée", () =>
        {
            var tabs = new FakeTabs();
            tabs.Windows[1] = [];
            var muter = new WindowMuter(tabs);
            muter.SetMuted(1, true);
            muter.Apply();
            Check.Equal(MuteStatus.Waiting, muter.StatusOf(1), "silencieuse");
            tabs.Windows[1].Add(new SoundTab("a", false, false));
            muter.Apply();
            Check.Equal(MuteStatus.Locked, muter.StatusOf(1), "sans option");
            Check.Equal(0, tabs.Toggles, "appuis");
            tabs.Windows.Remove(1);
            muter.Apply();
            Check.True(!muter.Busy, "gardée en mémoire");
        });

        Check.Run("l'état d'un onglet se lit dans son nom, pas dans le titre de la page", () =>
        {
            Check.Equal(true, BrowserTabs.StateOf("Vidéo - Son coupé - Utilisation de la mémoire - 18 Mo"), "coupé");
            Check.Equal(false, BrowserTabs.StateOf("Vidéo\u00A0\u2013\u00A0Lecture audio"), "en lecture");
            Check.Equal(false, BrowserTabs.StateOf("Film - Audio muted - Audio playing"), "titre trompeur");
            Check.Equal(null, BrowserTabs.StateOf("Réunion - Micro utilisé"), "autre signal");
        });
    }

    /// <summary>« only » limite les essais à un navigateur : chrome, option ou edge.</summary>
    public static void Run(string only)
    {
        Console.WriteLine("Son d'une seule fenêtre");
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programs86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var chrome = Path.Combine(programs, @"Google\Chrome\Application\chrome.exe");
        var edge = Path.Combine(programs86, @"Microsoft\Edge\Application\msedge.exe");
        bool Wanted(string name) => only is not ("chrome" or "option" or "edge") || only == name;
        if (File.Exists(chrome) && Wanted("chrome")) Browser("Chrome sans l'option", chrome, null, locked: true);
        if (File.Exists(chrome) && Wanted("option")) Browser("Chrome avec l'option", chrome, "--enable-features=EnableTabMuting", locked: false);
        if (File.Exists(edge) && Wanted("edge")) Browser("Edge", edge, null, locked: false);
    }

    private static void Browser(string name, string exe, string? option, bool locked)
    {
        var root = Path.Combine(Path.GetTempPath(), $"boussole-son-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        // Un son bien réel, mais trop faible pour être entendu.
        string Page(string title)
        {
            var file = Path.Combine(root, title + ".html");
            File.WriteAllText(file, $"<!doctype html><meta charset=utf-8><title>{title}</title><script>const c=new AudioContext(),o=c.createOscillator()," +
                "g=c.createGain();g.gain.value=.002;o.connect(g);g.connect(c.destination);o.start()</script>");
            return new Uri(file).AbsoluteUri;
        }
        Process Launch(string page)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var argument in new[] { "--user-data-dir=" + Path.Combine(root, "donnees"), "--no-first-run", "--no-default-browser-check",
                         "--autoplay-policy=no-user-gesture-required", option, "--new-window", page }.OfType<string>())
                start.ArgumentList.Add(argument);
            return Process.Start(start)!;
        }

        var system = new Win32WindowSystem();
        var browser = Launch(Page("Essai un"));
        try
        {
            Check.Run($"{name} : {(locked ? "l'option manquante est reconnue" : "une fenêtre coupée, l'autre joue toujours")}", () =>
            {
                var one = Wait(system, browser.Id, "Essai un");
                Launch(Page("Essai deux")).Dispose();
                var two = Wait(system, browser.Id, "Essai deux");
                var tabs = new BrowserTabs(system.Focus);
                Until(() => tabs.Read(one)?.Count == 1 && tabs.Read(two)?.Count == 1, $"onglets sonores : {Describe(tabs, one)} / {Describe(tabs, two)} ; {Raw(one)} / {Raw(two)}");
                bool Muted(nint window) => tabs.Read(window)!.Single().Muted;

                var muter = new WindowMuter(tabs);
                muter.SetMuted(one, true);
                muter.Apply();
                if (locked)
                {
                    Check.Equal(MuteStatus.Locked, muter.StatusOf(one), "état");
                    return;
                }
                Check.Equal(MuteStatus.Muted, muter.StatusOf(one), "état");
                if (tabs.Read(one)!.Count != 1) throw new InvalidOperationException("nom inattendu : " + Raw(one));
                Check.True(Muted(one) && !Muted(two), $"un {Muted(one)}, deux {Muted(two)}");

                // Rangée hors de l'écran, comme le fait Boussole ; et la fenêtre active doit le rester.
                system.Park(one);
                system.Focus(two);
                Thread.Sleep(400);
                var before = system.Foreground;
                muter.SetMuted(one, false);
                muter.Apply();
                Thread.Sleep(300);
                Check.True(!Muted(one) && !Muted(two), "hors écran");
                Check.True(system.Foreground == before, "le navigateur est resté devant");
            });
        }
        finally
        {
            foreach (var window in system.ListWindows().Where(w => w.ProcessId == browser.Id)) system.Close(window.Handle);
            if (!browser.WaitForExit(4000)) browser.Kill(entireProcessTree: true);
            browser.Dispose();
            for (var i = 0; i < 10 && Directory.Exists(root); i++)
            {
                try
                {
                    Directory.Delete(root, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(300);
                }
            }
        }
    }

    private static string Describe(BrowserTabs tabs, nint window) => string.Join(", ", tabs.Read(window) ?? []);

    private static string Raw(nint window)
    {
        try
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(window);
            var all = root.FindAll(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(
                System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.TabItem));
            var button = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ClassNameProperty, "AlertIndicatorButton");
            var walker = System.Windows.Automation.TreeWalker.ControlViewWalker;
            return string.Join(", ", all.Cast<System.Windows.Automation.AutomationElement>().Select(t =>
                $"[{t.Current.ClassName}] {string.Concat(t.Current.Name.Select(c => c is > (char)31 and < (char)127 ? c.ToString() : $"<{(int)c:X}>"))} {t.Current.BoundingRectangle} onglet={t.FindAll(System.Windows.Automation.TreeScope.Descendants, button).Count} " +
                $"barre={walker.GetParent(t).FindAll(System.Windows.Automation.TreeScope.Descendants, button).Count} fenêtre={root.FindAll(System.Windows.Automation.TreeScope.Descendants, button).Count} " +
                $"enfants={string.Join("/", t.FindAll(System.Windows.Automation.TreeScope.Children, System.Windows.Automation.Condition.TrueCondition).Cast<System.Windows.Automation.AutomationElement>().Select(c => c.Current.ClassName))}"));
        }
        catch (Exception e)
        {
            return e.ToString();
        }
    }

    private static nint Wait(Win32WindowSystem system, int process, string title)
    {
        nint found = 0;
        Until(() => (found = system.ListWindows().FirstOrDefault(w => w.ProcessId == process && w.Title.StartsWith(title))?.Handle ?? 0) != 0,
            $"fenêtre {title} absente");
        return found;
    }

    private static void Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 100; i++)
        {
            if (condition()) return;
            Thread.Sleep(100);
        }
        throw new InvalidOperationException(what);
    }
}