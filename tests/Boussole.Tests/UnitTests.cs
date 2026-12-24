using System.IO;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.Tests;

internal static class UnitTests
{
    private sealed class Clock
    {
        public long Now = 1000;
    }

    private static (FakeWindows Windows, Board Board, Clock Clock) NewBoard()
    {
        var windows = new FakeWindows();
        var clock = new Clock();
        return (windows, new Board(windows, new AppConfig(), () => clock.Now), clock);
    }

    public static void Run()
    {
        Console.WriteLine("Logique");

        Check.Run("on se déplace le long de la croix", () =>
        {
            Check.Equal(Zone.Left, ZoneMap.Move(Zone.Center, Direction.Left), "centre vers gauche");
            Check.Equal(Zone.Center, ZoneMap.Move(Zone.Left, Direction.Right), "retour");
            Check.Equal(Zone.Left, ZoneMap.Move(Zone.Left, Direction.Left), "bord du plan");
            Check.Equal(Zone.Up, ZoneMap.Move(Zone.Up, Direction.Left), "pas de diagonale");
        });

        Check.Run("les trois cases de la maquette se touchent sans se chevaucher", () =>
        {
            var area = new PixelRect(0, 0, 2560, 1392);
            var top = Slots.Rect(Slot.TopLeft).ToPixels(area);
            var bottom = Slots.Rect(Slot.BottomLeft).ToPixels(area);
            var right = Slots.Rect(Slot.BigRight).ToPixels(area);
            Check.Equal(top.Bottom, bottom.Y, "haut / bas");
            Check.Equal(top.Right, right.X, "gauche / droite");
            Check.Equal(area.Bottom, bottom.Bottom, "bas de l'écran");
            Check.Equal(area.Right, right.Right, "bord droit");
        });

        Check.Run("les fenêtres de navigateur sont retrouvées d'après leur titre", () =>
        {
            var twitch = new WindowEntry { ProcessName = "chrome", Title = "Streamer A - Twitch - Google Chrome" };
            var google = new WindowEntry { ProcessName = "chrome", Title = "chats - Recherche Google - Google Chrome" };
            WindowInfo[] open =
            [
                new(1, "météo - Recherche Google - Google Chrome", "chrome", "", 1),
                new(2, "Streamer B - Twitch - Google Chrome", "chrome", "", 1),
            ];
            var matches = WindowMatcher.Match([twitch, google], open).ToDictionary(m => m.Entry.Id, m => m.Window.Handle);
            Check.Equal((nint)2, matches[twitch.Id], "Twitch");
            Check.Equal((nint)1, matches[google.Id], "Google");
        });

        Check.Run("une fenêtre de navigateur sans rapport n'est pas accaparée", () =>
        {
            var twitch = new WindowEntry { ProcessName = "chrome", Title = "Twitch - Google Chrome" };
            var open = new[] { new WindowInfo(1, "Ma banque - Google Chrome", "chrome", "", 1) };
            Check.Equal(0, WindowMatcher.Match([twitch], open).Count, "correspondances");
        });

        Check.Run("Spotify est retrouvé même si son titre a changé", () =>
        {
            var spotify = new WindowEntry { ProcessName = "Spotify", Title = "Artiste - Chanson" };
            var open = new[] { new WindowInfo(1, "Spotify Premium", "Spotify", "", 1) };
            Check.Equal(1, WindowMatcher.Match([spotify], open).Count, "correspondances");
        });

        Check.Run("au centre, les trois fenêtres prennent les cases de la maquette", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = board.Add(w.Info(w.Open("OBS", "obs64")), Zone.Center);
            var spotify = board.Add(w.Info(w.Open("Spotify", "Spotify")), Zone.Center);
            var claude = board.Add(w.Info(w.Open("Claude", "claude")), Zone.Center);
            Check.Equal(Slot.BigRight, obs.Slot, "OBS");
            Check.Equal(Slot.TopLeft, spotify.Slot, "Spotify");
            Check.Equal(Slot.BottomLeft, claude.Slot, "Claude");
            Check.Equal(new PixelRect(600, 0, 1400, 1000), w.All[board.HandleOf(obs)].Bounds, "position d'OBS");
        });

