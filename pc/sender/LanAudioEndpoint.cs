using System;
using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace LanAudioBridge
{
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfigFormat
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, out IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
    }

    /// <summary>
    /// Reads or changes the Windows audio-engine device format for a render
    /// endpoint. Used only by the explicit Windows high-rate matching mode;
    /// the original format is saved and restored by the bridge backend.
    /// </summary>
    internal static class LanAudioEndpoint
    {
        private static readonly Guid DeviceFormatGuid = new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c");
        private static MMDevice FindDevice(string name)
        {
            using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    if (d.FriendlyName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return d;
            return null;
        }

        private static byte[] ReadFormat(MMDevice device, out PropertyKey key, out int index)
        {
            PropertyStore props = device.Properties;
            for (int i = 0; i < props.Count; i++)
            {
                PropertyKey k = props.Get(i);
                if (k.formatId == DeviceFormatGuid && k.propertyId == 0)
                {
                    object value = props[i].Value;
                    byte[] bytes = value as byte[];
                    if (bytes == null || bytes.Length < 18 && !(bytes.Length == 16 && bytes[0] == 0x41))
                        throw new InvalidOperationException("Endpoint DeviceFormat is not a WAVEFORMATEX blob.");
                    key = k; index = i;
                    return bytes;
                }
            }
            throw new InvalidOperationException("Endpoint DeviceFormat property was not found.");
        }

        private static void WriteFormat(MMDevice device, PropertyKey key, byte[] format)
        {
            Assembly asm = typeof(PropertyStore).Assembly;
            Type pvType = asm.GetType("NAudio.CoreAudioApi.Interfaces.PropVariant", true);
            Type blobType = asm.GetType("NAudio.CoreAudioApi.Interfaces.Blob", true);
            object pv = Activator.CreateInstance(pvType);
            pvType.GetField("vt", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(pv, (short)65);
            object blob = Activator.CreateInstance(blobType);
            IntPtr data = Marshal.AllocHGlobal(format.Length);
            try
            {
                Marshal.Copy(format, 0, data, format.Length);
                blobType.GetField("Length", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(blob, format.Length);
                blobType.GetField("Data", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(blob, data);
                pvType.GetField("blobVal", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(pv, blob);
                FieldInfo ifaceField = typeof(MMDevice).GetField("deviceInterface", BindingFlags.Instance | BindingFlags.NonPublic);
                object deviceInterface = ifaceField.GetValue(device);
                Type modeType = asm.GetType("NAudio.CoreAudioApi.Interfaces.StorageAccessMode", true);
                object readWrite = Enum.Parse(modeType, "ReadWrite");
                object[] openArgs = new object[] { readWrite, null };
                Type ifaceType = asm.GetType("NAudio.CoreAudioApi.Interfaces.IMMDevice", true);
                int hr = (int)ifaceType.GetMethod("OpenPropertyStore").Invoke(deviceInterface, openArgs);
                if (hr != 0) Marshal.ThrowExceptionForHR(hr);
                PropertyStore props = (PropertyStore)Activator.CreateInstance(typeof(PropertyStore),
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { openArgs[1] }, null);
                MethodInfo setter = typeof(PropertyStore).GetMethod("SetValue", BindingFlags.Instance | BindingFlags.Public);
                setter.Invoke(props, new object[] { key, pv });
                props.Commit();
            }
            finally { Marshal.FreeHGlobal(data); }
        }

        private static void PrintInfo(MMDevice device, byte[] b)
        {
            int rate = BitConverter.ToInt32(b, 4);
            int channels = BitConverter.ToInt16(b, 2);
            int blockAlign = BitConverter.ToInt16(b, 12);
            int bits = BitConverter.ToInt16(b, 14);
            WaveFormat mix = device.AudioClient.MixFormat;
            Console.WriteLine("device=" + device.FriendlyName);
            Console.WriteLine("rate=" + rate);
            Console.WriteLine("bits=" + bits);
            Console.WriteLine("channels=" + channels);
            Console.WriteLine("block_align=" + blockAlign);
            Console.WriteLine("mix_rate=" + mix.SampleRate);
            Console.WriteLine("mix_bits=" + mix.BitsPerSample);
            Console.WriteLine("mix_channels=" + mix.Channels);
            Console.WriteLine("mix_encoding=" + mix.Encoding);
        }

        private static void ApplyPolicyFormat(MMDevice device, byte[] format)
        {
            Guid clsid = new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9");
            Type t = Type.GetTypeFromCLSID(clsid);
            object obj = Activator.CreateInstance(t);
            IPolicyConfigFormat policy = (IPolicyConfigFormat)obj;
            IntPtr ptr = Marshal.AllocHGlobal(format.Length);
            try
            {
                Marshal.Copy(format, 0, ptr, format.Length);
                // Endpoint and shared-engine formats both use the same channel
                // count and rate; the engine exposes float32 to applications.
                int hr = policy.SetDeviceFormat(device.ID, ptr, ptr);
                if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            }
            finally { Marshal.FreeHGlobal(ptr); Marshal.FinalReleaseComObject(obj); }
        }

        private static int Main(string[] args)
        {
            try
            {
                string action = args.Length > 0 ? args[0] : "get";
                string deviceName = args.Length > 1 ? args[1] : "CABLE Input";
                MMDevice device = FindDevice(deviceName);
                if (device == null) { Console.Error.WriteLine("Render endpoint not found: " + deviceName); return 2; }
                PropertyKey key; int index;
                byte[] original = ReadFormat(device, out key, out index);
                if (action == "get") { PrintInfo(device, original); return 0; }
                if ((action != "set" && action != "setpolicy") || args.Length < 3) { Console.Error.WriteLine("Usage: LanAudioEndpoint get [device] | set|setpolicy <device> <rate>"); return 2; }
                int rate = int.Parse(args[2]);
                if (rate < 8000 || rate > 768000) throw new ArgumentOutOfRangeException("rate");
                if (original.Length < 20 || BitConverter.ToUInt16(original, 0) != 0xFFFE)
                    throw new InvalidOperationException("Only WAVEFORMATEXTENSIBLE endpoints are supported.");
                byte[] target = (byte[])original.Clone();
                int blockAlign = BitConverter.ToInt16(target, 12);
                Buffer.BlockCopy(BitConverter.GetBytes((uint)rate), 0, target, 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes((uint)(rate * blockAlign)), 0, target, 8, 4);
                if (action == "setpolicy") ApplyPolicyFormat(device, target); else WriteFormat(device, key, target);
                Console.WriteLine("requested_rate=" + rate);
                return 0;
            }
            catch (Exception ex)
            {
                string details = "";
                for (Exception e = ex; e != null; e = e.InnerException)
                {
                    string line = e.GetType().Name + ": " + e.Message + " (0x" + e.HResult.ToString("X8") + ")";
                    Console.Error.WriteLine(line);
                    details += line + Environment.NewLine + e.StackTrace + Environment.NewLine;
                }
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "endpoint-last-error.txt"), details); } catch { }
                return 1;
            }
        }
    }
}
