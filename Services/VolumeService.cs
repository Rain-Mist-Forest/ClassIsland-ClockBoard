using System.Runtime.InteropServices;

namespace ClockBoard.Services;

/// <summary>
/// 系统主音量控制（CoreAudio）。看板打开时压到指定百分比，关闭时还原原值。
/// 考试/晚自习要安静，但绝不能把用户原本的音量弄丢。
/// </summary>
public static class VolumeService
{
    private static float? _original;

    /// <summary>记下当前音量并压到 percent；已经压过就不覆盖原值。</summary>
    public static void LowerTo(int percent)
    {
        try
        {
            var ep = GetEndpoint();
            if (ep is null) return;
            if (ep.GetMasterVolumeLevelScalar(out var cur) == 0) _original ??= cur;
            ep.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, Guid.Empty);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 调音量失败: {ex.Message}");
        }
    }

    /// <summary>还原到打开看板之前的音量。</summary>
    public static void Restore()
    {
        try
        {
            if (_original is null) return;
            var ep = GetEndpoint();
            if (ep is not null) ep.SetMasterVolumeLevelScalar(_original.Value, Guid.Empty);
            _original = null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 还原音量失败: {ex.Message}");
        }
    }

    private static IAudioEndpointVolume? GetEndpoint()
    {
        object? obj = null;
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out var device) != 0)
                return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out obj) != 0)
                return null;
            return obj as IAudioEndpointVolume;
        }
        catch
        {
            return null;
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object interfacePtr);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out int count);
        int SetMasterVolumeLevel(float level, Guid eventContext);
        int SetMasterVolumeLevelScalar(float level, Guid eventContext);
        int GetMasterVolumeLevel(out float level);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float level, Guid eventContext);
        int SetChannelVolumeLevelScalar(uint channel, float level, Guid eventContext);
        int GetChannelVolumeLevel(uint channel, out float level);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid eventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        int GetVolumeStepInfo(out uint step, out uint stepCount);
        int VolumeStepUp(Guid eventContext);
        int VolumeStepDown(Guid eventContext);
        int QueryHardwareSupport(out uint mask);
        int GetVolumeRange(out float min, out float max, out float increment);
    }
}
