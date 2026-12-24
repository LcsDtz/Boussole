using System.Windows;
using Boussole.Core;
using Boussole.Native;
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
            MessageBox.Show("Boussole est déjà lancée : Ctrl+Alt+Fin affiche sa carte.", "Boussole");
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

        window.Show();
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
