using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows;
using Boussole.Native;

namespace Boussole.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--dummy", var title, .. var options])
        {
            ShowDummy(title, options);
            return 0;
        }

        // Un assistant sans fenêtre, comme en ont Discord ou Steam.
        if (args is ["--helper"])
        {
            Thread.Sleep(60_000);
            return 0;
        }

        // Diagnostic : « --audio <pid> » affiche le volume d'une application.
        if (args is ["--audio", var id])
        {
            var state = new AudioMixer().Read([int.Parse(id)]).Values.FirstOrDefault();
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "boussole-audio.txt"),
                state is null ? "aucune" : $"{Math.Round(state.Volume * 100)} {state.Muted}");
            return 0;
        }

        // Pour lancer plusieurs séries à la fois : une seule fait les essais de logique.
        if (!args.Contains("--no-logic"))
        {
            UnitTests.Run();
            SceneTests.Run();
            TabSoundTests.Logic();
            UpdateTests.Run();
            StreamDeckTests.Run();
        }
        // Ouvre un Chrome jetable à deux profils (environ une minute).
        if (args.Contains("--chrome")) ChromeTests.Run();
        if (Array.IndexOf(args, "--tabs") is >= 0 and var at) TabSoundTests.Run(at + 1 < args.Length ? args[at + 1] : "");
        if (args.Contains("--windows"))
        {
            IntegrationTests.Run();
            // « --capture <fichier.png> » enregistre l'image de la carte pendant les essais.
            var index = Array.IndexOf(args, "--capture");
            UiTests.Run(index >= 0 && index + 1 < args.Length ? args[index + 1] : null);
        }
        return Check.Summary();
    }

    /// <summary>Une fenêtre ordinaire servant de cobaye.</summary>
    private static void ShowDummy(string title, string[] options)
    {
        var window = new Window
        {
            Title = title,
            Width = 520,
            Height = 360,
            Left = 140 + 60 * (title[^1] - 'A'),
            Top = 120 + 60 * (title[^1] - 'A'),
        };
        SoundPlayer? player = null;
        if (options.Contains("--tray"))
        {
            // Comme Discord : fermer la fenêtre la cache, et le programme continue avec son assistant.
            window.Closing += (_, e) =>
            {
                e.Cancel = true;
                window.Hide();
            };
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--helper"]) { UseShellExecute = false });
            // Un tout autre programme, lancé depuis celui-ci : il ne doit pas être arrêté avec lui.
            Process.Start(new ProcessStartInfo("ping.exe", ["-n", "60", "127.0.0.1"]) { UseShellExecute = false, CreateNoWindow = true });
        }
        if (options.Contains("--sound"))
        {
            // Une seconde de silence en boucle suffit à créer une session audio.
            player = new SoundPlayer(SilentWave());
            player.PlayLooping();
        }
        var app = new Application();
        // Sourde aux demandes de Windows : il faudra l'arrêter.
        if (options.Contains("--deaf")) app.SessionEnding += (_, e) => e.Cancel = true;
        app.Run(window);
        player?.Stop();
    }

    private static MemoryStream SilentWave()
    {
        const int rate = 8000;
        const int bytes = rate * 2;
        var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        writer.Write(new byte[bytes]);
        stream.Position = 0;
        return stream;
    }
}
