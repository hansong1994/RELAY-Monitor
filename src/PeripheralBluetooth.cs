using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Relay
{
    // Read only the local Windows device property store. No GATT connection, pairing
    // or inquiry. Battery levels can live on a Hands-Free profile or the BLE node;
    // connection state, user-facing name and identity belong to the container.
    internal static class PeripheralBluetooth
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Key
        {
            public Guid Guid;
            public int Id, Store;
            public IntPtr Locale;
            public Key(string id, int key) { Guid = new Guid(id); Id = key; Store = 0; Locale = IntPtr.Zero; }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Property
        {
            public Key Key;
            public int Type, Size;
            public IntPtr Data;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Condition
        {
            public int Operator;
            public Property Value;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ObjectInfo
        {
            public int Kind;
            public IntPtr Id;
            public int Count;
            public IntPtr Values;
        }
        [DllImport("cfgmgr32.dll", ExactSpelling=true)]
        static extern int DevGetObjects(int kind, int flags, int count, [In] Key[] keys,
            int filters, ref Condition filter, out int found, out IntPtr objects);
        [DllImport("cfgmgr32.dll", ExactSpelling=true)]
        static extern void DevFreeObjects(int count, IntPtr objects);
        [DllImport("cfgmgr32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
        static extern int DevGetObjectProperties(int kind, string id, int flags, int count, [In] Key[] keys, out int size, out IntPtr properties);
        [DllImport("cfgmgr32.dll", ExactSpelling=true)]
        static extern void DevFreeObjectProperties(int count, IntPtr properties);

        // Bluetooth battery property (BYTE). Do not treat PnP presence as connectivity.
        static readonly Key Battery = new Key("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
        static readonly Key Container = new Key("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        static readonly Key Connected = new Key("78c34fc8-104a-4aca-9ea4-524d52996e57", 55);
        static readonly Key Friendly = new Key("656a3bb3-ecc0-43fd-8477-4ae0404a96cd", 12288);
        static readonly Key Category = new Key("78c34fc8-104a-4aca-9ea4-524d52996e57", 90);
        static readonly Key Name = new Key("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
        static readonly Key ClassOfDevice = new Key("2bd67d8b-8beb-48d5-87e0-6cda3428040a", 10);
        static T Element<T>(IntPtr p,int i) where T:struct
        {
            return (T)Marshal.PtrToStructure(IntPtr.Add(p, Marshal.SizeOf(typeof(T))*i),typeof(T));
        }
        static Property Find(IntPtr values, int size, Key key)
        {
            for(int i = 0; i < size; i++)
            {
                var p = Element<Property>(values, i);
                if (p.Key.Id == key.Id && p.Key.Guid == key.Guid && p.Data != IntPtr.Zero)
                    return p;
            }
            return new Property();
        }

        static string Text(Property p)
        {
            if ((p.Type != 0x12 && p.Type != 0x2012) || p.Size < 2 || p.Size > 8192) return "";
            return Marshal.PtrToStringUni(p.Data, p.Size / 2).Replace('\0', ' ').Trim();
        }

        static string DeviceKind(string description, int cod)
        {
            string s = description.ToLowerInvariant();
            int major = (cod >> 8) & 31, minor = (cod >> 2) & 63;
            if (major == 2 || s.Contains("communication.phone") || s.Contains("iphone")) return "phone";
            if (s.Contains("tablet") || s.Contains("数位板") || s.Contains("intuos") || s.Contains("wacom")) return "tablet";
            if (s.Contains("keyboard") || s.Contains("键盘") || (major == 5 && (minor & 16) != 0)) return "keyboard";
            if (s.Contains("mouse") || s.Contains("鼠标") || (major == 5 && (minor & 32) != 0)) return "mouse";
            if (s.Contains("gamepad") || s.Contains("gamecontrol") || s.Contains("controller") ||
                s.Contains("手柄") || (major == 5 && (minor == 1 || minor == 2))) return "gamepad";
            if (s.Contains("headset") || s.Contains("headphone") || s.Contains("pods") || s.Contains("buds") ||
                s.Contains("耳机") || (major == 4 && (minor == 1 || minor == 2 || minor == 6))) return "headset";
            return "other";
        }

        static string StableKey(Guid id)
        {
            using (var hash = SHA256.Create())
                return "bt-" + BitConverter.ToString(hash.ComputeHash(id.ToByteArray()), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        const int Device = 3, DeviceContainer = 2, Exists = 1;
        static readonly Key[] ProfileKeys = { Battery, Container, ClassOfDevice, Name };
        static readonly Key[] ContainerKeys = { Connected, Friendly, Category };

        static void AddIfConnected(List<PeripheralBattery> result, Guid container, ObjectInfo profile, int level)
        {
            IntPtr values;
            int count;
            if (DevGetObjectProperties(DeviceContainer, container.ToString("B"), 0, ContainerKeys.Length,
                ContainerKeys, out count, out values) < 0 || values == IntPtr.Zero) return;
            try
            {
                var online = Find(values, count, Connected);
                if (online.Type != 0x11 || online.Size != 1 || Marshal.ReadByte(online.Data) == 0) return;
                string name = Text(Find(values, count, Friendly));
                if (name.Length == 0) name = Text(Find(profile.Values, profile.Count, Name));
                if (name.Length == 0 || name.IndexOf('\\') >= 0 ||
                    Regex.IsMatch(name, @"(?i)\b(?:[0-9a-f]{2}[:-]?){5}[0-9a-f]{2}\b"))
                    name = "蓝牙外设";
                var cls = Find(profile.Values, profile.Count, ClassOfDevice);
                int code = cls.Type == 7 && cls.Size == 4 ? Marshal.ReadInt32(cls.Data) : 0;
                string kind = DeviceKind(Text(Find(values, count, Category)) + " " + name, code);
                result.Add(new PeripheralBattery(StableKey(container), name, kind, level, null, "Windows 蓝牙"));
            }
            finally { DevFreeObjectProperties(count, values); }
        }

        internal static void Read(List<PeripheralBattery> result)
        {
            // System-side EXISTS filter avoids fetching every device and its properties.
            var filter = new Condition { Operator = Exists, Value = new Property { Key = Battery } };
            IntPtr objects = IntPtr.Zero;
            int found = 0;
            try
            {
                if (DevGetObjects(Device, 0, ProfileKeys.Length, ProfileKeys, 1, ref filter,
                    out found, out objects) < 0 || objects == IntPtr.Zero) return;
                var seen = new HashSet<Guid>();
                for (int i = 0; i < found; i++)
                {
                    var profile = Element<ObjectInfo>(objects, i);
                    var battery = Find(profile.Values, profile.Count, Battery);
                    if (battery.Type != 3 || battery.Size != 1) continue;
                    int level = Marshal.ReadByte(battery.Data);
                    if (level > 100) continue;
                    var owner = Find(profile.Values, profile.Count, Container);
                    if (owner.Type != 13 || owner.Size != 16) continue;
                    var id = Element<Guid>(owner.Data, 0);
                    if (id != Guid.Empty && seen.Add(id)) AddIfConnected(result, id, profile, level);
                }
            }
            catch (EntryPointNotFoundException) { } // DevQuery requires Windows 10 1809.
            finally { if (objects != IntPtr.Zero) DevFreeObjects(found, objects); }
        }
    }
}
