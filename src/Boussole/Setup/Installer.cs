using System.Diagnostics;
using System.IO;
using Boussole.Native;
using Microsoft.Win32;

namespace Boussole.Setup;

/// <summary>Où s'installe Boussole. Remplacé par des dossiers d'essai dans les tests.</summary>
public sealed record InstallPlaces(string Folder, string StartMenu, string Desktop, string RegistryRoot)
{
    public static InstallPlaces Usual => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Boussole"),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        @"Software\Microsoft\Windows\CurrentVersion");

    public string Program => Path.Combine(Folder, "Boussole.exe");
    public string MenuShortcut => Path.Combine(StartMenu, "Boussole.lnk");
    public string DesktopShortcut => Path.Combine(Desktop, "Boussole.lnk");
    public string UninstallKey => RegistryRoot + @"\Uninstall\Boussole";
    public string RunKey => RegistryRoot + @"\Run";
}

/// <summary>
/// Installation pour l'utilisateur courant, sans droits d'administrateur : le programme dans son dossier, des
/// raccourcis, et l'entrée qui permet de le désinstaller depuis les Paramètres de Windows.
/// </summary>
public static class Installer
{
    /// <summary>Seul un Boussole.exe d'un seul fichier peut être copié tel quel.</summary>
#pragma warning disable IL3000 // l'emplacement vide est justement ce qu'on cherche à savoir
    public static bool CanInstall => string.IsNullOrEmpty(typeof(Installer).Assembly.Location);
#pragma warning restore IL3000

    public static bool IsInstalledCopy(InstallPlaces places, string? program) =>
        program is not null && Path.GetFullPath(program).Equals(Path.GetFullPath(places.Program), StringComparison.OrdinalIgnoreCase);

    public static bool Exists(InstallPlaces places) => File.Exists(places.Program);

    public static void Install(InstallPlaces places, string source, bool desktop, bool startWithWindows, string version)
    {
        Directory.CreateDirectory(places.Folder);
        if (!IsInstalledCopy(places, source)) File.Copy(source, places.Program, overwrite: true);

        Directory.CreateDirectory(places.StartMenu);
        ShellShortcut.Create(places.MenuShortcut, places.Program, description: "Range tes fenêtres sur cinq écrans");
        if (desktop) ShellShortcut.Create(places.DesktopShortcut, places.Program, description: "Range tes fenêtres sur cinq écrans");

        using (var run = Registry.CurrentUser.CreateSubKey(places.RunKey))
        {
            if (startWithWindows) run.SetValue("Boussole", $"\"{places.Program}\" --minimized");
            else run.DeleteValue("Boussole", throwOnMissingValue: false);
        }

        using var entry = Registry.CurrentUser.CreateSubKey(places.UninstallKey);
        entry.SetValue("DisplayName", "Boussole");
        entry.SetValue("DisplayVersion", version);
        entry.SetValue("DisplayIcon", places.Program);
        entry.SetValue("InstallLocation", places.Folder);
        entry.SetValue("UninstallString", $"\"{places.Program}\" --uninstall");
        entry.SetValue("NoModify", 1, RegistryValueKind.DWord);
        entry.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        entry.SetValue("EstimatedSize", (int)(new FileInfo(places.Program).Length / 1024), RegistryValueKind.DWord);
    }

    /// <summary>Après une mise à jour, les Paramètres de Windows doivent afficher la bonne version.</summary>
    public static void RefreshVersion(InstallPlaces places, string version)
    {
        using var entry = Registry.CurrentUser.OpenSubKey(places.UninstallKey, writable: true);
        if (entry is not null && entry.GetValue("DisplayVersion") as string != version) entry.SetValue("DisplayVersion", version);
    }

    /// <summary>Retire raccourcis et inscriptions. Le programme, qui tourne encore, se supprime après.</summary>
    public static void Unregister(InstallPlaces places)
    {
        File.Delete(places.MenuShortcut);
        File.Delete(places.DesktopShortcut);
        using (var run = Registry.CurrentUser.OpenSubKey(places.RunKey, writable: true))
            run?.DeleteValue("Boussole", throwOnMissingValue: false);
        Registry.CurrentUser.DeleteSubKeyTree(places.UninstallKey, throwOnMissingSubKey: false);
    }

    /// <summary>Supprime le programme une fois Boussole fermée ; le dossier s'il est alors vide.</summary>
    public static void RemoveProgramAfterExit(InstallPlaces places)
    {
        var start = new ProcessStartInfo("cmd.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
            // Deux secondes d'attente, puis le seul fichier qu'on a posé.
            Arguments = $"/d /c ping 127.0.0.1 -n 3 >nul & del /q \"{places.Program}\" & rmdir \"{places.Folder}\"",
        };
        using var process = Process.Start(start);
    }
}
