using System.Runtime.InteropServices;

namespace Boussole.Native;

public sealed record AudioState(float Volume, bool Muted);

/// <summary>Volume par application : les mêmes réglages que le mélangeur de volume de Windows.</summary>
public sealed class AudioMixer
{
    /// <summary>État sonore de chaque application demandée ; absente si elle n'a encore émis aucun son.</summary>
    public Dictionary<int, AudioState> Read(IReadOnlyCollection<int> processIds)
    {
        var tree = ProcessTree.Snapshot();
        var result = new Dictionary<int, AudioState>();
        var sessions = new List<(int ProcessId, AudioState State)>();
        ForEachSession((processId, volume) =>
        {
            volume.GetMasterVolume(out var level);
            volume.GetMute(out var muted);
            sessions.Add((processId, new AudioState(level, muted)));
        });

        foreach (var processId in processIds)
        {
            var matching = Matching(tree, processId, sessions.Select(s => s.ProcessId));
            var session = sessions.FirstOrDefault(s => matching.Contains(s.ProcessId));
            if (session.State is not null) result[processId] = session.State;
        }
        return result;
    }

    public void SetVolume(int processId, float level)
    {
        var context = Guid.Empty;
        Apply(processId, volume => volume.SetMasterVolume(Math.Clamp(level, 0f, 1f), ref context));
    }

    public void SetMuted(int processId, bool muted)
    {
        var context = Guid.Empty;
        Apply(processId, volume => volume.SetMute(muted, ref context));
    }

    private void Apply(int processId, Action<ISimpleAudioVolume> change)
    {
        var tree = ProcessTree.Snapshot();
        var all = new List<int>();
        ForEachSession((id, _) => all.Add(id));
        var matching = Matching(tree, processId, all);
        ForEachSession((id, volume) =>
        {
            if (matching.Contains(id)) change(volume);
        });
    }

    // Seulement les processus de la même application : deux instances lancées séparément
    // gardent chacune leur volume, comme dans le mélangeur de Windows.
    internal static HashSet<int> Matching(ProcessTree tree, int processId, IEnumerable<int> sessionProcessIds)
    {
        var root = tree.RootOf(processId);
        return sessionProcessIds.Where(id => tree.RootOf(id) == root).ToHashSet();
    }

    // Parcourt toutes les sorties actives : un casque et des enceintes ont chacun leurs réglages.
    private static void ForEachSession(Action<int, ISimpleAudioVolume> action)
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
            if (enumerator.EnumAudioEndpoints(0 /* sorties */, 1 /* actives */, out var devices) != 0) return;
            devices.GetCount(out var deviceCount);
            for (uint i = 0; i < deviceCount; i++)
            {
                if (devices.Item(i, out var device) != 0) continue;
                var managerId = typeof(IAudioSessionManager2).GUID;
                if (device.Activate(ref managerId, 23 /* CLSCTX_ALL */, 0, out var activated) != 0) continue;
                if (((IAudioSessionManager2)activated).GetSessionEnumerator(out var sessions) != 0) continue;
                sessions.GetCount(out var sessionCount);
                for (var j = 0; j < sessionCount; j++)
                {
                    if (sessions.GetSession(j, out var session) != 0) continue;
                    var control = (IAudioSessionControl2)session;
                    control.GetProcessId(out var processId);
                    if (processId != 0) action((int)processId, (ISimpleAudioVolume)session);
                }
            }
        }
        catch (COMException)
        {
            // Aucun périphérique audio, ou débranché pendant la lecture : pas de réglage de son.
        }
    }

    // Interfaces Core Audio. Seules les méthodes utilisées sont nommées ; l'ordre doit rester celui de Windows.

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorClass;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(nint sessionId, int flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint sessionId, int flags, out nint volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out nint name);
        [PreserveSig] int SetDisplayName(nint name, nint context);
        [PreserveSig] int GetIconPath(out nint path);
        [PreserveSig] int SetIconPath(nint path, nint context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(nint grouping, nint context);
        [PreserveSig] int RegisterAudioSessionNotification(nint events);
        [PreserveSig] int UnregisterAudioSessionNotification(nint events);
        [PreserveSig] int GetSessionIdentifier(out nint id);
        [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
        [PreserveSig] int GetProcessId(out uint processId);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
