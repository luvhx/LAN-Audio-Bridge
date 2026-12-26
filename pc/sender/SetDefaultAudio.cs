using System;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Link3Bridge
{
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, bool isDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceName, bool isDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceName, bool fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceName, bool fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceName, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceName, bool visible);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    internal class PolicyConfigClient
    {
    }

    internal static class SetDefaultAudio
    {
        private static int Main(string[] args)
        {
            try
            {
                using (MMDeviceEnumerator enumerator = new MMDeviceEnumerator())
                {
                    foreach (Role role in new Role[] { Role.Console, Role.Multimedia, Role.Communications })
                    {
                        try { Console.WriteLine("current " + role + ": " + enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role).FriendlyName); }
                        catch { Console.WriteLine("current " + role + ": (none)"); }
                    }
                    if (args.Length == 0 || args[0] == "show")
                        return 0;
                    if (args[0] != "set" || args.Length < 2)
                    {
                        Console.Error.WriteLine("Usage: SetDefaultAudio.exe show | set <friendly-name-substring>");
                        return 2;
                    }
                    MMDevice chosen = null;
                    foreach (MMDevice d in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (d.FriendlyName.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            chosen = d;
                            break;
                        }
                    }
                    if (chosen == null)
                    {
                        Console.Error.WriteLine("No active playback endpoint matches: " + args[1]);
                        return 3;
                    }
                    IPolicyConfig policy = (IPolicyConfig)new PolicyConfigClient();
                    try
                    {
                        foreach (Role role in new Role[] { Role.Console, Role.Multimedia, Role.Communications })
                        {
                            int hr = policy.SetDefaultEndpoint(chosen.ID, (int)role);
                            Console.WriteLine("set " + role + " -> " + chosen.FriendlyName + " hr=0x" + hr.ToString("X8"));
                            if (hr != 0) return 4;
                        }
                    }
                    finally { Marshal.ReleaseComObject(policy); }
                    Console.WriteLine("selected playback endpoint: " + chosen.FriendlyName);
                    foreach (Role role in new Role[] { Role.Console, Role.Multimedia, Role.Communications })
                        Console.WriteLine("new " + role + ": " + enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role).FriendlyName);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}
