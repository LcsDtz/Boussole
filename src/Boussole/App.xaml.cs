using System.IO;
using System.Windows;
using System.Windows.Threading;
using Boussole.Core;
using Boussole.Native;
using Boussole.Setup;
using Boussole.UI;

namespace Boussole;

public partial class App : Application
{
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--rescue"))
        {
            var count = new Win32WindowSystem().Rescue();
            MessageBox.Show($"{count} fenêtre(s) ramenée(s) à l'écran.", "Boussole");
            Shutdown();
            return;
        }

        // Deux Boussole se disputeraient les mêmes fenêtres. « --replace » attend que l'ancienne soit fermée.
        _instance = new Mutex(false, @"Local\Boussole.Instance");
        if (!Acquire(_instance, e.Args.Contains("--replace") ? 10_000 : 0))
        {
            MessageBox.Show(e.Args.Contains("--uninstall")
                ? "Ferme d'abord Boussole, puis relance la désinstallation."
                : "Boussole est déjà lancée : Ctrl+Alt+Fin affiche sa carte.", "Boussole");
            Shutdown();
            return;
        }

        if (e.Args.Contains("--uninstall"))
        {
            Uninstall();
            Shutdown();
            return;
        }

        var index = Array.IndexOf(e.Args, "--config");
        var path = index >= 0 && index + 1 < e.Args.Length ? e.Args[index + 1] : ConfigStore.DefaultPath;

        var window = new MainWindow(path);
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        // Quoi qu'il arrive, aucune fenêtre ne doit rester hors écran.
        DispatcherUnhandledException += (_, failure) =>
        {
            window.ReleaseWindows();
            MessageBox.Show($"Boussole a rencontré une erreur et va se fermer.\n\n{failure.Exception.Message}", "Boussole");
            failure.Handled = true;
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => window.ReleaseWindows();
        SessionEnding += (_, _) => window.ReleaseWindows();

        // Au démarrage de Windows, Boussole attend dans la barre des tâches.
        var minimized = e.Args.Contains("--minimized");
        if (minimized) window.WindowState = WindowState.Minimized;
        window.Show();
        if (!minimized && !window.Welcomed) window.Dispatcher.BeginInvoke(window.ShowWelcome, DispatcherPriority.ApplicationIdle);
    }

    private static void Uninstall()
    {
        var places = InstallPlaces.Usual;
        if (MessageBox.Show("Désinstaller Boussole ?", "Boussole", MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes) return;
        var forget = MessageBox.Show("Effacer aussi tes scènes et tes réglages ?", "Boussole",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        Installer.Unregister(places);
        if (forget) File.Delete(ConfigStore.DefaultPath);
        MessageBox.Show("Boussole est désinstallée.", "Boussole");
        Installer.RemoveProgramAfterExit(places);
    }

    private static bool Acquire(Mutex mutex, int timeoutMs)
    {
        try
        {
            return mutex.WaitOne(timeoutMs);
        }
        catch (AbandonedMutexException)
        {
            return true; // la précédente s'est arrêtée brutalement
        }
    }
}
