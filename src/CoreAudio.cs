using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SimpleAudioSwitcher
{
    // Minimal Windows Core Audio interop: list playback devices, read the current default,
    // and set the default device (the same call Windows' own Sound settings uses).

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey
    {
        public Guid fmtid;
        public int pid;

        public PropertyKey(Guid fmtid, int pid)
        {
            this.fmtid = fmtid;
            this.pid = pid;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropVariant
    {
        public ushort vt;
        public ushort r1;
        public ushort r2;
        public ushort r3;
        public IntPtr data;
        public IntPtr data2;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject
    {
    }

    // Undocumented but long-stable interface (Windows 7 to 11) used by every audio switcher.
    // Only SetDefaultEndpoint is called; the earlier methods are placeholders that keep the vtable order.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr defaultPeriod, IntPtr minPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    internal class PolicyConfigComObject
    {
    }

    public class AudioDevice
    {
        public string Id;
        public string Name;
        public bool IsDefault;

        public override string ToString()
        {
            return Name;
        }
    }

    public static class AudioDevices
    {
        private const int ERender = 0;
        private const int DeviceStateActive = 0x1;
        private const int RoleConsole = 0;
        private const int RoleMultimedia = 1;
        private const int RoleCommunications = 2;
        private const ushort VtLpwstr = 31;

        private static readonly PropertyKey FriendlyNameKey =
            new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant pv);

        /// <summary>All playback devices that are currently connected and enabled.</summary>
        public static List<AudioDevice> GetPlaybackDevices()
        {
            var result = new List<AudioDevice>();
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            try
            {
                string defaultId = GetDefaultId(enumerator);

                IMMDeviceCollection collection;
                if (enumerator.EnumAudioEndpoints(ERender, DeviceStateActive, out collection) != 0 || collection == null)
                    return result;

                int count;
                collection.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice device;
                    if (collection.Item(i, out device) != 0 || device == null)
                        continue;

                    string id;
                    if (device.GetId(out id) == 0 && !string.IsNullOrEmpty(id))
                    {
                        var d = new AudioDevice();
                        d.Id = id;
                        d.Name = ReadFriendlyName(device) ?? "Unnamed device";
                        d.IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                        result.Add(d);
                    }
                    Marshal.ReleaseComObject(device);
                }
                Marshal.ReleaseComObject(collection);
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }

            result.Sort(delegate (AudioDevice a, AudioDevice b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return result;
        }

        private static string GetDefaultId(IMMDeviceEnumerator enumerator)
        {
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(ERender, RoleMultimedia, out device) != 0 || device == null)
                return null;
            string id;
            device.GetId(out id);
            Marshal.ReleaseComObject(device);
            return id;
        }

        private static string ReadFriendlyName(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(0 /* STGM_READ */, out store) != 0 || store == null)
                return null;
            try
            {
                var key = FriendlyNameKey;
                PropVariant value;
                if (store.GetValue(ref key, out value) != 0)
                    return null;
                string name = null;
                if (value.vt == VtLpwstr && value.data != IntPtr.Zero)
                    name = Marshal.PtrToStringUni(value.data);
                PropVariantClear(ref value);
                return name;
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }

        /// <summary>
        /// Makes the device the default for everything: games and music (console/multimedia)
        /// and calls/voice chat (communications), so Discord set to "Default" follows it too.
        /// </summary>
        public static bool SetDefault(string id)
        {
            var policy = (IPolicyConfig)new PolicyConfigComObject();
            try
            {
                int hr1 = policy.SetDefaultEndpoint(id, RoleConsole);
                int hr2 = policy.SetDefaultEndpoint(id, RoleMultimedia);
                int hr3 = policy.SetDefaultEndpoint(id, RoleCommunications);
                return hr1 == 0 && hr2 == 0 && hr3 == 0;
            }
            finally
            {
                Marshal.ReleaseComObject(policy);
            }
        }
    }
}
