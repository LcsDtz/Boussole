using System.IO;
using System.Runtime.InteropServices;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

/// <summary>Photographie des processus : noms et liens de parenté.</summary>
public sealed class ProcessTree(IReadOnlyDictionary<int, (int Parent, string Name)> processes)
{
    public static ProcessTree Snapshot()
    {
        var result = new Dictionary<int, (int, string)>();
        var snapshot = CreateToolhelp32Snapshot(0x2 /* processus */, 0);
        if (snapshot == -1) return new ProcessTree(result);
        try
        {
            var entry = new PROCESSENTRY32 { Size = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (var more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
                result[(int)entry.ProcessId] = ((int)entry.ParentProcessId, Path.GetFileNameWithoutExtension(entry.ExeFile));
        }
        finally
        {
            CloseHandle(snapshot);
        }
        return new ProcessTree(result);
    }

    public int ParentOf(int processId) => processes.TryGetValue(processId, out var p) ? p.Parent : 0;

    /// <summary>Ce processus et tous ceux qu'il a lancés, directement ou non.</summary>
    public IReadOnlySet<int> FamilyOf(int processId)
    {
        var family = new HashSet<int> { processId };
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var (id, process) in processes)
                if (family.Contains(process.Parent) && family.Add(id)) grew = true;
        }
        return family;
    }

    public string NameOf(int processId) => processes.TryGetValue(processId, out var p) ? p.Name : "";

    /// <summary>
    /// Processus principal d'une application : on remonte tant que le parent est le même programme.
    /// Chrome, Discord ou Spotify produisent leur son depuis un processus enfant.
    /// </summary>
    public int RootOf(int processId)
    {
        var seen = new HashSet<int>();
        while (seen.Add(processId)
               && processes.TryGetValue(processId, out var process)
               && processes.TryGetValue(process.Parent, out var parent)
               && parent.Name.Equals(process.Name, StringComparison.OrdinalIgnoreCase))
        {
            processId = process.Parent;
        }
        return processId;
    }
}
