using System.Diagnostics;
using Boussole.Core;
using Boussole.Native;
using static Boussole.Tests.Dummies;

namespace Boussole.Tests;

/// <summary>
/// Essais sur de vraies fenêtres. Des fenêtres « Essai » apparaissent quelques secondes ;
/// aucune autre fenêtre du bureau n'est touchée.
/// </summary>
internal static class IntegrationTests
{
    public static void Run()
    {
        Console.WriteLine("Vraies fenêtres");
        using var dummies = new Dummies();
        var system = new Win32WindowSystem();
        var config = new AppConfig();
        var board = new Board(system, config);

        var a = dummies.Open("Essai A");
        var b = dummies.Open("Essai B");
        var c = dummies.Open("Essai C", "--sound");
        var originals = new[] { a, b, c }.ToDictionary(w => w.Handle, w => system.GetBounds(w.Handle));
        var screen = system.Screen.Bounds;
        var area = system.WorkArea;
        var leftNeighbour = Win32WindowSystem.Screens().Any(s => s.Bounds.Right <= screen.X);
        WindowEntry entryA = null!, entryB = null!, entryC = null!;

        // Les bordures invisibles de A, mesurées tant qu'elle n'est pas masquée.
        var frame = system.GetBounds(a.Handle);
        var outer = system.GetOuterBounds(a.Handle);
        var (border, extraWidth) = (frame.X - outer.X, outer.Width - frame.Width);

        var placeA = new RelativeRect(0.05, 0.05, 0.5, 0.8);
        var placeB = new RelativeRect(0.05, 0.1, 0.5, 0.7);
        PixelRect View(RelativeRect rect, double x = 0) => (rect with { X = rect.X + x }).ToPixels(area);

        try
        {
            Check.Run("une fenêtre ajoutée garde sa taille ; les autres écrans sont rangés", () =>
            {
                entryA = board.Add(a, Zone.Center);
                Settle();
                var size = system.GetBounds(a.Handle);
                // Jamais moins d'un cinquième de l'écran en largeur, pour rester utilisable sur la carte.
                var width = Math.Max(originals[a.Handle].Width, area.Width / 5);
                Check.True(Math.Abs(size.Width - width) <= 3, $"taille {size}");
                entryB = board.Add(b, Zone.Right);
                entryC = board.Add(c, Zone.Down);
                board.Move(entryA, Zone.Center, placeA);
                board.Move(entryB, Zone.Right, placeB);
                board.Move(entryC, Zone.Down, placeA);
                Settle();
                Near(View(placeA), system.GetBounds(a.Handle), "A");
                Hidden(system, b, "B");
                Hidden(system, c, "C");
            });

            Check.Run("le défilement est progressif : la droite entre pendant que le centre sort", () =>
            {
                board.Press(Direction.Right);
                var seen = new List<int>();
                var watch = Stopwatch.StartNew();
                var last = 0.0;
                var released = false;
                while (watch.Elapsed.TotalSeconds < 3)
                {
                    Thread.Sleep(15);
                    var now = watch.Elapsed.TotalSeconds;
                    if (!released && now > 0.12)
                    {
                        board.Release();
                        released = true;
                    }
                    var moving = board.Advance(Math.Min(now - last, 0.05));
                    last = now;
                    seen.Add(system.GetOuterBounds(a.Handle).X);
                    if (!moving) break;
                }
                Settle();
                Check.True(seen.Distinct().Count() >= 5, $"positions vues : {string.Join(" ", seen.Distinct())}");
                Check.True(seen.Zip(seen.Skip(1)).All(p => p.Second <= p.First + 2), $"retour en arrière : {string.Join(" ", seen)}");
                var expected = View(placeA, -0.5);
                Check.True(Math.Abs(system.GetOuterBounds(a.Handle).X - (expected.X - border)) <= 3, $"A : {system.GetOuterBounds(a.Handle)}");
                Check.True(Math.Abs(system.GetOuterBounds(a.Handle).Width - (expected.Width + extraWidth)) <= 3, "largeur de A changée");
                Near(View(placeB, 0.5), system.GetBounds(b.Handle), "B");
            });

            Check.Run("ce qui sort à gauche ne déborde pas sur l'écran voisin", () =>
            {
                if (!leftNeighbour)
                {
                    Check.True(!HasRegion(a.Handle), "masquage inutile");
                    return;
                }
                Check.True(HasRegion(a.Handle), "A n'est pas masquée");
                var bounds = system.GetOuterBounds(a.Handle);
                var y = bounds.Y + bounds.Height / 2;
                Check.True(bounds.X < screen.X - 40, "A ne dépasse pas");
                Check.True(At(screen.X - 30, y) != a.Handle, "A se voit sur l'écran de gauche");
                board.Release();
                Check.True(At(screen.X + 30, y) == a.Handle, "A ne se voit plus sur l'écran principal");
            });

            Check.Run("un écran plus loin, le centre a disparu et le masquage est retiré", () =>
            {
                Tap(board, Direction.Right);
                Hidden(system, a, "A");
                Check.True(!HasRegion(a.Handle), "masquage resté sur A");
                Near(View(placeB), system.GetBounds(b.Handle), "B");
                Check.Equal(Zone.Right, board.Current, "écran");
                Tap(board, Direction.Left);
                Tap(board, Direction.Left);
                Near(View(placeA), system.GetBounds(a.Handle), "A revenue");
                Check.True(!HasRegion(a.Handle), "masquage resté sur A au retour");
                Hidden(system, b, "B");
            });

            Check.Run("une position choisie à la main est retrouvée", () =>
            {
                var chosen = new PixelRect(area.X + 320, area.Y + 90, 900, 600);
                system.Place(a.Handle, chosen, true);
                board.Capture();
                Tap(board, Direction.Left);
                Tap(board, Direction.Left);
                Hidden(system, a, "A");
                Tap(board, Direction.Right);
                Tap(board, Direction.Right);
                Near(chosen, system.GetBounds(a.Handle), "A");
            });

            Check.Run("une fenêtre agrandie le reste en revenant", () =>
            {
                system.Maximize(a.Handle);
                Settle();
                board.Capture();
                Check.Equal(new RelativeRect(0, 0, 1, 1), entryA.Area, "sur la carte");
                Tap(board, Direction.Left);
                Tap(board, Direction.Right);
                Check.True(system.IsMaximized(a.Handle), "A devrait être agrandie");
                board.Move(entryA, Zone.Center, placeA);
                Settle();
                Check.True(!system.IsMaximized(a.Handle), "encore agrandie");
                Near(View(placeA), system.GetBounds(a.Handle), "A recadrée");
            });

            Check.Run("activer une fenêtre rangée fait glisser jusqu'à elle", () =>
            {
                Settle();
                board.HandleActivated(c.Handle);
                Check.True(board.Camera.Moving, "aucun mouvement");
                Glide(board);
                Check.Equal(Zone.Down, board.Current, "écran");
                Near(View(placeA), system.GetBounds(c.Handle), "C");
            });

            Check.Run("le volume et la coupure du son d'une application fonctionnent", () =>
            {
                var mixer = new AudioMixer();
                var pid = c.ProcessId;
                Check.True(mixer.Read([pid]).TryGetValue(pid, out var initial), "aucune session audio trouvée");
                try
                {
                    mixer.SetVolume(pid, 0.42f);
                    mixer.SetMuted(pid, true);
                    var now = mixer.Read([pid])[pid];
                    Check.True(Math.Abs(now.Volume - 0.42f) < 0.01f, $"volume {now.Volume}");
                    Check.True(now.Muted, "le son devrait être coupé");
                }
                finally
                {
                    // Windows retient ces réglages : on les remet.
                    mixer.SetVolume(pid, initial!.Volume);
                    mixer.SetMuted(pid, initial.Muted);
                }
            });

            Check.Run("après un arrêt brutal, le relancement retire le masquage", () =>
            {
                Tap(board, Direction.Up);      // retour au centre
                Tap(board, Direction.Right);   // à cheval : A dépasse à gauche
                Check.Equal(leftNeighbour, HasRegion(a.Handle), "masquage avant l'arrêt");
                // Un second Boussole, avec la même configuration, comme après un arrêt brutal.
                var restarted = new Board(new Win32WindowSystem(), config);
                restarted.Refresh();
                Settle();
                Check.True(!HasRegion(a.Handle), "masquage resté");
                Near(View(placeA), system.GetBounds(a.Handle), "A");
            });

            Check.Run("Clear remet les fenêtres comme avant et vide les écrans", () =>
            {
                board.Clear();
                Settle();
                Near(originals[a.Handle], system.GetBounds(a.Handle), "A");
                Near(originals[b.Handle], system.GetBounds(b.Handle), "B");
                Near(originals[c.Handle], system.GetBounds(c.Handle), "C");
                Check.True(new[] { a, b, c }.All(w => !HasRegion(w.Handle)), "masquage resté");
                Check.Equal(0, config.Windows.Count, "cases");
            });

            var wide = new RelativeRect(0.05, 0.05, 0.8, 0.85);
            // Un point au milieu de la place de A.
            var spot = View(placeA);
            var (spotX, spotY) = (spot.X + spot.Width / 2, spot.Y + spot.Height / 2);

            Check.Run("milieu verrouillé : un saut fait passer la droite par-dessus sans qu'il bouge", () =>
            {
                entryA = board.Add(a, Zone.Center);
                entryB = board.Add(b, Zone.Right);
                board.Move(entryA, Zone.Center, placeA);
                board.Move(entryB, Zone.Right, wide);
                board.SetLock(true);
                Settle();
                var home = system.GetOuterBounds(a.Handle);

                board.Jump(Direction.Right);
                var moved = false;
                Glide(board, () => moved |= system.GetOuterBounds(a.Handle) != home);
                Check.Equal(1.0, board.Camera.X, "position");
                Check.True(!moved, "A a bougé");
                Near(View(wide), system.GetBounds(b.Handle), "B");
                Check.True(At(spotX, spotY) == b.Handle, "B n'est pas devant A");

                board.Jump(Direction.Left);
                Glide(board, () => moved |= system.GetOuterBounds(a.Handle) != home);
                Check.True(!moved, "A a bougé au retour");
                Hidden(system, b, "B");
                Check.True(At(spotX, spotY) == a.Handle, "A n'est pas revenue devant");
                board.SetLock(false);
            });

            Check.Run("côté gauche désactivé : rien ne passe à gauche de l'écran", () =>
            {
                board.SetSide(Zone.Left, false);
                Settle();
                var leftmost = int.MaxValue;
                void Look()
                {
                    foreach (var window in new[] { a, b })
                    {
                        var frame = system.GetBounds(window.Handle);
                        if (system.IsShowing(window.Handle)) leftmost = Math.Min(leftmost, frame.X);
                    }
                }

                Tap(board, Direction.Left);
                Check.Equal(0.0, board.Camera.X, "parti à gauche");
                board.Press(Direction.Right);
                var watch = Stopwatch.StartNew();
                var last = 0.0;
                while (watch.Elapsed.TotalSeconds < 1.3)
                {
                    Thread.Sleep(15);
                    var now = watch.Elapsed.TotalSeconds;
                    board.Advance(Math.Min(now - last, 0.05));
                    last = now;
                    Look();
                }
                board.Release();
                Glide(board, Look);
                Check.Equal(1.0, board.Camera.X, "à droite");
                Check.True(leftmost >= screen.X, $"une fenêtre est passée à x={leftmost}");
                Check.True(!HasRegion(a.Handle), "masquage inutile sur A");
                Check.True(At(spotX, spotY) == b.Handle, "B n'est pas devant A");
                board.Jump(Direction.Left);
                Glide(board);
                Hidden(system, b, "B");
                board.SetSide(Zone.Left, true);
            });

            Check.Run("agrandie puis rangée, et réduite puis reprise, une fenêtre va droit à sa place", () =>
            {
                system.Maximize(a.Handle);
                Settle();
                board.Capture();
                board.JumpTo(Zone.Down);
                Settle();
                Check.True(!system.IsMaximized(a.Handle), "encore agrandie");
                Hidden(system, a, "A");
                board.JumpTo(Zone.Center);
                Settle();
                Check.True(system.IsMaximized(a.Handle), "A devrait être agrandie");

                board.Remove(entryA);
                Settle();
                ShowWindow(a.Handle, 6); // réduire
                Settle();
                Check.True(system.IsMinimized(a.Handle), "A non réduite");
                entryA = board.Add(a, Zone.Center);
                Settle();
                Check.True(!system.IsMinimized(a.Handle), "encore réduite");
                Near(entryA.Rect.ToPixels(area), system.GetBounds(a.Handle), "A");
                board.Clear();
                Settle();
                Near(originals[a.Handle], system.GetBounds(a.Handle), "A rendue à sa place d'avant");
            });

            Check.Run("en quittant, les fenêtres retrouvent leur place", () =>
            {
                entryA = board.Add(a, Zone.Center);
                board.Add(b, Zone.Left);
                Settle();
                board.RestoreAll();
                Settle();
                Near(originals[a.Handle], system.GetBounds(a.Handle), "A");
                Near(originals[b.Handle], system.GetBounds(b.Handle), "B");
            });

            Check.Run("réduite, elle est rouverte à sa place quand on revient sur son écran", () =>
            {
                board.JumpTo(Zone.Center);
                board.Move(entryA, Zone.Center, placeA);
                Settle();
                ShowWindow(a.Handle, 6); // réduire
                Settle();
                board.Refresh();
                Check.True(system.IsMinimized(a.Handle), "rouverte sans raison");
                board.GlideTo(Zone.Left);
                Glide(board);
                Check.True(system.IsMinimized(a.Handle), "rouverte en partant");
                board.GlideTo(Zone.Center);
                Glide(board);
                Settle();
                Check.True(!system.IsMinimized(a.Handle), "encore réduite");
                Near(View(placeA), system.GetBounds(a.Handle), "A");
            });

            foreach (var option in new[] { "--polite", "--deaf" })
            Check.Run($"une application qui se cache près de l'horloge est quittée, elle et ses assistants ({option})", () =>
            {
                var tray = dummies.Open("Essai D", "--tray", option);
                var entry = board.Add(tray, Zone.Center);
                Settle();
                var family = ProcessTree.Snapshot().FamilyOf(tray.ProcessId).Where(id => id != tray.ProcessId).ToList();
                var names = family.ToDictionary(id => id, id => ProcessTree.Snapshot().NameOf(id));
                Check.Equal(1, names.Values.Count(name => name.Equals("ping", StringComparison.OrdinalIgnoreCase)), "programme étranger");
                Check.Equal(1, names.Values.Count(name => name == "Boussole.Tests"), "assistant");

                var questions = 0;
                var queue = new CloseQueue(board, system, app =>
                {
                    questions++;
                    return true;
                });
                Check.Equal(CloseResult.Started, queue.Close(entry), "réponse");
                var watch = Stopwatch.StartNew();
                while (queue.Busy && watch.Elapsed.TotalSeconds < 15)
                {
                    Thread.Sleep(100);
                    queue.Tick();
                }
                Check.True(!board.Config.Windows.Contains(entry), "case restée");
                Check.Equal(1, questions, "questions");
                Check.True(dummies.Exited(tray), "tourne encore");
                Settle();
                var left = ProcessTree.Snapshot();
                foreach (var (id, name) in names)
                {
                    var alive = left.NameOf(id) == name;
                    if (name.Equals("ping", StringComparison.OrdinalIgnoreCase))
                    {
                        Check.True(alive, "un autre programme a été arrêté");
                        Process.GetProcessById(id).Kill();
                    }
                    else if (name == "Boussole.Tests") Check.True(!alive, "assistant encore là");
                }
            });

            Check.Run("l'Explorateur et les navigateurs ne sont jamais arrêtés", () =>
            {
                foreach (var window in system.ListWindows().Where(w => WindowMatcher.Browsers.Contains(w.ProcessName) || w.ProcessName == "explorer"))
                    Check.True(system.AppOf(window.Handle) is null, window.ProcessName);
                Check.True(system.AppOf(GetShellWindow()) is null, "le Bureau");
            });

            Check.Run("fermer depuis le plan ferme l'application", () =>
            {
                board.Close(entryA);
                Check.True(dummies.Exited(a), "la fenêtre A est toujours ouverte");
            });

            Check.Run("le rattrapage ramène une fenêtre perdue hors écran", () =>
            {
                system.Park(b.Handle);
                Settle();
                Hidden(system, b, "B");
                // Limité aux fenêtres d'essai : les vôtres ne doivent pas bouger.
                Check.True(system.Rescue(w => w.Title.StartsWith("Essai ")) >= 1, "rien à rattraper");
                Settle();
                Check.True(system.IsOnScreen(system.GetBounds(b.Handle)), "B toujours hors écran");
            });
        }
        finally
        {
            board.RestoreAll();
        }
    }

    private static void Settle() => Thread.Sleep(700);

    private static void Tap(Board board, Direction direction)
    {
        board.Press(direction);
        board.Release();
        Glide(board);
    }

    private static void Glide(Board board, Action? eachFrame = null)
    {
        var watch = Stopwatch.StartNew();
        var last = 0.0;
        while (watch.Elapsed.TotalSeconds < 5)
        {
            Thread.Sleep(15);
            var now = watch.Elapsed.TotalSeconds;
            var moving = board.Advance(Math.Min(now - last, 0.05));
            last = now;
            eachFrame?.Invoke();
            if (!moving) break;
        }
        Settle();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetShellWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
}
