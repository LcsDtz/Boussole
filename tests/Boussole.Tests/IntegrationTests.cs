using System.Diagnostics;
using Boussole.Core;
using Boussole.Native;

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
        var processes = new List<Process>();
        var system = new Win32WindowSystem();
        var config = new AppConfig();
        var board = new Board(system, config);
        try
        {
            var a = Open(processes, system, "Essai A");
            var b = Open(processes, system, "Essai B");
            var c = Open(processes, system, "Essai C", "--sound");
            var originals = new[] { a, b, c }.ToDictionary(w => w.Handle, w => system.GetBounds(w.Handle));
            WindowEntry entryA = null!, entryB = null!, entryC = null!;

            Check.Run("les fenêtres ajoutées vont dans leur case, ou hors de tous les écrans", () =>
            {
                entryA = board.Add(a, Zone.Center);
                entryB = board.Add(b, Zone.Left);
                entryC = board.Add(c, Zone.Down);
                Settle();
                Near(Slots.Rect(Slot.BigRight).ToPixels(system.WorkArea), system.GetBounds(a.Handle), "A");
                Hidden(system, b, "B");
                Hidden(system, c, "C");
            });

            Check.Run("changer de zone échange les fenêtres", () =>
            {
                board.Move(Direction.Left);
                Settle();
                Near(system.WorkArea, system.GetBounds(b.Handle), "B");
                Hidden(system, a, "A");
            });

            Check.Run("une position choisie à la main est retrouvée", () =>
            {
                var area = system.WorkArea;
                var chosen = new PixelRect(area.X + 120, area.Y + 90, 900, 600);
                system.Place(b.Handle, chosen, false);
                Settle();
                board.Move(Direction.Right);
                Settle();
                Hidden(system, b, "B");
                board.Move(Direction.Left);
                Settle();
                Near(chosen, system.GetBounds(b.Handle), "B");
                Check.Equal(Slot.Custom, entryB.Slot, "case");
            });

            Check.Run("une fenêtre agrandie le reste en revenant", () =>
            {
                system.Place(b.Handle, system.GetBounds(b.Handle), true);
                Settle();
                board.Move(Direction.Right);
                Settle();
                Hidden(system, b, "B");
                board.Move(Direction.Left);
                Settle();
                Check.True(system.IsMaximized(b.Handle), "B devrait être agrandie");
            });

            Check.Run("activer une fenêtre rangée mène à sa zone", () =>
            {
                Settle();
                board.HandleActivated(c.Handle);
                Settle();
                Check.Equal(Zone.Down, board.Current, "zone");
                Near(system.WorkArea, system.GetBounds(c.Handle), "C");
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

            Check.Run("en quittant, les fenêtres retrouvent leur place", () =>
            {
                board.RestoreAll();
                Settle();
                Near(originals[a.Handle], system.GetBounds(a.Handle), "A");
                Near(originals[b.Handle], system.GetBounds(b.Handle), "B");
                Near(originals[c.Handle], system.GetBounds(c.Handle), "C");
            });

            Check.Run("fermer depuis le plan ferme l'application", () =>
            {
                board.Close(entryA);
                Check.True(processes[0].WaitForExit(5000), "la fenêtre A est toujours ouverte");
            });

            Check.Run("le rattrapage ramène une fenêtre perdue hors écran", () =>
            {
                system.Park(b.Handle);
                Settle();
                Hidden(system, b, "B");
                Check.True(system.Rescue() >= 1, "rien à rattraper");
                Settle();
                Check.True(system.IsOnScreen(system.GetBounds(b.Handle)), "B toujours hors écran");
            });
        }
        finally
        {
            foreach (var process in processes.Where(p => !p.HasExited)) process.Kill();
        }
    }

    private static WindowInfo Open(List<Process> processes, Win32WindowSystem system, string title, params string[] options)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--dummy");
        start.ArgumentList.Add(title);
        foreach (var option in options) start.ArgumentList.Add(option);
        var process = Process.Start(start)!;
        processes.Add(process);

        for (var i = 0; i < 100; i++)
        {
            Thread.Sleep(100);
            var window = system.ListWindows().FirstOrDefault(w => w.ProcessId == process.Id && w.Title == title);
            if (window is null) continue;
            Thread.Sleep(600);
            return window;
        }
        throw new InvalidOperationException($"La fenêtre {title} n'est pas apparue.");
    }

    private static void Settle() => Thread.Sleep(700);

    private static void Near(PixelRect expected, PixelRect actual, string what) =>
        Check.True(expected.IsCloseTo(actual, 3), $"{what} : attendu {expected}, obtenu {actual}");

    private static void Hidden(Win32WindowSystem system, WindowInfo window, string what)
    {
        var bounds = system.GetBounds(window.Handle);
        var visible = Win32WindowSystem.Screens().Any(s =>
            bounds.X < s.Bounds.Right && s.Bounds.X < bounds.Right &&
            bounds.Y < s.Bounds.Bottom && s.Bounds.Y < bounds.Bottom);
        Check.True(!visible, $"{what} visible sur un écran : {bounds}");
    }
}
