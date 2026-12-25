using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

internal static class WindowIcons
{
    /// <summary>L'icône d'un programme qui n'est pas ouvert.</summary>
    public static ImageSource? ForFile(string? path)
    {
        if (path is null || !File.Exists(path)) return null;
        var info = new FileInfoResult();
        const uint Icon = 0x100, Large = 0x0;
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<FileInfoResult>(), Icon | Large) == 0 || info.Icon == 0) return null;
        try
        {
            return From(info.Icon);
        }
        finally
        {
            DestroyIcon(info.Icon);
        }
    }

    public static ImageSource? For(nint window)
    {
        if (window == 0) return null;
        // 2 = petite icône, 1 = grande ; on abandonne si l'application ne répond pas.
        SendMessageTimeout(window, WM_GETICON, 2, 0, 0x2, 100, out var icon);
        if (icon == 0) SendMessageTimeout(window, WM_GETICON, 1, 0, 0x2, 100, out icon);
        if (icon == 0) icon = GetClassLongPtr(window, -14);
        return icon == 0 ? null : From(icon);
    }

    private static ImageSource? From(nint icon)
    {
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoResult
    {
        public nint Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, ref FileInfoResult info, uint size, uint flags);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
}