        Check.Run("seule la zone affichée est à l'écran", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var discord = w.Open("Discord", "Discord");
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            Check.True(w.IsOnScreen(obs.Bounds), "OBS visible");
            Check.True(!w.IsOnScreen(discord.Bounds), "Discord rangé");
            Check.True(board.Move(Direction.Down), "déplacement");
            Check.True(!w.IsOnScreen(obs.Bounds), "OBS rangé");
            Check.True(w.IsOnScreen(discord.Bounds), "Discord visible");
            Check.Equal(discord.Handle, w.Foreground, "clavier");
        });

        Check.Run("une zone vide ne laisse pas le clavier à une fenêtre invisible", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            board.Add(w.Info(obs), Zone.Center);
            board.GoTo(Zone.Center);
            board.Move(Direction.Up);
            Check.Equal((nint)0, w.Foreground, "clavier");
        });

        Check.Run("un déplacement à la main est retenu", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad");
            var entry = board.Add(w.Info(notes), Zone.Center);
            var chosen = new PixelRect(200, 150, 640, 480);
            notes.Bounds = chosen;
            board.Move(Direction.Up);
            board.Move(Direction.Down);
            Check.Equal(chosen, notes.Bounds, "position");
            Check.Equal(Slot.Custom, entry.Slot, "case");
        });

        Check.Run("une position hors écran n'est jamais enregistrée", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad");
            var entry = board.Add(w.Info(notes), Zone.Center);
            var before = entry.Rect;
            notes.Bounds = notes.Bounds with { Y = 5000 };
            board.Capture();
            Check.Equal(before, entry.Rect, "case");
        });

        Check.Run("cliquer sur une fenêtre rangée mène à sa zone", () =>
        {
            var (w, board, clock) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var discord = w.Open("Discord", "Discord");
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            board.HandleActivated(obs.Handle);
            board.HandleActivated(discord.Handle);
            Check.Equal(Zone.Down, board.Current, "zone");
            // Les échos de notre propre navigation sont ignorés.
            board.HandleActivated(obs.Handle);
            Check.Equal(Zone.Down, board.Current, "pendant le silence");
            clock.Now += 1000;
            board.HandleActivated(obs.Handle);
            Check.Equal(Zone.Center, board.Current, "après le silence");
        });

        Check.Run("réduire une fenêtre ne fait pas changer de zone", () =>
        {
            var (w, board, clock) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var discord = w.Open("Discord", "Discord");
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            board.HandleActivated(obs.Handle);
            clock.Now += 1000;
            obs.Minimized = true;
            board.HandleActivated(discord.Handle); // choix de Windows, pas de l'utilisateur
            Check.Equal(Zone.Center, board.Current, "zone");
        });

        Check.Run("une application fermée puis relancée retrouve sa zone", () =>
        {
            var (w, board, _) = NewBoard();
            var discord = w.Open("Discord", "Discord");
            var entry = board.Add(w.Info(discord), Zone.Down);
            w.All.Remove(discord.Handle);
            board.Refresh();
            Check.Equal((nint)0, board.HandleOf(entry), "oubliée");
            var again = w.Open("Discord", "Discord");
            board.Refresh();
            Check.Equal(again.Handle, board.HandleOf(entry), "rattachée");
            Check.True(!w.IsOnScreen(again.Bounds), "rangée dans sa zone");
        });

        Check.Run("fermer depuis la carte affiche d'abord la fenêtre", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad");
            var entry = board.Add(w.Info(notes), Zone.Up);
            board.Close(entry);
            Check.True(w.Log.Contains("fermer Notes à l'écran=True"), string.Join(", ", w.Log));
        });

        Check.Run("en quittant, chaque fenêtre retrouve sa place", () =>
        {
            var (w, board, _) = NewBoard();
            var first = new PixelRect(50, 60, 700, 500);
            var second = new PixelRect(900, 200, 640, 480);
            var obs = w.Open("OBS", "obs64", first);
            var discord = w.Open("Discord", "Discord", second);
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            board.RestoreAll();
            Check.Equal(first, obs.Bounds, "OBS");
            Check.Equal(second, discord.Bounds, "Discord");
        });

        Check.Run("une fenêtre administrateur est signalée", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            obs.Refuses = true;
            var entry = board.Add(w.Info(obs), Zone.Center);
            Check.True(board.IsBlocked(entry), "bloquée");
        });

        Check.Run("la souris contre un bord ne déclenche qu'une fois, après le délai", () =>
        {
            var screen = new PixelRect(0, 0, 2560, 1440);
            var edges = new EdgeDetector();
            Check.Equal(null, edges.Update(0, 700, screen, false, 0, 400), "trop tôt");
            Check.Equal(Direction.Left, edges.Update(0, 700, screen, false, 450, 400), "après le délai");
            Check.Equal(null, edges.Update(0, 700, screen, false, 2000, 400), "pas deux fois");
            edges.Update(500, 700, screen, false, 2100, 400);
            edges.Update(2559, 700, screen, false, 2200, 400);
            Check.Equal(Direction.Right, edges.Update(2559, 700, screen, false, 2700, 400), "autre bord");
        });

        Check.Run("les coins et le glisser-déposer ne déclenchent rien", () =>
        {
            var screen = new PixelRect(0, 0, 2560, 1440);
            var edges = new EdgeDetector();
            edges.Update(2559, 0, screen, false, 0, 400);
            Check.Equal(null, edges.Update(2559, 0, screen, false, 900, 400), "coin");
            edges.Update(0, 700, screen, true, 1000, 400);
            Check.Equal(null, edges.Update(0, 700, screen, true, 1900, 400), "bouton enfoncé");
        });

        Check.Run("les réglages sont relus à l'identique", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"boussole-{Guid.NewGuid():N}.json");
            try
            {
                var config = new AppConfig { Modifiers = HotkeyModifiers.CtrlWinAlt, EdgeNavigation = true, ScreenName = "ecran" };
                config.Windows.Add(new WindowEntry
                {
                    Zone = Zone.Left, Slot = Slot.Custom, Rect = new RelativeRect(0.1, 0.2, 0.3, 0.4),
                    ProcessName = "chrome", Title = "Twitch", OriginalRect = new PixelRect(1, 2, 3, 4),
                });
                ConfigStore.Save(path, config);
                var read = ConfigStore.Load(path);
                Check.Equal(HotkeyModifiers.CtrlWinAlt, read.Modifiers, "raccourcis");
                Check.Equal(config.Windows[0].Id, read.Windows[0].Id, "identifiant");
                Check.Equal(config.Windows[0].Rect, read.Windows[0].Rect, "case");
                Check.Equal(config.Windows[0].OriginalRect, read.Windows[0].OriginalRect, "origine");
                Check.Equal(Zone.Left, read.Windows[0].Zone, "zone");
            }
            finally
            {
                File.Delete(path);
            }
        });

        Check.Run("le son d'un processus enfant est rattaché à son application", () =>
        {
            var tree = new ProcessTree(new Dictionary<int, (int, string)>
            {
                [1] = (0, "explorer"), [2] = (1, "Discord"), [3] = (2, "Discord"), [4] = (3, "Discord"), [5] = (1, "chrome"),
            });
            Check.Equal(2, tree.RootOf(4), "Discord");
            Check.Equal(5, tree.RootOf(5), "pas au-delà de l'explorateur");
            Check.Equal("4", string.Join(",", AudioMixer.Matching(tree, 2, [4, 5])), "sessions de Discord");
        });

        Check.Run("deux instances lancées séparément ne partagent pas leur volume", () =>
        {
            var tree = new ProcessTree(new Dictionary<int, (int, string)>
            {
                [1] = (0, "explorer"), [2] = (1, "jeu"), [3] = (1, "jeu"),
            });
            Check.Equal(0, AudioMixer.Matching(tree, 2, [3]).Count, "sessions");
        });
    }
}
