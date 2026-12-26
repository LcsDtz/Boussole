using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Boussole.Setup;

/// <summary>Le module pour Stream Deck, rangé dans Boussole. C'est le logiciel d'Elgato qui l'installe.</summary>
internal static class StreamDeck
{
    public const string Download = "https://www.elgato.com/downloads";
    private const string File = "Boussole.streamDeckPlugin";

    /// <summary>Le logiciel Stream Deck est là s'il sait ouvrir les modules.</summary>
    public static bool IsPresent
    {
        get
        {
            using var key = Registry.ClassesRoot.OpenSubKey(Path.GetExtension(File));
            return key is not null;
        }
    }

    /// <summary>Copie le module dans un dossier et rend son chemin.</summary>
    public static string Extract(string folder)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, File);
        using var module = typeof(StreamDeck).Assembly.GetManifestResourceStream(File)
            ?? throw new FileNotFoundException("Le module Stream Deck manque dans cette version de Boussole.", File);
        using var output = System.IO.File.Create(file);
        module.CopyTo(output);
        return file;
    }

    /// <summary>Le logiciel Stream Deck s'ouvre et demande lui-même confirmation.</summary>
    public static void Install() =>
        Process.Start(new ProcessStartInfo(Extract(Path.Combine(Path.GetTempPath(), "Boussole"))) { UseShellExecute = true })?.Dispose();
}