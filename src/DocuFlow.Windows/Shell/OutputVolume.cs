using System.Runtime.InteropServices;

namespace DocuFlow.Windows.Shell;

public readonly record struct VolumeState(int Percent, bool Muted);

public static class OutputVolume
{
    public static VolumeState? Read() => WithEndpoint(ReadEndpoint);

    public static VolumeState? Change(int steps, bool toggleMute = false, int stepPercent = 5) => WithEndpoint(endpoint =>
    {
        if (toggleMute)
        {
            Marshal.ThrowExceptionForHR(endpoint.GetMute(out bool muted));
            Marshal.ThrowExceptionForHR(endpoint.SetMute(!muted, IntPtr.Zero));
        }
        else if (steps != 0)
        {
            Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out float level));
            Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(Math.Clamp(level + steps * (stepPercent / 100f), 0, 1), IntPtr.Zero));
        }
        return ReadEndpoint(endpoint);
    });

    private static VolumeState ReadEndpoint(IAudioEndpointVolume endpoint)
    {
        Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out float level));
        Marshal.ThrowExceptionForHR(endpoint.GetMute(out bool muted));
        return new VolumeState((int)Math.Round(level * 100), muted);
    }

    public static bool? ReadMicrophoneMute() => WithEndpoint(ReadMute, capture: true);

    public static bool? SetMicrophoneMute(bool muted) => WithEndpoint(endpoint =>
    {
        if (ReadMute(endpoint) != muted)
            Marshal.ThrowExceptionForHR(endpoint.SetMute(muted, IntPtr.Zero));
        return ReadMute(endpoint);
    }, capture: true);

    private static bool ReadMute(IAudioEndpointVolume endpoint)
    {
        Marshal.ThrowExceptionForHR(endpoint.GetMute(out bool muted));
        return muted;
    }

    private static T? WithEndpoint<T>(Func<IAudioEndpointVolume, T> action, bool capture = false) where T : struct
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        object? endpoint = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            const int render = 0, input = 1, multimedia = 1, inProcess = 1;
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(capture ? input : render, multimedia, out device));
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, inProcess, IntPtr.Zero, out endpoint));
            return action((IAudioEndpointVolume)endpoint);
        }
        catch (COMException) { return null; }
        finally
        {
            if (endpoint is not null) Marshal.ReleaseComObject(endpoint);
            if (device is not null) Marshal.ReleaseComObject(device);
            if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
