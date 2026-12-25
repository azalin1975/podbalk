using System.Runtime.InteropServices;

namespace Podbalk;

/// <summary>Zet het geluid zachter zolang de drager praat, net als op Ubuntu, en daarna weer terug.</summary>
sealed class Ducking
{
    const float Share = 0.3f;
    IAudioEndpointVolume? volume;
    float before, lowered;

    public void Start()
    {
        if (volume != null) return;
        Try(() =>
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Marshal.ThrowExceptionForHR(devices.GetDefaultAudioEndpoint(0, 1, out var device));   // uitvoer, multimedia
            var kind = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref kind, 23, IntPtr.Zero, out var found));   // CLSCTX_ALL
            var endpoint = (IAudioEndpointVolume)found;
            Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out before));
            Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(before * Share, IntPtr.Zero));
            Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out lowered));   // Windows rondt af
            volume = endpoint;
        });
    }

    /// <summary>Heeft iemand het volume intussen zelf veranderd, dan blijft dat zo.</summary>
    public void Stop()
    {
        if (volume is not { } endpoint) return;
        volume = null;
        Try(() =>
        {
            Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var now));
            if (Math.Abs(now - lowered) < 0.02f) Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(before, IntPtr.Zero));
        });
    }

    /// <summary>De geluidsuitgang kan net verdwenen zijn.</summary>
    static void Try(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is COMException or InvalidCastException or System.IO.IOException or UnauthorizedAccessException) { }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid kind, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    }

    /// <summary>De volgorde telt: Windows roept deze functies op hun plaats aan, niet op hun naam.</summary>
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float level, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    }
}
