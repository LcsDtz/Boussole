using System.Windows.Media;
using Boussole.Core;

namespace Boussole.Native;

/// <summary>Les fenêtres et les écrans, vus par l'application. Remplacé par un faux bureau pour la démonstration.</summary>
public interface IDesktop : IWindowSystem
{
    /// <summary>L'écran du plan.</summary>
    ScreenInfo Screen { get; }

    IReadOnlyList<ScreenInfo> AllScreens { get; }

    string TitleOf(nint handle);
    int ProcessIdOf(nint handle);
    bool IsShown(nint handle);

    /// <summary>L'icône d'une fenêtre ouverte, et le nom sous lequel on connaît son application.</summary>
    ImageSource? IconOf(nint handle);
    string AppNameOf(nint handle, string processName);

    /// <summary>La même chose pour une application fermée, d'après son programme.</summary>
    ImageSource? IconOfFile(string? path);
    string AppNameOfFile(string? path, string processName);
}
