using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

internal static class WindowIcons
{
    public static ImageSource? For(nint window)
    {
        if (window == 0) return null;
        // 2 = petite icône, 1 = grande ; on abandonne si l'application ne répond pas.
        SendMessageTimeout(window, WM_GETICON, 2, 0, 0x2, 100, out var icon);
        if (icon == 0) SendMessageTimeout(window, WM_GETICON, 1, 0, 0x2, 100, out icon);
        if (icon == 0) icon = GetClassLongPtr(window, -14);
        if (icon == 0) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception e) when (e is COMException or Win32Exception)
        {
            return null;
        }
    }
}
