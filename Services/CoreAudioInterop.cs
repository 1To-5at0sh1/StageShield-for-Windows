using System.Runtime.InteropServices;
using StageShield.Models;

namespace StageShield.Services;

public enum EDataFlow { Render = 0, Capture = 1, All = 2 }
public enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid FmtId;
    public uint Pid;
}

[StructLayout(LayoutKind.Explicit)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort VariantType;
    [FieldOffset(8)] public IntPtr PointerValue;

    public string? GetString() => VariantType == 31 ? Marshal.PtrToStringUni(PointerValue) : null;
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(EDataFlow flow, uint stateMask, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow flow, ERole role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
    [PreserveSig] int Commit();
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid ctx);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
    [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint ch, float levelDb, ref Guid ctx);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
    [PreserveSig] int GetChannelVolumeLevel(uint ch, out float levelDb);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid ctx);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
    [PreserveSig] int VolumeStepUp(ref Guid ctx);
    [PreserveSig] int VolumeStepDown(ref Guid ctx);
    [PreserveSig] int QueryHardwareSupport(out uint mask);
    [PreserveSig] int GetVolumeRange(out float minDb, out float maxDb, out float incDb);
}

[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    [PreserveSig] int GetMixFormat(string id, IntPtr fmt);
    [PreserveSig] int GetDeviceFormat(string id, int def, IntPtr fmt);
    [PreserveSig] int ResetDeviceFormat(string id);
    [PreserveSig] int SetDeviceFormat(string id, IntPtr fmt, IntPtr mix);
    [PreserveSig] int GetProcessingPeriod(string id, int def, IntPtr p1, IntPtr p2);
    [PreserveSig] int SetProcessingPeriod(string id, IntPtr p1);
    [PreserveSig] int GetShareMode(string id, IntPtr mode);
    [PreserveSig] int SetShareMode(string id, IntPtr mode);
    [PreserveSig] int GetPropertyValue(string id, ref PropertyKey key, IntPtr val);
    [PreserveSig] int SetPropertyValue(string id, ref PropertyKey key, IntPtr val);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
    [PreserveSig] int SetEndpointVisibility(string id, int visible);
}

public static class CoreAudioController
{
    private static readonly Guid ClsidEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid ClsidPolicyConfig = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    private static readonly Guid IidEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    private static readonly PropertyKey FriendlyNameKey = new()
    {
        FmtId = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        Pid = 14
    };

    private static IMMDeviceEnumerator? CreateEnumerator()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidEnumerator);
            return type == null ? null : Activator.CreateInstance(type) as IMMDeviceEnumerator;
        }
        catch { return null; }
    }

    public static List<AudioDeviceInfo> ListDevices(EDataFlow flow)
    {
        var result = new List<AudioDeviceInfo>();
        var enumerator = CreateEnumerator();
        if (enumerator == null) return result;

        try
        {
            string defaultId = GetDefaultDeviceId(flow) ?? string.Empty;
            if (enumerator.EnumAudioEndpoints(flow, 0x00000001, out var collection) != 0) return result;
            collection.GetCount(out uint count);

            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0) continue;
                dev.GetId(out var id);
                string name = id;
                if (dev.OpenPropertyStore(0, out var store) == 0)
                {
                    var key = FriendlyNameKey;
                    if (store.GetValue(ref key, out var pv) == 0)
                        name = pv.GetString() ?? id;
                    Marshal.ReleaseComObject(store);
                }
                result.Add(new AudioDeviceInfo
                {
                    Id = id,
                    Name = name,
                    IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)
                });
                Marshal.ReleaseComObject(dev);
            }
            Marshal.ReleaseComObject(collection);
        }
        catch { }
        finally { Marshal.ReleaseComObject(enumerator); }
        return result;
    }

    public static string? GetDefaultDeviceId(EDataFlow flow)
    {
        var enumerator = CreateEnumerator();
        if (enumerator == null) return null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var dev) == 0)
            {
                dev.GetId(out var id);
                Marshal.ReleaseComObject(dev);
                return id;
            }
        }
        catch { }
        finally { Marshal.ReleaseComObject(enumerator); }
        return null;
    }

    public static bool SetDefaultDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidPolicyConfig);
            if (type == null || Activator.CreateInstance(type) is not IPolicyConfig policy) return false;
            policy.SetDefaultEndpoint(deviceId, ERole.Console);
            policy.SetDefaultEndpoint(deviceId, ERole.Multimedia);
            policy.SetDefaultEndpoint(deviceId, ERole.Communications);
            Marshal.ReleaseComObject(policy);
            return true;
        }
        catch { return false; }
    }

    private static IAudioEndpointVolume? GetVolumeEndpoint(EDataFlow flow)
    {
        var enumerator = CreateEnumerator();
        if (enumerator == null) return null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var dev) != 0) return null;
            var iid = IidEndpointVolume;
            int hr = dev.Activate(ref iid, 0x17, IntPtr.Zero, out var obj);
            Marshal.ReleaseComObject(dev);
            return hr == 0 ? obj as IAudioEndpointVolume : null;
        }
        catch { return null; }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    public static bool GetMute(EDataFlow flow)
    {
        var ep = GetVolumeEndpoint(flow);
        if (ep == null) return false;
        try
        {
            ep.GetMute(out bool muted);
            return muted;
        }
        catch { return false; }
        finally { Marshal.ReleaseComObject(ep); }
    }

    public static void SetMute(EDataFlow flow, bool muted)
    {
        var ep = GetVolumeEndpoint(flow);
        if (ep == null) return;
        try
        {
            var ctx = Guid.Empty;
            ep.SetMute(muted, ref ctx);
        }
        catch { }
        finally { Marshal.ReleaseComObject(ep); }
    }

    public static float GetVolumePercent(EDataFlow flow)
    {
        var ep = GetVolumeEndpoint(flow);
        if (ep == null) return 0f;
        try
        {
            ep.GetMasterVolumeLevelScalar(out float scalar);
            return Math.Clamp(scalar * 100f, 0f, 100f);
        }
        catch { return 0f; }
        finally { Marshal.ReleaseComObject(ep); }
    }

    public static void SetVolumePercent(EDataFlow flow, float percent)
    {
        var ep = GetVolumeEndpoint(flow);
        if (ep == null) return;
        try
        {
            var ctx = Guid.Empty;
            ep.SetMasterVolumeLevelScalar(Math.Clamp(percent / 100f, 0f, 1f), ref ctx);
        }
        catch { }
        finally { Marshal.ReleaseComObject(ep); }
    }
}
