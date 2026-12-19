using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;

namespace Overspot;

// Core Audio COM interfaces in SDK vtable order. Only the leading slots needed here
// are declared. Unused slots preserve the positions of derived interface methods.
internal static class CoreAudio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    private interface IDevices
    {
        void EnumAudioEndpoints(int flow, uint mask, out IEndpoints endpoints);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    private interface IEndpoints
    {
        void GetCount(out uint count);
        void Item(uint index, out IEndpoint device);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    private interface IEndpoint
    {
        void Activate(ref Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object manager);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    private interface IManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        void GetSessionEnumerator(out ISessions sessions);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    private interface ISessions
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    private interface IControl2
    {
        void GetState(out int state);
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, nint context);
        void GetMasterVolume(out float level);
        void SetMute(int mute, nint context);
        void GetMute(out int mute);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    private interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
    }

    internal static MixerLevel? Exchange(MixerChange change) =>
        WithSpotify<MixerLevel?>(selected =>
        {
            MixerLevel? level = null;
            foreach (var volume in selected)
            {
                if (change.Muted is bool mute) volume.SetMute(mute ? 1 : 0, 0);
                volume.GetMute(out int muted);
                if (change.Percent is int percent && change.CanSetLevel(muted != 0))
                    volume.SetMasterVolume(MixerChange.Normalize(percent), 0);
                volume.GetMasterVolume(out float actual);
                level ??= new MixerLevel(MixerChange.Display(actual), muted != 0);
            }
            return level;
        });

    // Hold the session references on one MTA worker for a short interval. Reopen
    // periodically to follow device changes, never enumerate per sample.
    internal static bool SamplePeaks(CancellationToken token, Action<float> sample) =>
        WithSpotify<bool>(selected =>
        {
            var meters = selected.Where(v => v is IAudioMeterInformation)
                .Select(v => (Volume: v, Meter: (IAudioMeterInformation)v)).ToArray();
            if (meters.Length == 0) return false;
            long deadline = Environment.TickCount64 + 2700;
            while (!token.IsCancellationRequested && Environment.TickCount64 < deadline)
            {
                float peak = 0;
                foreach (var pair in meters)
                {
                    pair.Volume.GetMute(out int muted);
                    if (muted != 0) continue;
                    pair.Volume.GetMasterVolume(out float volume);
                    if (volume <= 0) continue;
                    pair.Meter.GetPeakValue(out float value);
                    if (float.IsFinite(value)) peak = Math.Max(peak, value);
                }
                sample(peak);
                if (token.WaitHandle.WaitOne(16)) break;
            }
            return true;
        });

    // Both volume and motion use the same PID and session ownership policy.
    private static T WithSpotify<T>(Func<ISimpleAudioVolume[], T> use)
    {
        var ids = new HashSet<uint>();
        foreach (var process in Process.GetProcessesByName("Spotify"))
        {
            using (process) ids.Add((uint)process.Id);
        }
        if (ids.Count == 0) return default!;
        var owned = new Stack<object>();
        var candidates = new List<(ISimpleAudioVolume Volume, bool Active)>();
        try
        {
            var devices = (IDevices)new DeviceEnumerator();
            owned.Push(devices);
            devices.EnumAudioEndpoints(0, 1, out var outputs); // eRender, DEVICE_STATE_ACTIVE
            owned.Push(outputs);
            outputs.GetCount(out uint count);
            for (uint deviceIndex = 0; deviceIndex < count; deviceIndex++)
            {
                try
                {
                    outputs.Item(deviceIndex, out var endpoint);
                    owned.Push(endpoint);
                    Guid iid = typeof(IManager2).GUID;
                    endpoint.Activate(ref iid, 23, 0, out var manager); // CLSCTX_ALL
                    owned.Push(manager);
                    ((IManager2)manager).GetSessionEnumerator(out var sessions);
                    owned.Push(sessions);
                    sessions.GetCount(out int total);
                    for (int i = 0; i < total; i++)
                    {
                        try
                        {
                            sessions.GetSession(i, out var raw);
                            owned.Push(raw);
                            if (raw is not IControl2 session) continue;
                            int result = session.GetProcessId(out var pid);
                            if (result != 0 || !ids.Contains(pid)) continue;
                            session.GetState(out int state);
                            if (MixerRules.IsTarget(result, pid, state, ids) && raw is ISimpleAudioVolume volume)
                                candidates.Add((volume, state == 1));
                        }
                        catch (COMException) { /* Stream closed while enumerating. */ }
                    }
                }
                catch (COMException) { /* Disconnected device. Continue on other outputs. */ }
            }
            var selected = MixerRules.Select(candidates.Select(c => c.Active).ToArray());
            if (selected.Length == 0) return default!;
            return use(selected.Select(i => candidates[i].Volume).ToArray());
        }
        finally
        {
            while (owned.TryPop(out var item)) Marshal.ReleaseComObject(item);
        }
    }
}
