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

    private sealed class Closer
    {
        private readonly Clock _clock = new();
        public FakeWindows Windows { get; } = new();
        public Board Board { get; }
        public CloseQueue Queue { get; }
        public bool Answer { get; set; } = true;
        public int Questions { get; private set; }

        public Closer()
        {
            Board = new Board(Windows, new AppConfig(), () => _clock.Now);
            Queue = new CloseQueue(Board, Windows, _ =>
            {
                Questions++;
                return Answer;
            }, () => _clock.Now);
            Queue.StillOpen += Board.Reveal;
        }

        public FakeWindows.Window Open(FakeWindows.OnClose whenClosed)
        {
            var window = Windows.Open("Salon", "discord");
            window.WhenClosed = whenClosed;
            return window;
        }

        public void Wait(int seconds)
        {
            for (var i = 0; i < seconds * 4; i++)
            {
                _clock.Now += 250;
                Queue.Tick();
            }
        }
    }

    private static (FakeWindows Windows, Board Board, Clock Clock) NewBoard()
    {
        var windows = new FakeWindows();
        var clock = new Clock();
        return (windows, new Board(windows, new AppConfig(), () => clock.Now), clock);
    }

    /// <summary>Laisse la vue finir son mouvement, image par image.</summary>
    private static void Finish(Board board)
    {
        for (var i = 0; i < 300 && board.Advance(0.016); i++) { }
    }

    private static void Tap(Board board, Direction direction)
    {
        board.Press(direction);
        board.Release();
        Finish(board);
    }

    private static void Run(Camera camera, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 0.01) camera.Advance(0.01);
    }

    // Une fenêtre au milieu et une sur un autre écran, au même endroit de leur écran.
    private static (WindowEntry, WindowEntry, FakeWindows.Window, FakeWindows.Window) Pair(FakeWindows w, Board board, Zone zone)
    {
        var obs = w.Open("OBS", "obs64");
        var google = w.Open("Google", "chrome");
        var first = board.Add(w.Info(obs), Zone.Center);
        var second = board.Add(w.Info(google), zone);
        board.Move(first, Zone.Center, new RelativeRect(0, 0, 0.6, 1));
        board.Move(second, zone, new RelativeRect(0, 0, 0.6, 1));
        return (first, second, obs, google);
    }

    private static void Near(double expected, double actual, string what) =>
        Check.True(Math.Abs(expected - actual) < 0.02, $"{what} : attendu {expected}, obtenu {actual}");

    public static void Run()
    {
        Console.WriteLine("Logique");

        // ----- La vue -----

        Check.Run("un appui bref avance d'un demi-écran, deux d'un écran, jamais au-delà", () =>
        {
            var camera = new Camera();
            camera.Press(Direction.Right, 0.5);
            camera.Release();
            Run(camera, 2);
            Near(0.5, camera.X, "premier appui");
            camera.Press(Direction.Right, 0.5);
            camera.Release();
            Run(camera, 2);
            Near(1, camera.X, "deuxième appui");
            camera.Press(Direction.Right, 0.5);
            camera.Release();
            Run(camera, 2);
            Near(1, camera.X, "bord du plan");
        });

        Check.Run("deux appuis rapprochés s'additionnent", () =>
        {
            var camera = new Camera();
            camera.Press(Direction.Left, 0.5);
            camera.Release();
            Run(camera, 0.05);
            camera.Press(Direction.Left, 0.5);
            camera.Release();
            Run(camera, 2);
            Near(-1, camera.X, "position");
        });

        Check.Run("maintenir fait défiler progressivement et s'arrêter où l'on relâche", () =>
        {
            var camera = new Camera();
            camera.Press(Direction.Right, 0.5);
            var positions = new List<double>();
            for (var i = 0; i < 40; i++)
            {
                camera.Advance(0.01);
                positions.Add(camera.X);
            }
            Check.True(positions.Zip(positions.Skip(1)).All(p => p.Second >= p.First && p.Second - p.First < 0.02), "à-coups");
            camera.Release();
            var released = camera.X;
            Run(camera, 2);
            Near(released, camera.X, "arrêt");
            Check.True(camera.X is > 0.3 and < 0.6, $"à cheval sur deux écrans : {camera.X}");
        });

        Check.Run("relâcher tout près d'un écran cale dessus", () =>
        {
            var camera = new Camera();
            camera.Press(Direction.Down, 0.5);
            Run(camera, 0.88);
            camera.Release();
            Run(camera, 2);
            Check.Equal(1.0, camera.Y, "position");
        });

        Check.Run("la vue reste sur la croix : pas de diagonale", () =>
        {
            var camera = new Camera();
            camera.JumpTo(Zone.Right);
            camera.Press(Direction.Up, 0.5);
            camera.Release();
            Run(camera, 2);
            Near(0, camera.X, "retour sur la colonne du milieu");
            Near(-0.5, camera.Y, "montée");

            camera.JumpTo(Zone.Down);
            camera.Press(Direction.Left, 0.5);
            var diagonal = false;
            for (var i = 0; i < 120; i++)
            {
                camera.Advance(0.01);
                diagonal |= Math.Abs(camera.X) > 0.001 && Math.Abs(camera.Y) > 0.001;
            }
            Check.True(!diagonal, "diagonale");
            Check.True(camera.X < -0.3 && camera.Y == 0, $"({camera.X}, {camera.Y})");
        });

        // ----- La carte -----

        Check.Run("le glissement aimante aux moitiés et aux voisines, sans sortir de l'écran", () =>
        {
            var half = Editing.Place(new RelativeRect(0.49, 0.01, 0.5, 0.5), []);
            Check.Equal(new RelativeRect(0.5, 0, 0.5, 0.5), half, "moitié droite");
            var outside = Editing.Place(new RelativeRect(0.9, -0.4, 0.3, 0.3), []);
            Check.Equal(new RelativeRect(0.7, 0, 0.3, 0.3), outside, "dans l'écran");
            var beside = Editing.Place(new RelativeRect(0.41, 0.4, 0.2, 0.2), [new RelativeRect(0.1, 0.1, 0.3, 0.3)]);
            Near(0.4, beside.X, "collée à la voisine");
        });

        Check.Run("tirer un bord ne bouge que ce bord, avec une taille minimale", () =>
        {
            var start = new RelativeRect(0.2, 0.2, 0.4, 0.4);
            var wider = Editing.Resize(start, Grip.Right, 0.155, 0.3, []);
            Near(0.2, wider.X, "gauche");
            Near(0.55, wider.Width, "largeur");
            Near(0.4, wider.Height, "hauteur inchangée");
            var narrow = Editing.Resize(start, Grip.Left, 0.9, 0, []);
            Near(Editing.MinSize, narrow.Width, "minimum");
            Near(0.6, narrow.X + narrow.Width, "droite fixe");
            var corner = Editing.Resize(start, Grip.Right | Grip.Bottom, 5, 5, []);
            Near(0.8, corner.Width, "jusqu'au bord");
            Near(0.8, corner.Height, "jusqu'au bas");
        });

        Check.Run("une nouvelle fenêtre évite celles déjà là", () =>
        {
            var taken = new RelativeRect(0, 0, 0.5, 1);
            var spot = Editing.FindSpot(0.4, 0.5, [taken]);
            Check.True(spot.X >= 0.5, $"recouvre la voisine : {spot}");
        });

        // ----- Le plan -----

        Check.Run("une fenêtre ajoutée n'est pas mise en plein écran", () =>
        {
            var (w, board, _) = NewBoard();
            var spotify = w.Open("Spotify", "Spotify", new PixelRect(100, 100, 800, 600));
            var huge = w.Open("OBS", "obs64", new PixelRect(0, 0, 2000, 1000));
            var entry = board.Add(w.Info(spotify), Zone.Center);
            Check.Equal(800, spotify.Bounds.Width, "largeur gardée");
            Check.Equal(600, spotify.Bounds.Height, "hauteur gardée");
            var other = board.Add(w.Info(huge), Zone.Center);
            Check.True(other.Area.Width <= 0.6 && other.Area.Height <= 0.8, $"trop grande : {other.Area}");
            Check.True(entry.Area != other.Area, "superposées");
        });

        Check.Run("aller à droite fait entrer l'écran de droite en sortant le contenu de gauche", () =>
        {
            var (w, board, _) = NewBoard();
            var left = w.Open("Spotify", "Spotify");
            var right = w.Open("Google", "chrome");
            var first = board.Add(w.Info(left), Zone.Center);
            var second = board.Add(w.Info(right), Zone.Right);
            board.Move(first, Zone.Center, new RelativeRect(0, 0, 0.6, 1));
            board.Move(second, Zone.Right, new RelativeRect(0, 0, 0.6, 1));
            Check.True(!w.IsShowing(right.Handle), "la droite est rangée au départ");

            board.Press(Direction.Right);
            var seen = new List<int>();
            for (var i = 0; i < 12; i++)
            {
                board.Advance(0.016);
                seen.Add(left.Bounds.X);
            }
            board.Release();
            Finish(board);

            Check.True(seen.Distinct().Count() > 5, "pas de positions intermédiaires");
            Check.Equal(new PixelRect(-1000, 0, 1200, 1000), left.Bounds, "la gauche sort à moitié");
            Check.Equal(new PixelRect(1000, 0, 1200, 1000), right.Bounds, "la droite entre à moitié");

            Tap(board, Direction.Right);
            Check.True(!w.IsShowing(left.Handle), "le centre est entièrement sorti");
            Check.Equal(new PixelRect(0, 0, 1200, 1000), right.Bounds, "droite en place");
            Check.Equal(right.Handle, w.Foreground, "clavier");
        });

        Check.Run("un écran vide ne laisse pas le clavier à une fenêtre invisible", () =>
        {
            var (w, board, _) = NewBoard();
            board.Add(w.Info(w.Open("OBS", "obs64")), Zone.Center);
            board.JumpTo(Zone.Up);
            Check.Equal((nint)0, w.Foreground, "clavier");
        });

        Check.Run("un déplacement à la main est retenu, même à cheval sur deux écrans", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad", new PixelRect(1100, 100, 600, 400));
            var entry = board.Add(w.Info(notes), Zone.Center);
            board.Move(entry, Zone.Center, new RelativeRect(0.6, 0.1, 0.3, 0.4));
            Tap(board, Direction.Right);
            Check.Equal(new PixelRect(200, 100, 600, 400), notes.Bounds, "à mi-chemin");

            notes.Bounds = notes.Bounds with { X = 300 };
            board.Capture();
            Near(0.65, entry.Rect.X, "place");
            Check.Equal(Zone.Center, entry.Zone, "écran");

            // Poussée vers la droite, elle passe sur l'écran de droite.
            notes.Bounds = notes.Bounds with { X = 1300 };
            board.Capture();
            Check.Equal(Zone.Right, entry.Zone, "nouvel écran");
            Near(0.15, entry.Rect.X, "place sur l'écran de droite");
            board.JumpTo(Zone.Right);
            Check.Equal(new PixelRect(300, 100, 600, 400), notes.Bounds, "retrouvée");
        });

        Check.Run("une position hors écran n'est jamais enregistrée", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad");
            var entry = board.Add(w.Info(notes), Zone.Center);
            var before = entry.Rect;
            notes.Bounds = notes.Bounds with { Y = 5000 };
            board.Capture();
            Check.Equal(before, entry.Rect, "place");
        });

        Check.Run("une fenêtre emmenée sur un second écran y reste utilisable", () =>
        {
            var (w, board, clock) = NewBoard();
            w.OtherScreen = new PixelRect(-2000, 0, 2000, 1040);
            var notes = w.Open("Notes", "notepad", new PixelRect(500, 100, 600, 400));
            var entry = board.Add(w.Info(notes), Zone.Center);
            var (zone, rect) = (entry.Zone, entry.Rect);
            notes.Bounds = notes.Bounds with { X = -1500 };
            board.Capture();
            Check.Equal((zone, rect), (entry.Zone, entry.Rect), "place sur le plan");

            // Hors de la vue d'après le plan, mais bien visible : cliquer dessus ne doit rien déplacer.
            board.Move(entry, Zone.Down, rect);
            notes.Bounds = notes.Bounds with { X = -1500, Y = 100 };
            clock.Now += 1000;
            board.HandleActivated(notes.Handle);
            Check.True(!board.Camera.Moving && notes.Bounds.X == -1500, "rappelée");
        });

        Check.Run("redimensionner sur la carte redimensionne la fenêtre", () =>
        {
            var (w, board, _) = NewBoard();
            var notes = w.Open("Notes", "notepad");
            var entry = board.Add(w.Info(notes), Zone.Center);
            board.Move(entry, Zone.Center, new RelativeRect(0.5, 0, 0.5, 1));
            Check.Equal(new PixelRect(1000, 0, 1000, 1000), notes.Bounds, "moitié droite");
            board.Move(entry, Zone.Down, new RelativeRect(0, 0, 0.5, 0.5));
            Check.True(!w.IsShowing(notes.Handle), "envoyée en bas");
            board.JumpTo(Zone.Down);
            Check.Equal(new PixelRect(0, 0, 1000, 500), notes.Bounds, "en bas");
        });

        Check.Run("une fenêtre agrandie le redevient en revenant sur son écran", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var entry = board.Add(w.Info(obs), Zone.Center);
            w.Maximize(obs.Handle);
            board.Capture();
            Check.Equal(new RelativeRect(0, 0, 1, 1), entry.Area, "plein écran sur la carte");
            Tap(board, Direction.Left);
            Check.True(!obs.Maximized && obs.Bounds.X == 1000, $"à mi-chemin : {obs.Bounds}");
            Tap(board, Direction.Right);
            Check.True(obs.Maximized, "agrandie");
        });

        Check.Run("Clear remet les fenêtres comme avant et vide les cinq écrans", () =>
        {
            var (w, board, _) = NewBoard();
            var first = new PixelRect(50, 60, 700, 500);
            var second = new PixelRect(900, 200, 640, 480);
            var obs = w.Open("OBS", "obs64", first);
            var discord = w.Open("Discord", "Discord", second);
            var entry = board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            board.Move(entry, Zone.Left, new RelativeRect(0, 0, 0.5, 0.5));
            Tap(board, Direction.Down);
            board.Clear();
            Check.Equal(first, obs.Bounds, "OBS");
            Check.Equal(second, discord.Bounds, "Discord");
            Check.Equal(0, board.Config.Windows.Count, "cases");
            Check.Equal(Zone.Center, board.Current, "vue");
        });

        Check.Run("une fenêtre ajoutée alors qu'elle était réduite retrouve aussi sa place", () =>
        {
            var (w, board, _) = NewBoard();
            var origin = new PixelRect(50, 60, 700, 500);
            var obs = w.Open("OBS", "obs64", origin);
            obs.Minimized = true;
            board.Add(w.Info(obs), Zone.Center);
            board.Clear();
            Check.Equal(origin, obs.Bounds, "origine");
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
            Check.Equal(2, board.Config.Windows.Count, "le plan est gardé");
        });

        Check.Run("après un arrêt brutal, la position d'origine est gardée", () =>
        {
            var windows = new FakeWindows();
            var origin = new PixelRect(50, 60, 700, 500);
            var obs = windows.Open("OBS", "obs64", origin);
            var config = new AppConfig();
            new Board(windows, config).Add(windows.Info(obs), Zone.Center);

            // Arrêt brutal : la fenêtre reste où Boussole l'avait mise.
            var restarted = new Board(windows, config);
            restarted.Refresh();
            restarted.Clear();
            Check.Equal(origin, obs.Bounds, "origine");
        });

        Check.Run("après une fermeture normale, la nouvelle position devient l'origine", () =>
        {
            var windows = new FakeWindows();
            var obs = windows.Open("OBS", "obs64", new PixelRect(50, 60, 700, 500));
            var config = new AppConfig();
            var board = new Board(windows, config);
            board.Add(windows.Info(obs), Zone.Center);
            board.RestoreAll();

            var moved = new PixelRect(300, 200, 700, 500);
            obs.Bounds = moved;
            var next = new Board(windows, config);
            next.Refresh();
            next.RestoreAll();
            Check.Equal(moved, obs.Bounds, "origine");
        });

        Check.Run("cliquer sur une fenêtre rangée fait glisser jusqu'à elle", () =>
        {
            var (w, board, clock) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var discord = w.Open("Discord", "Discord");
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(discord), Zone.Down);
            board.HandleActivated(obs.Handle);
            board.HandleActivated(discord.Handle);
            Check.True(board.Camera.Moving, "glissement");
            Finish(board);
            Check.Equal(Zone.Down, board.Current, "écran");
            // Les échos de notre propre navigation sont ignorés.
            board.HandleActivated(obs.Handle);
            Check.True(!board.Camera.Moving, "pendant le silence");
            clock.Now += 1000;
            board.HandleActivated(obs.Handle);
            Finish(board);
            Check.Equal(Zone.Center, board.Current, "après le silence");
        });

        Check.Run("cliquer sur une fenêtre visible à moitié ne bouge pas la vue", () =>
        {
            var (w, board, clock) = NewBoard();
            var obs = w.Open("OBS", "obs64", new PixelRect(400, 0, 1200, 900));
            var google = w.Open("Google", "chrome", new PixelRect(400, 0, 1200, 900));
            board.Add(w.Info(obs), Zone.Center);
            board.Add(w.Info(google), Zone.Right);
            Tap(board, Direction.Right);
            clock.Now += 1000;
            board.HandleActivated(obs.Handle);
            board.HandleActivated(google.Handle);
            Check.True(!board.Camera.Moving, "la vue a bougé");
            Near(0.5, board.Camera.X, "position");
        });

        Check.Run("réduire une fenêtre ne fait pas changer d'écran", () =>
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
            Check.True(!board.Camera.Moving, "la vue a bougé");
        });

        Check.Run("une application fermée puis relancée retrouve sa case", () =>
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
            Check.True(!w.IsOnScreen(again.Bounds), "rangée sur son écran");
        });

        Check.Run("la croix ferme l'application et enlève sa case, sans prendre une autre fenêtre", () =>
        {
            var c = new Closer();
            var first = c.Windows.Open("Sans titre - Bloc-notes", "notepad");
            var other = c.Windows.Open("liste - Bloc-notes", "notepad");
            var entry = c.Board.Add(c.Windows.Info(first), Zone.Center);
            var before = other.Bounds;
            Check.Equal(CloseResult.Started, c.Queue.Close(entry), "réponse");
            c.Wait(1);
            Check.Equal(0, c.Board.Config.Windows.Count, "cases");
            Check.Equal(before, other.Bounds, "l'autre a bougé");
            Check.True(!c.Queue.Busy, "suivi terminé");
        });

        Check.Run("cachée près de l'horloge, elle est quittée pour de bon après accord", () =>
        {
            var c = new Closer();
            var chat = c.Open(FakeWindows.OnClose.HidesInTray);
            var entry = c.Board.Add(c.Windows.Info(chat), Zone.Down);
            c.Queue.Close(entry);
            c.Wait(1);
            Check.Equal(0, c.Board.Config.Windows.Count, "la case part tout de suite");
            Check.Equal(0, c.Questions, "question trop tôt");
            Check.True(c.Windows.IsOnScreen(chat.Bounds), "rouverte plus tard, elle doit être à l'écran");
            c.Wait(5);
            Check.Equal(1, c.Questions, "questions");
            c.Wait(5);
            Check.True(!c.Windows.Running.Contains(chat.Handle), "tourne encore");
            var log = c.Windows.Log;
            Check.True(log.IndexOf("demander à discord de quitter") is >= 0 and var asked && asked < log.IndexOf("arrêter discord"),
                string.Join(", ", log));
        });

        Check.Run("si on refuse, elle continue de tourner ; déjà cachée, la croix la quitte aussi", () =>
        {
            var c = new Closer { Answer = false };
            var chat = c.Open(FakeWindows.OnClose.HidesInTray);
            c.Queue.Close(c.Board.Add(c.Windows.Info(chat), Zone.Center));
            c.Wait(12);
            Check.True(c.Windows.Running.Contains(chat.Handle), "quittée malgré le refus");
            Check.True(!c.Queue.Busy, "suivi terminé");

            c.Answer = true;
            chat.Visible = true;
            var entry = c.Board.Add(c.Windows.Info(chat), Zone.Center);
            chat.Visible = false; // fermée par sa propre croix
            c.Queue.Close(entry);
            c.Wait(12);
            Check.True(!c.Windows.Running.Contains(chat.Handle), "tourne encore");
        });

        Check.Run("une application lente à finir, ou qui a une autre fenêtre, n'est pas arrêtée", () =>
        {
            var c = new Closer();
            var slow = c.Open(FakeWindows.OnClose.Lingers);
            c.Queue.Close(c.Board.Add(c.Windows.Info(slow), Zone.Center));
            c.Wait(3);
            c.Windows.Running.Remove(slow.Handle);
            c.Wait(6);

            var editor = c.Open(FakeWindows.OnClose.Lingers);
            c.Open(FakeWindows.OnClose.Exits);
            c.Queue.Close(c.Board.Add(c.Windows.Info(editor), Zone.Center));
            c.Wait(12);
            Check.Equal(0, c.Questions, "questions");
            Check.True(c.Windows.Log.All(line => !line.StartsWith("arrêter")), "arrêtée");
        });

        Check.Run("si elle demande quelque chose, sa fenêtre est montrée ; annulé, la case reste", () =>
        {
            var c = new Closer();
            var notes = c.Open(FakeWindows.OnClose.AsksFirst);
            var entry = c.Board.Add(c.Windows.Info(notes), Zone.Up);
            notes.Minimized = true;
            c.Queue.Close(entry);
            c.Wait(1);
            Check.True(!c.Windows.IsOnScreen(notes.Bounds), "montrée trop tôt");
            c.Wait(1);
            Check.True(!notes.Minimized && c.Windows.IsOnScreen(notes.Bounds), "pas montrée");
            Check.Equal(CloseResult.Started, c.Queue.Close(entry), "deuxième essai");
            c.Wait(3);
            Check.Equal(CloseResult.Stubborn, c.Queue.Close(entry), "troisième essai");
            c.Wait(130);
            Check.True(!c.Queue.Busy && !c.Board.IsClosing(entry), "abandon");
            Check.True(c.Board.Config.Windows.Contains(entry), "case perdue");
            Check.True(c.Windows.Running.Contains(notes.Handle), "arrêtée sans accord");
        });

        Check.Run("une fenêtre administrateur ne se ferme pas, et on le sait", () =>
        {
            var c = new Closer();
            var admin = c.Open(FakeWindows.OnClose.Exits);
            admin.Refuses = true;
            var entry = c.Board.Add(c.Windows.Info(admin), Zone.Center);
            Check.Equal(CloseResult.Refused, c.Queue.Close(entry), "réponse");
            Check.True(!c.Queue.Busy && !c.Board.IsClosing(entry), "suivi inutile");
        });

        // ----- Fenêtres réduites -----

        Check.Run("réduite, une fenêtre revient quand on revient sur son écran", () =>
        {
            var (w, board, _) = NewBoard();
            var (first, _, obs, google) = Pair(w, board, Zone.Right);
            obs.Minimized = true;
            google.Minimized = true;
            Tap(board, Direction.Right); // demi-écran : le milieu est encore à moitié visible
            Check.True(!google.Minimized, "celle de droite devrait être rouverte");
            Check.True(obs.Minimized, "celle du milieu, réduite sous nos yeux, doit le rester");
            Tap(board, Direction.Left);
            Check.True(!obs.Minimized, "revenu au milieu, elle devrait être rouverte");
            Check.Equal(first.Rect.ToPixels(w.WorkArea), obs.Bounds, "à sa place");
        });

        Check.Run("aller voir une fenêtre réduite la rouvre, même sans changer d'écran", () =>
        {
            var (w, board, _) = NewBoard();
            var (_, _, obs, _) = Pair(w, board, Zone.Right);
            obs.Minimized = true;
            board.GlideTo(Zone.Center, obs.Handle);
            Finish(board);
            Check.True(!obs.Minimized, "encore réduite");
            Check.Equal(obs.Handle, w.Foreground, "clavier");
        });

        Check.Run("cachée près de l'horloge n'est pas réduite : elle reste cachée", () =>
        {
            var (w, board, _) = NewBoard();
            var (_, _, _, google) = Pair(w, board, Zone.Right);
            google.Minimized = true;
            google.Visible = false;
            board.JumpTo(Zone.Right);
            Check.True(google.Minimized, "rouverte");
        });
        Check.Run("une fenêtre administrateur est signalée", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            obs.Refuses = true;
            var entry = board.Add(w.Info(obs), Zone.Center);
            Check.True(board.IsBlocked(entry), "bloquée");
        });

        // ----- Verrou, côtés désactivés, sauts -----

        Check.Run("milieu verrouillé : la droite glisse par-dessus sans qu'il bouge, puis repart", () =>
        {
            var (w, board, _) = NewBoard();
            var (center, right, obs, google) = Pair(w, board, Zone.Right);
            board.SetLock(true);
            var home = obs.Bounds;

            board.Press(Direction.Right);
            var moved = false;
            var seen = new HashSet<int>();
            for (var i = 0; i < 12; i++)
            {
                board.Advance(0.016);
                moved |= obs.Bounds != home;
                seen.Add(google.Bounds.X);
                Check.True(w.Above(google, obs), "la droite passe dessous");
            }
            board.Release();
            Finish(board);
            Check.True(!moved && obs.Bounds == home, $"le milieu a bougé : {obs.Bounds}");
            Check.True(seen.Count > 5, "la droite n'est pas entrée progressivement");
            Check.Equal(new PixelRect(1000, 0, 1200, 1000), google.Bounds, "à moitié");
            Check.True(w.Above(google, obs), "à l'arrêt, le milieu est repassé devant");
            Check.Equal(google.Handle, w.Foreground, "le clavier va à ce qui est devant");

            Tap(board, Direction.Right);
            Check.Equal(new PixelRect(0, 0, 1200, 1000), google.Bounds, "en place");
            Check.Equal(home, obs.Bounds, "le milieu, dessous");
            Check.True(w.Above(google, obs), "ordre");
            Check.Equal(google.Handle, w.Foreground, "le clavier va à ce qu'on voit");

            Tap(board, Direction.Left);
            Tap(board, Direction.Left);
            Check.True(!w.IsShowing(google.Handle), "la droite repartie");
            Check.Equal(home, obs.Bounds, "milieu");
            Check.Equal(obs.Handle, w.Foreground, "clavier revenu");
        });

        Check.Run("verrou posé ou levé depuis un autre écran : le milieu apparaît dessous, puis repart", () =>
        {
            var (w, board, _) = NewBoard();
            var (_, _, obs, google) = Pair(w, board, Zone.Right);
            Tap(board, Direction.Right);
            Tap(board, Direction.Right);
            Check.True(!w.IsShowing(obs.Handle), "milieu parti");
            board.SetLock(true);
            Check.True(w.IsOnScreen(obs.Bounds), "milieu revenu");
            Check.True(w.Above(google, obs), "dessous");
            board.SetLock(false);
            Check.True(!w.IsShowing(obs.Handle), "reparti");
        });

        Check.Run("milieu verrouillé et recouvert : cliqué il reste dessous, appelé d'ailleurs on y revient", () =>
        {
            var (w, board, clock) = NewBoard();
            var (_, _, obs, google) = Pair(w, board, Zone.Right);
            board.SetLock(true);
            Tap(board, Direction.Right);
            clock.Now += 1000;

            w.Raise(obs.Handle); // ce que fait un clic sur son bout visible
            w.Pointer = obs.Handle;
            board.HandleActivated(obs.Handle);
            Check.True(!board.Camera.Moving, "la vue a bougé");
            Check.True(w.Above(google, obs), "la droite doit rester devant");

            w.Pointer = 0; // barre des tâches
            board.HandleActivated(google.Handle);
            board.HandleActivated(obs.Handle);
            Finish(board);
            Check.Equal(0.0, board.Camera.X, "retour au milieu");
        });

        Check.Run("côté gauche désactivé : on n'y va pas, et le milieu ne part jamais à gauche", () =>
        {
            var (w, board, _) = NewBoard();
            w.OtherScreen = new PixelRect(-2000, 0, 2000, 1040);
            var (_, _, obs, google) = Pair(w, board, Zone.Right);
            board.SetSide(Zone.Left, false);

            Tap(board, Direction.Left);
            board.Jump(Direction.Left);
            Finish(board);
            board.GlideTo(Zone.Left);
            Finish(board);
            board.Press(Direction.Left);
            for (var i = 0; i < 40; i++) board.Advance(0.016);
            board.Release();
            Finish(board);
            Check.Equal(0.0, board.Camera.X, "parti à gauche");

            board.Press(Direction.Right);
            var overflow = false;
            for (var i = 0; i < 100; i++)
            {
                board.Advance(0.016);
                overflow |= new[] { obs, google }.Any(window => window.Bounds.X < 0);
            }
            board.Release();
            Finish(board);
            Check.True(!overflow, "débordement à gauche");
            Check.Equal(1.0, board.Camera.X, "à droite");
            Check.Equal(0, obs.Bounds.X, "milieu retenu");
            Check.True(w.Above(google, obs), "la droite par-dessus");

            Tap(board, Direction.Left);
            Tap(board, Direction.Left);
            Tap(board, Direction.Left);
            Check.Equal(0.0, board.Camera.X, "retour, sans aller plus loin");

            // En hauteur, rien ne change : le milieu glisse comme avant.
            Tap(board, Direction.Down);
            Check.Equal(-500, obs.Bounds.Y, "le milieu monte");
        });

        Check.Run("désactiver un côté rend ses fenêtres ; le réactiver les reprend", () =>
        {
            var (w, board, _) = NewBoard();
            var origin = new PixelRect(900, 200, 640, 480);
            var discord = w.Open("Discord", "Discord", origin);
            var entry = board.Add(w.Info(discord), Zone.Right);
            board.JumpTo(Zone.Right);

            board.SetSide(Zone.Right, false);
            Check.Equal(origin, discord.Bounds, "rendue");
            Check.Equal(0.0, board.Camera.X, "la vue a quitté le côté");
            Check.Equal(1, board.Config.Windows.Count, "la case est gardée");

            var moved = new PixelRect(300, 300, 640, 480);
            discord.Bounds = moved;
            Tap(board, Direction.Right);
            board.Move(entry, Zone.Right, new RelativeRect(0, 0, 1, 1));
            board.HandleActivated(discord.Handle);
            board.Refresh();
            board.Capture();
            Check.Equal(moved, discord.Bounds, "on n'y touche plus");

            board.SetSide(Zone.Right, true);
            Check.True(!w.IsShowing(discord.Handle), "rangée de nouveau sur son écran");
            board.RestoreAll();
            Check.Equal(moved, discord.Bounds, "sa nouvelle place d'origine");
        });

        Check.Run("sortir une fenêtre d'un côté désactivé la reprend en charge", () =>
        {
            var (w, board, _) = NewBoard();
            var discord = w.Open("Discord", "Discord", new PixelRect(900, 200, 640, 480));
            var entry = board.Add(w.Info(discord), Zone.Right);
            board.SetSide(Zone.Right, false);
            board.Move(entry, Zone.Center, new RelativeRect(0, 0, 0.5, 1));
            Check.Equal(new PixelRect(0, 0, 1000, 1000), discord.Bounds, "au milieu");
        });

        Check.Run("un saut avance d'un écran entier en une fois", () =>
        {
            var (w, board, _) = NewBoard();
            void Jump(Direction direction, double expected)
            {
                board.Jump(direction);
                Finish(board);
                Check.Equal(expected, board.Camera.X, $"après {direction}");
            }

            Jump(Direction.Right, 1);
            Jump(Direction.Right, 1);
            Jump(Direction.Left, 0);
            Tap(board, Direction.Left);
            Jump(Direction.Left, -1);
            Tap(board, Direction.Right);
            Jump(Direction.Right, 0);
            board.Jump(Direction.Up);
            Finish(board);
            board.Jump(Direction.Right); // de haut à droite, en passant par le milieu
            Finish(board);
            Check.Equal((1.0, 0.0), (board.Camera.X, board.Camera.Y), "position");
        });

        Check.Run("une fenêtre agrandie au milieu verrouillé reste agrandie", () =>
        {
            var (w, board, _) = NewBoard();
            var obs = w.Open("OBS", "obs64");
            var entry = board.Add(w.Info(obs), Zone.Center);
            board.SetLock(true);
            w.Maximize(obs.Handle);
            board.Capture();
            var flickered = false;
            board.Press(Direction.Right);
            board.Release();
            for (var i = 0; i < 100 && board.Advance(0.016); i++) flickered |= !obs.Maximized;
            Check.True(!flickered && obs.Maximized && entry.Maximized, "replacée");
        });

        Check.Run("les écrans voisins sont repérés", () =>
        {
            var plan = new PixelRect(0, 0, 2560, 1440);
            var left = ZoneMap.Neighbours(plan, [new PixelRect(-1920, 207, 1920, 1080)]);
            Check.Equal("Left", string.Join(",", left), "à gauche");
            var above = ZoneMap.Neighbours(plan, [new PixelRect(320, -1080, 1920, 1080)]);
            Check.Equal("Up", string.Join(",", above), "au-dessus");
            Check.Equal(0, ZoneMap.Neighbours(plan, []).Count, "seul");
        });

        Check.Run("les raccourcis d'origine suivent l'ancien réglage, et un choix le remplace", () => WithTempFile(path =>
        {
            var config = new AppConfig();
            Check.Equal(new Shortcut(KeyModifiers.Ctrl | KeyModifiers.Alt, 0x27), config.ShortcutFor(ShortcutAction.Right), "défiler");
            Check.Equal(new Shortcut(KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Shift, 0x27),
                config.ShortcutFor(ShortcutAction.JumpRight), "saut");

            foreach (var chosen in Enum.GetValues<HotkeyModifiers>())
            {
                var all = Enum.GetValues<ShortcutAction>().Select(a => Shortcut.Default(a, chosen)).ToList();
                Check.Equal(all.Count, all.Distinct().Count(), $"doublon avec {chosen}");
            }

            config.Shortcuts[ShortcutAction.Lock] = new Shortcut(KeyModifiers.Win | KeyModifiers.Alt, 0x4B);
            config.Shortcuts[ShortcutAction.Map] = default;
            config.DisabledSides.Add(Zone.Left);
            config.LockCenter = true;
            ConfigStore.Save(path, config);
            var read = ConfigStore.Load(path);
            Check.Equal(config.ShortcutFor(ShortcutAction.Lock), read.ShortcutFor(ShortcutAction.Lock), "verrou");
            Check.True(read.ShortcutFor(ShortcutAction.Map).IsNone, "retiré");
            Check.True(!read.IsOpen(Zone.Left) && read.IsOpen(Zone.Right) && read.LockCenter, "réglages");
        }));

        // ----- Reconnaissance, souris, réglages, son -----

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

        Check.Run("la souris contre un bord fait défiler tant qu'elle y reste", () =>
        {
            var screen = new PixelRect(0, 0, 2560, 1440);
            var edges = new EdgeDetector();
            Check.Equal(null, edges.Update(0, 700, screen, false, 0, 400), "trop tôt");
            Check.Equal(Direction.Left, edges.Update(0, 700, screen, false, 450, 400), "après le délai");
            Check.Equal(Direction.Left, edges.Update(0, 700, screen, false, 2000, 400), "tant qu'elle reste");
            Check.Equal(null, edges.Update(500, 700, screen, false, 2100, 400), "quittée");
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

        Check.Run("les réglages sont relus à l'identique", () => WithTempFile(path =>
        {
            var config = new AppConfig { Modifiers = HotkeyModifiers.CtrlWinAlt, EdgeNavigation = true, ScreenName = "ecran", ScrollStep = 0.25 };
            config.Windows.Add(new WindowEntry
            {
                Zone = Zone.Left, Rect = new RelativeRect(0.1, 0.2, 0.3, 0.4),
                ProcessName = "chrome", Title = "Twitch", OriginalRect = new PixelRect(1, 2, 3, 4),
            });
            ConfigStore.Save(path, config);
            var read = ConfigStore.Load(path);
            Check.Equal(HotkeyModifiers.CtrlWinAlt, read.Modifiers, "raccourcis");
            Check.Equal(0.25, read.ScrollStep, "cran");
            Check.Equal(config.Windows[0].Id, read.Windows[0].Id, "identifiant");
            Check.Equal(config.Windows[0].Rect, read.Windows[0].Rect, "place");
            Check.Equal(config.Windows[0].OriginalRect, read.Windows[0].OriginalRect, "origine");
            Check.Equal(Zone.Left, read.Windows[0].Zone, "écran");
        }));

        Check.Run("le plan de la première version est repris", () => WithTempFile(path =>
        {
            File.WriteAllText(path, """
                {
                  "Windows": [ { "Id": "67ee4cf6-7287-4bc1-985e-0f246432511a", "Zone": "Right", "Slot": "Full",
                                 "Rect": { "X": 0, "Y": 0, "Width": 1, "Height": 1 }, "ProcessName": "Discord", "Title": "Discord" } ],
                  "Modifiers": "CtrlAlt", "EdgeNavigation": false, "EdgeDelayMs": 400, "ScreenName": null
                }
                """);
            var read = ConfigStore.Load(path);
            Check.Equal(1, read.Windows.Count, "cases");
            Check.Equal(Zone.Right, read.Windows[0].Zone, "écran");
            Check.Equal(0.5, read.ScrollStep, "cran par défaut");
        }));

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

    private static void WithTempFile(Action<string> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"boussole-{Guid.NewGuid():N}.json");
        try
        {
            test(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
