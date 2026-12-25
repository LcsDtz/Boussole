using System.Runtime.InteropServices;
using System.Text;

namespace Boussole.Native;

/// <summary>Qui est derrière une fenêtre : son identifiant pour la barre des tâches, son programme, sa commande.</summary>
internal static class AppIdentity
{
    private const uint QueryLimited = 0x1000;

    /// <summary>AppUserModelID posé sur la fenêtre ; Chrome et Edge en donnent un par profil.</summary>
    public static string OfWindow(nint window) => Property(window, 5);

    /// <summary>La commande que la fenêtre propose pour se rouvrir depuis la barre des tâches.</summary>
    public static string RelaunchOfWindow(nint window) => Property(window, 2);

    /// <summary>Identifiant d'une application du Microsoft Store, sinon rien.</summary>
    public static string? PackageOf(int processId) => WithProcess(processId, process =>
    {
        var length = 512u;
        var text = new StringBuilder((int)length);
        return GetApplicationUserModelId(process, ref length, text) == 0 ? text.ToString() : null;
    });

    public static string? PathOf(int processId) => WithProcess(processId, process =>
    {
        var length = 1024u;
        var text = new StringBuilder((int)length);
        return QueryFullProcessImageName(process, 0, text, ref length) ? text.ToString() : null;
    });

    public static string? CommandLineOf(int processId) => WithProcess(processId, process =>
    {
        const int CommandLineInformation = 60;
        var buffer = Marshal.AllocHGlobal(65536);
        try
        {
            if (NtQueryInformationProcess(process, CommandLineInformation, buffer, 65536, out _) != 0) return null;
            var text = Marshal.PtrToStructure<UnicodeString>(buffer);
            return Marshal.PtrToStringUni(text.Buffer, text.Length / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    });

    /// <summary>Découpe une ligne de commande comme Windows le fait.</summary>
    public static IReadOnlyList<string> Split(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return [];
        var list = CommandLineToArgvW(commandLine, out var count);
        if (list == 0) return [];
        try
        {
            return Enumerable.Range(0, count)
                .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size))!)
                .ToList();
        }
        finally
        {
            LocalFree(list);
        }
    }

    private static string? WithProcess(int processId, Func<nint, string?> read)
    {
        // Ce droit réduit est accordé même pour une application lancée en administrateur.
        var process = OpenProcess(QueryLimited, false, processId);
        if (process == 0) return null;
        try
        {
            return read(process);
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static string Property(nint window, int id)
    {
        var interfaceId = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref interfaceId, out var store) != 0) return "";
        try
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id };
            if (store.GetValue(ref key, out var value) != 0) return "";
            try
            {
                const ushort Text = 31; // VT_LPWSTR
                return value.Type == Text ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public nint Pointer, Pointer2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public nint Buffer;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window, ref Guid iid, out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern nint CommandLineToArgvW(string line, out int count);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(nint process, ref uint length, StringBuilder id);
    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(nint process, int information, nint buffer, int size, out int needed);
}
