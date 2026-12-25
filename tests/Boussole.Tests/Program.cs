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
            ShowDummy(title, options.Contains("--sound"));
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

        UnitTests.Run();
        SceneTests.Run();
        // Ouvre un Chrome jetable à deux profils (environ une minute).
        if (args.Contains("--chrome")) ChromeTests.Run();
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
    private static void ShowDummy(string title, bool sound)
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
        if (sound)
        {
            // Une seconde de silence en boucle suffit à créer une session audio.
            player = new SoundPlayer(SilentWave());
            player.PlayLooping();
        }
        new Application().Run(window);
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
