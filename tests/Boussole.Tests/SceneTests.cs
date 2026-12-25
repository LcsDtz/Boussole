using System.IO;
using Boussole.Core;
using Boussole.Native;
using Boussole.Setup;
using Microsoft.Win32;

namespace Boussole.Tests;

/// <summary>Les scènes, la réouverture des applications et l'installation, sans toucher au vrai bureau.</summary>
internal static class SceneTests
{
    private const string ProfileA = "Chrome.UserData.ProfileA";
    private const string ProfileB = "Chrome.UserData.ProfileB";

    private sealed class World
    {
        public long Now = 1000;
        public FakeWindows Windows { get; } = new();
        public AppConfig Config { get; } = new();
        public Board Board { get; }
        public List<AppLaunch> Started { get; } = [];

        /// <summary>Ce que le lancement d'un programme fait apparaître.</summary>
        public Dictionary<string, Func<FakeWindows.Window?>> Apps { get; } = [];

        public LaunchQueue Queue { get; }

        public World()
        {
            Board = new Board(Windows, Config, () => Now);
            Queue = new LaunchQueue(Board, launch =>
            {
                Started.Add(launch);
                if (!Apps.TryGetValue(Key(launch), out var open)) return false;
                open();
                return true;
            }, () => Now);
        }

        public static string Key(AppLaunch launch) => $"{launch.Path}|{launch.Profile}";

        public FakeWindows.Window Open(string title, string process, string appId = "", string? profile = null, string? url = null)
        {
            var window = Windows.Open(title, process, new PixelRect(120 + 10 * Windows.All.Count, 90, 900, 600));
            window.AppId = appId;
            window.Url = url;
            window.Launch = new AppLaunch { Path = $@"C:\Apps\{process}.exe", Profile = profile };
            return window;
        }

        /// <summary>Attend, comme le minuteur de l'application.</summary>
        public void Wait(int seconds)
        {
            for (var i = 0; i < seconds * 2; i++)
            {
                Now += 500;
                Queue.Tick();
            }
        }
    }

    private static readonly RelativeRect LeftHalf = new(0, 0, 0.5, 1);
    private static readonly RelativeRect RightHalf = new(0.5, 0, 0.5, 1);

