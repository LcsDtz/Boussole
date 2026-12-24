namespace Boussole.Core;

public sealed record WindowInfo(nint Handle, string Title, string ProcessName, string ClassName, int ProcessId);

/// <summary>Ce que le plan attend de Windows. Remplacé par un faux dans les tests.</summary>
public interface IWindowSystem
{
    /// <summary>Fenêtres d'application ouvertes, hors Boussole.</summary>
    IReadOnlyList<WindowInfo> ListWindows();

    /// <summary>Zone utile (sans la barre des tâches) de l'écran choisi.</summary>
    PixelRect WorkArea { get; }

    /// <summary>Vrai si le centre du rectangle tombe sur un des écrans.</summary>
    bool IsOnScreen(PixelRect rect);

    nint Foreground { get; }
    nint RootOwner(nint handle);
    bool Exists(nint handle);
    bool IsVisible(nint handle);
    bool IsMinimized(nint handle);
    bool IsMaximized(nint handle);
    PixelRect GetBounds(nint handle);

    /// <summary>Affiche la fenêtre à l'endroit voulu. Faux si Windows refuse (fenêtre administrateur).</summary>
    bool Place(nint handle, PixelRect bounds, bool maximized);

    /// <summary>Range la fenêtre hors de tous les écrans.</summary>
    bool Park(nint handle);

    /// <summary>Rend la fenêtre à un endroit, sans la rouvrir si elle est réduite.</summary>
    void Restore(nint handle, PixelRect bounds, bool maximized);

    /// <summary>Fait passer la fenêtre devant les autres, sans lui donner le clavier.</summary>
    void Raise(nint handle);

    void Focus(nint handle);
    void FocusDesktop();

    /// <summary>Demande à la fenêtre de se fermer, comme sa croix.</summary>
    void Close(nint handle);
}
