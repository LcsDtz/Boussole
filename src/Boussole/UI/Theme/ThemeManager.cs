using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Boussole.Core;
using Microsoft.Win32;

namespace Boussole.UI;

/// <summary>La palette claire ou sombre, appliquée à toute l'application et à ses barres de titre.</summary>
internal static class ThemeManager
{
    private static ResourceDictionary? _controls;
    private static ResourceDictionary? _palette;

    public static bool Dark { get; private set; }

    public static void Apply(Appearance appearance)
    {
        var resources = Application.Current.Resources.MergedDictionaries;
        Dark = appearance == Appearance.Dark || (appearance == Appearance.Auto && WindowsPrefersDark());

        if (_palette is not null) resources.Remove(_palette);
        _palette = Load(Dark ? "Dark" : "Light");
        resources.Insert(0, _palette);
        if (_controls is null || !resources.Contains(_controls)) resources.Add(_controls = Load("Controls"));

        foreach (Window window in Application.Current.Windows) TitleBar(window);
    }

    /// <summary>Donne à une fenêtre le fond, la police et la barre de titre du thème.</summary>
    public static void Dress(Window window)
    {
        window.SetResourceReference(Control.BackgroundProperty, "Bg");
        window.SetResourceReference(Control.ForegroundProperty, "Text");
        window.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        window.FontSize = 13;
        window.UseLayoutRounding = true;
        window.SourceInitialized += (_, _) => TitleBar(window);
    }

    private static ResourceDictionary Load(string name) =>
        new() { Source = new Uri($"pack://application:,,,/Boussole;component/UI/Theme/{name}.xaml") };

    private static bool WindowsPrefersDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    private static void TitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || window.WindowStyle == WindowStyle.None) return;
        const int UseDarkMode = 20, CaptionColor = 35;
        var dark = Dark ? 1 : 0;
        DwmSetWindowAttribute(handle, UseDarkMode, ref dark, sizeof(int));
        // Windows 11 peint la barre de la couleur du fond ; les versions plus anciennes ignorent la demande.
        if (window.TryFindResource("Bg") is SolidColorBrush { Color: var color })
        {
            var value = color.R | (color.G << 8) | (color.B << 16);
            DwmSetWindowAttribute(handle, CaptionColor, ref value, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