    public static void Run()
    {
        Console.WriteLine("Scènes et réouverture");

        Check.Run("une scène rend à chaque fenêtre son écran et sa place", () =>
        {
            var world = new World();
            var (obs, music) = (world.Open("OBS", "obs64"), world.Open("Musique", "spotify"));
            var first = world.Board.Add(world.Windows.Info(obs), Zone.Center);
            var second = world.Board.Add(world.Windows.Info(music), Zone.Center);
            world.Board.Move(first, Zone.Center, LeftHalf);
            world.Board.Move(second, Zone.Center, RightHalf);
            world.Board.SaveScene(0, "Stream");

            world.Board.Move(world.Board.EntryFor(obs.Handle)!, Zone.Up, new RelativeRect(0, 0, 1, 1));
            world.Board.Move(world.Board.EntryFor(music.Handle)!, Zone.Center, new RelativeRect(0, 0, 1, 1));
            world.Board.SaveScene(1, "Musique");

            var missing = world.Board.LoadScene(0);
            Check.Equal(0, missing.Count, "manquantes");
            Check.Equal(LeftHalf.ToPixels(world.Windows.WorkArea), obs.Bounds, "OBS");
            Check.Equal(RightHalf.ToPixels(world.Windows.WorkArea), music.Bounds, "musique");
            Check.Equal(0, world.Config.ActiveScene, "scène active");

            world.Board.LoadScene(1);
            Check.True(!world.Windows.IsShowing(obs.Handle), "OBS aurait dû être rangé sur l'écran du haut");
            Check.Equal(new PixelRect(0, 0, 2000, 1000), music.Bounds, "musique en grand");
        });

        Check.Run("les fenêtres absentes de la scène sont réduites et retrouvent leur place d'origine", () =>
        {
            var world = new World();
            var (obs, notes) = (world.Open("OBS", "obs64"), world.Open("Notes", "notepad"));
            var home = notes.Bounds;
            world.Board.Add(world.Windows.Info(obs), Zone.Center);
            world.Board.SaveScene(0, "Seul");
            world.Board.Add(world.Windows.Info(notes), Zone.Right);

            world.Board.LoadScene(0);
            Check.True(notes.Minimized, "pas réduite");
            Check.Equal(home, notes.Bounds, "place rendue");
            Check.Equal(1, world.Config.Windows.Count, "cases");
        });

        Check.Run("après plusieurs scènes, tout remettre comme avant retrouve les places d'origine", () =>
        {
            var world = new World();
            var obs = world.Open("OBS", "obs64");
            var home = obs.Bounds;
            var entry = world.Board.Add(world.Windows.Info(obs), Zone.Center);
            world.Board.Move(entry, Zone.Center, LeftHalf);
            world.Board.SaveScene(0, "Un");
            world.Board.Move(world.Board.EntryFor(obs.Handle)!, Zone.Down, RightHalf);
            world.Board.SaveScene(1, "Deux");
            world.Board.LoadScene(0);
            world.Board.LoadScene(1);
            world.Board.Clear();
            Check.Equal(home, obs.Bounds, "place");
        });

        Check.Run("chaque scène garde son verrou et ses côtés désactivés", () =>
        {
            var world = new World();
            var obs = world.Open("OBS", "obs64");
            world.Board.Add(world.Windows.Info(obs), Zone.Center);
            world.Board.SetLock(true);
            world.Board.SetSide(Zone.Left, false);
            world.Board.SaveScene(0, "Verrouillée");
            world.Board.SetLock(false);
            world.Board.SetSide(Zone.Left, true);
            world.Board.SetSide(Zone.Up, false);
            world.Board.SaveScene(1, "Libre");

            world.Board.LoadScene(0);
            Check.True(world.Config.LockCenter && !world.Config.IsOpen(Zone.Left) && world.Config.IsOpen(Zone.Up), "scène 1");
            world.Board.LoadScene(1);
            Check.True(!world.Config.LockCenter && world.Config.IsOpen(Zone.Left) && !world.Config.IsOpen(Zone.Up), "scène 2");
        });

        Check.Run("un onglet différent ne fait pas perdre sa fenêtre à la scène", () =>
        {
            var world = new World();
            var chrome = world.Open("Twitch - Google Chrome", "chrome", ProfileA);
            world.Board.Add(world.Windows.Info(chrome), Zone.Left);
            world.Board.SaveScene(0, "Stream");
            chrome.Title = "Recette de crêpes - Google Chrome";
            Check.Equal(0, world.Board.LoadScene(0).Count, "manquantes");
            Check.True(world.Board.EntryFor(chrome.Handle) is { Zone: Zone.Left }, "pas reprise");
        });

        Check.Run("une application fermée est rouverte à sa place sans que la vue bouge", () =>
        {
            var world = new World();
            var (obs, music) = (world.Open("OBS", "obs64"), world.Open("Titre du morceau", "spotify"));
            world.Board.Add(world.Windows.Info(obs), Zone.Center);
            var entry = world.Board.Add(world.Windows.Info(music), Zone.Right);
            world.Board.Move(entry, Zone.Right, LeftHalf);
            world.Board.SaveScene(0, "Stream");
            world.Windows.Remove(music);
            world.Board.Refresh();

            var missing = world.Board.LoadScene(0);
            Check.Equal(1, missing.Count, "manquantes");
            FakeWindows.Window? reopened = null;
            world.Apps[World.Key(missing[0].Launch!)] = () =>
            {
                reopened = world.Open("Spotify Premium", "spotify");
                world.Windows.Foreground = reopened.Handle;
                return reopened;
            };
            world.Queue.Start(missing);
            world.Wait(10);

            Check.True(!world.Queue.Busy && world.Queue.Failed.Count == 0, "attente non terminée");
            Check.True(world.Board.EntryFor(reopened!.Handle) is { Zone: Zone.Right }, "pas rattachée");
            Check.Equal(0.0, world.Board.Camera.X, "la vue a bougé");
            Check.True(!world.Windows.IsShowing(reopened.Handle), "elle devrait attendre sur l'écran de droite");
            Check.True(world.Windows.Foreground != reopened.Handle, "le clavier est resté dans une fenêtre rangée");
        });

        Check.Run("un écran de démarrage, caché ensuite, ne prend pas la case de la vraie fenêtre", () =>
        {
            var world = new World();
            var discord = world.Open("Discord", "discord");
            world.Board.Add(world.Windows.Info(discord), Zone.Center);
            world.Board.SaveScene(0, "Jeu");
            world.Windows.Remove(discord);

            var missing = world.Board.LoadScene(0);
            FakeWindows.Window? splash = null;
            world.Apps[World.Key(missing[0].Launch!)] = () => splash = world.Open("Mise à jour", "discord");
            world.Queue.Start(missing);
            world.Wait(2);
            splash!.Visible = false;
            var real = world.Open("Discord", "discord");
            world.Wait(10);
            Check.True(world.Board.EntryFor(real.Handle) is not null, "la vraie fenêtre n'a pas sa case");
        });

        Check.Run("deux fenêtres d'un même programme s'ouvrent l'une après l'autre", () =>
        {
            var world = new World();
            var (one, two) = (world.Open("Projet Alpha", "code"), world.Open("Projet Bêta", "code"));
            world.Board.Add(world.Windows.Info(one), Zone.Left);
            world.Board.Add(world.Windows.Info(two), Zone.Right);
            world.Board.SaveScene(0, "Code");
            world.Windows.Remove(one);
            world.Windows.Remove(two);

            var missing = world.Board.LoadScene(0);
            var opened = new List<FakeWindows.Window>();
            world.Apps[World.Key(missing[0].Launch!)] = () =>
            {
                var window = world.Open("Accueil", "code");
                opened.Add(window);
                return window;
            };
            world.Queue.Start(missing);
            Check.Equal(1, world.Started.Count, "lancées d'emblée");
            world.Wait(20);
            Check.Equal(2, world.Started.Count, "lancées au total");
            Check.True(opened.All(w => world.Board.EntryFor(w.Handle) is not null), "une fenêtre sans case");
        });

        Check.Run("une application qui ne s'ouvre pas est signalée", () =>
        {
            var world = new World();
            var (a, b) = (world.Open("A", "alpha"), world.Open("B", "beta"));
            world.Board.Add(world.Windows.Info(a), Zone.Center);
            world.Board.Add(world.Windows.Info(b), Zone.Up);
            world.Board.SaveScene(0, "Deux");
            world.Windows.Remove(a);
            world.Windows.Remove(b);

            var missing = world.Board.LoadScene(0);
            // Alpha démarre sans jamais montrer de fenêtre ; Bêta ne démarre pas.
            world.Apps[World.Key(missing.First(e => e.ProcessName == "alpha").Launch!)] = () => null;
            world.Queue.Start(missing);
            world.Wait(60);
            Check.True(!world.Queue.Busy, "toujours en attente");
            Check.Equal(2, world.Queue.Failed.Count, "échecs");
        });

        // ----- Profils de navigateur -----

        Check.Run("deux profils au même titre gardent chacun leur case", () =>
        {
            var world = new World();
            var a = world.Open("Gmail - Google Chrome", "chrome", ProfileA, "Profile A", "https://mail.google.com/a");
            var b = world.Open("Gmail - Google Chrome", "chrome", ProfileB, "Profile B", "https://mail.google.com/b");
            var first = world.Board.Add(world.Windows.Info(a), Zone.Left);
            var second = world.Board.Add(world.Windows.Info(b), Zone.Right);
            world.Board.SaveScene(0, "Mails");
            world.Windows.Remove(b);
            world.Board.Refresh();

            var missing = world.Board.LoadScene(0);
            Check.True(world.Board.EntryFor(a.Handle) is { Zone: Zone.Left }, "le profil A a changé de case");
            Check.Equal(1, missing.Count, "manquantes");
            Check.Equal("Profile B", missing[0].Launch!.Profile, "profil à rouvrir");
            Check.Equal("https://mail.google.com/b", missing[0].Launch!.Url, "page à rouvrir");

            FakeWindows.Window? reopened = null;
            world.Apps[World.Key(missing[0].Launch!)] = () =>
                reopened = world.Open("Gmail - Google Chrome", "chrome", ProfileB, "Profile B");
            world.Queue.Start(missing);
            world.Wait(10);
            Check.True(world.Board.EntryFor(reopened!.Handle) is { Zone: Zone.Right }, "pas à droite");
        });

        Check.Run("la fenêtre d'un autre profil ne remplit pas la case", () =>
        {
            var world = new World();
            var a = world.Open("Gmail - Google Chrome", "chrome", ProfileA, "Profile A");
            world.Board.Add(world.Windows.Info(a), Zone.Center);
            world.Board.SaveScene(0, "Travail");
            world.Windows.Remove(a);
            world.Board.Refresh();
            var other = world.Open("Gmail - Google Chrome", "chrome", ProfileB, "Profile B");
            Check.Equal(1, world.Board.LoadScene(0).Count, "manquantes");
            Check.True(world.Board.EntryFor(other.Handle) is null, "le profil B a pris la case du profil A");
        });

        Check.Run("le profil se déduit de l'identifiant de la fenêtre", () =>
        {
            string[] profiles = ["Default", "Profile 1", "Profile 12"];
            const string Data = @"C:\Users\x\AppData\Local\Google\Chrome\User Data";
            Check.Equal("Profile 1", Browsers.ProfileFromAppId("Chrome.UserData.Profile1", Data, profiles), "profil 1");
            Check.Equal("Profile 12", Browsers.ProfileFromAppId("Chrome.UserData.Profile12", Data, profiles), "profil 12");
            Check.Equal("Default", Browsers.ProfileFromAppId("Chrome", Data, profiles), "par défaut");
            Check.Equal(null, Browsers.ProfileFromAppId("", Data, profiles), "sans identifiant");
        });

        Check.Run("l'adresse affichée redevient une vraie page, ou rien", () =>
        {
            Check.Equal("https://twitch.tv/flux", Browsers.Address("twitch.tv/flux"), "sans https");
            Check.Equal("http://localhost:3000/", Browsers.Address("localhost:3000"), "local");
            Check.Equal("file:///C:/notes/page.html", Browsers.Address("C:/notes/page.html"), "fichier");
            Check.Equal(null, Browsers.Address("recette de crêpes"), "recherche en cours");
            Check.Equal(null, Browsers.Address("chrome://settings"), "page interne");
            Check.Equal(null, Browsers.Address("javascript://alert"), "script");
            Check.Equal(null, Browsers.Address(""), "vide");
        });

        Check.Run("la commande de réouverture vise le bon profil et la bonne page", () =>
        {
            var chrome = new AppLaunch { Path = @"C:\Chrome\chrome.exe", Profile = "Profile 1", Url = "https://exemple.fr/a b" };
            var command = LaunchCommand.For(chrome, _ => true)!.Value;
            Check.Equal("--profile-directory=Profile 1|--new-window|https://exemple.fr/a%20b", string.Join("|", command.Arguments), "Chrome");

            var discord = new AppLaunch { Path = @"C:\Local\Discord\app-1.0.9\Discord.exe" };
            var squirrel = LaunchCommand.For(discord, _ => true)!.Value;
            Check.Equal(@"C:\Local\Discord\Update.exe", squirrel.File, "Discord");

            var store = LaunchCommand.For(new AppLaunch { PackageId = "Famille.Appli_abc!App" }, _ => true)!.Value;
            Check.Equal(@"shell:AppsFolder\Famille.Appli_abc!App", store.Arguments[0], "Store");

            Check.True(LaunchCommand.For(new AppLaunch { Path = @"C:\x\script.bat" }, _ => true) is null, "script refusé");
            Check.True(LaunchCommand.For(new AppLaunch { Path = @"C:\x\parti.exe" }, _ => false) is null, "programme disparu");
            Check.True(LaunchCommand.For(new AppLaunch { PackageId = "a b" }, _ => true) is null, "identifiant douteux");
            var hostile = new AppLaunch { Path = @"C:\Chrome\chrome.exe", Url = "--renderer-cmd-prefix=calc" };
            Check.Equal(0, LaunchCommand.For(hostile, _ => true)!.Value.Arguments.Count, "adresse piégée");
        });

        Check.Run("les arguments restent entiers quand ils passent par une ligne de commande", () =>
        {
            string[] arguments = ["--profile-directory=Profile 1", "simple", @"C:\Dossier avec espace\", "a\"b"];
            var line = "x.exe " + AppLauncher.Quote(arguments);
            Check.Equal(string.Join("¦", arguments), string.Join("¦", AppIdentity.Split(line).Skip(1)), line);
        });

        // ----- Réglages et installation -----

        Check.Run("scènes, apparence et profils sont relus à l'identique", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"boussole-scene-{Guid.NewGuid():N}.json");
            try
            {
                var world = new World();
                var a = world.Open("Gmail - Google Chrome", "chrome", ProfileA, "Profile A", "https://mail.google.com/a");
                world.Board.Add(world.Windows.Info(a), Zone.Left);
                world.Board.SaveScene(3, "Travail");
                world.Config.Appearance = Appearance.Dark;
                world.Config.Welcomed = true;
                ConfigStore.Save(path, world.Config);

                var read = ConfigStore.Load(path);
                Check.Equal(AppConfig.SceneCount, read.Scenes.Count, "emplacements");
                Check.Equal("Travail", read.Scenes[3]!.Name, "nom");
                Check.Equal("Profile A", read.Scenes[3]!.Windows[0].Launch!.Profile, "profil");
                Check.Equal(ProfileA, read.Scenes[3]!.Windows[0].AppId, "identifiant");
                Check.Equal(3, read.ActiveScene, "active");
                Check.Equal(Appearance.Dark, read.Appearance, "apparence");
                Check.True(read.Welcomed, "présentation");

                File.WriteAllText(path, "{\"Windows\":[]}");
                Check.Equal(AppConfig.SceneCount, ConfigStore.Load(path).Scenes.Count, "ancien fichier");
            }
            finally
            {
                File.Delete(path);
            }
        });

        Check.Run("l'installation pose le programme, les raccourcis et l'entrée de désinstallation, puis les retire", () =>
        {
            var id = Guid.NewGuid().ToString("N");
            var root = Path.Combine(Path.GetTempPath(), $"boussole-installation-{id}");
            var places = new InstallPlaces(Path.Combine(root, "Programme"), Path.Combine(root, "Menu"),
                Path.Combine(root, "Bureau"), $@"Software\Boussole.Tests\{id}");
            try
            {
                Directory.CreateDirectory(places.Desktop);
                Installer.Install(places, Environment.ProcessPath!, desktop: true, startWithWindows: true, "1.0.0");
                Check.True(File.Exists(places.Program), "programme");
                Check.True(File.Exists(places.MenuShortcut) && File.Exists(places.DesktopShortcut), "raccourcis");
                using (var run = Registry.CurrentUser.OpenSubKey(places.RunKey))
                    Check.Equal($"\"{places.Program}\" --minimized", run?.GetValue("Boussole") as string, "démarrage");
                using (var entry = Registry.CurrentUser.OpenSubKey(places.UninstallKey))
                    Check.Equal($"\"{places.Program}\" --uninstall", entry?.GetValue("UninstallString") as string, "désinstallation");

                Installer.Install(places, Environment.ProcessPath!, desktop: false, startWithWindows: false, "1.0.1");
                using (var run = Registry.CurrentUser.OpenSubKey(places.RunKey))
                    Check.True(run?.GetValue("Boussole") is null, "démarrage encore inscrit");

                Installer.Unregister(places);
                Check.True(!File.Exists(places.MenuShortcut) && !File.Exists(places.DesktopShortcut), "raccourcis restés");
                using (var entry = Registry.CurrentUser.OpenSubKey(places.UninstallKey))
                    Check.True(entry is null, "entrée restée");
                Installer.RemoveProgramAfterExit(places);
                for (var i = 0; i < 60 && File.Exists(places.Program); i++) Thread.Sleep(100);
                Check.True(!File.Exists(places.Program), "programme resté");
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree($@"Software\Boussole.Tests", throwOnMissingSubKey: false);
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        });
    }
}
