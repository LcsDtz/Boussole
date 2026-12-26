using System.IO;
using System.Windows;

namespace Atelier;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "icone" when args.Length == 2:
                Icon.Write(Path.GetFullPath(args[1]));
                return 0;
            // Les deux tailles que demande le logiciel Stream Deck.
            case "module" when args.Length == 2:
                foreach (var (name, size) in new[] { ("boussole.png", 256), ("boussole@2x.png", 512) })
                    File.WriteAllBytes(Path.Combine(Path.GetFullPath(args[1]), name), Icon.Png(Icon.Render(size)));
                return 0;
            // Les images vont dans le premier dossier, les captures du README dans le second.
            case "demo" when args.Length == 3:
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var frames = new Film(Path.GetFullPath(args[1]), Path.GetFullPath(args[2])).Make();
                Console.WriteLine($"{frames} images à {Film.Fps} par seconde");
                app.Shutdown();
                return 0;
            default:
                Console.WriteLine("Atelier icone <fichier.ico>\nAtelier module <dossier des images>\nAtelier demo <dossier des images> <dossier des captures>");
                return 1;
        }
    }
}
