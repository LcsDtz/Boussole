namespace Boussole.Core;

public sealed record WindowInfo(
    nint Handle, string Title, string ProcessName, string ClassName, int ProcessId, string AppId = "");

/// <summary>Ce que le plan attend de Windows. Remplacé par un faux dans les tests.</summary>
public interface IWindowSystem
{
    /// <summary>Fenêtres d'application ouvertes, hors Boussole.</summary>
    IReadOnlyList<WindowInfo> ListWindows();

    /// <summary>Zone utile (sans la barre des tâches) de l'écran choisi.</summary>
    PixelRect WorkArea { get; }

    /// <summary>Vrai si le centre du rectangle tombe sur un des écrans.</summary>
    bool IsOnScreen(PixelRect rect);

    /// <summary>Vrai si au moins un bout de la fenêtre est sur un écran.</summary>
    bool IsShowing(nint handle);

    /// <summary>Vrai si le centre du rectangle tombe sur un autre écran que celui du plan.</summary>
    bool IsOnOtherScreen(PixelRect rect);

    /// <summary>Vrai si le pointeur de la souris est sur un bout visible de cette fenêtre.</summary>
    bool IsUnderPointer(nint handle);

    nint Foreground { get; }
    nint RootOwner(nint handle);
    bool Exists(nint handle);
    bool IsVisible(nint handle);
    bool IsMinimized(nint handle);
    bool IsMaximized(nint handle);

    /// <summary>Le cadre que l'on voit.</summary>
    PixelRect GetBounds(nint handle);

    /// <summary>Le rectangle de la fenêtre, bordures invisibles comprises.</summary>
    PixelRect GetOuterBounds(nint handle);

    /// <summary>
    /// Met le cadre visible de la fenêtre à cet endroit, même en partie hors de l'écran. Ce qui déborderait sur un
    /// autre écran est masqué, quand l'application le respecte : toutes ne le font pas.
    /// « settled » : position d'arrêt, à attendre ; sinon image d'un glissement.
    /// Faux si Windows refuse (fenêtre administrateur).
    /// </summary>
    bool Place(nint handle, PixelRect bounds, bool settled);

    /// <summary>Réajuste le masquage après un déplacement fait à la main.</summary>
    void UpdateClip(nint handle);

    /// <summary>Retire le masquage que nous avons posé.</summary>
    void Unclip(nint handle);

    void Maximize(nint handle);

    /// <summary>Rouvre une fenêtre réduite, là où elle était.</summary>
    void Unminimize(nint handle);

    /// <summary>Réduit la fenêtre dans la barre des tâches, sans toucher au clavier.</summary>
    void Minimize(nint handle);

    /// <summary>
    /// De quoi rouvrir cette application. « withPage » : lire aussi la page ouverte dans un navigateur
    /// (jamais en navigation privée).
    /// </summary>
    AppLaunch? DescribeLaunch(nint handle, bool withPage);

    /// <summary>Range la fenêtre hors de tous les écrans.</summary>
    bool Park(nint handle);

    /// <summary>Rend la fenêtre à un endroit, sans la rouvrir si elle est réduite.</summary>
    void Restore(nint handle, PixelRect bounds, bool maximized);

    /// <summary>Retire un masquage resté d'une session interrompue.</summary>
    void Recover(nint handle);

    /// <summary>Fait passer la fenêtre devant les autres, sans lui donner le clavier.</summary>
    void Raise(nint handle);

    void Focus(nint handle);
    void FocusDesktop();

    /// <summary>Demande à la fenêtre de se fermer, comme sa croix.</summary>
    void Close(nint handle);
}
