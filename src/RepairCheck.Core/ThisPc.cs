using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace RepairCheck.Core;

/// <summary>The real PC. Battery details and SSD hours are asked directly, because Windows' query service refuses them or wants an admin.</summary>
public sealed unsafe class ThisPc : IPcSource
{
    private const string InsideThisPc = "{00000000-0000-0000-ffff-ffffffffffff}";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public IReadOnlyList<Answer> Ask(string query, string scope)
    {
        using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(query),
            new System.Management.EnumerationOptions { Timeout = Patience, ReturnImmediately = true });
        using var found = searcher.Get();
        var answers = new List<Answer>();
        foreach (ManagementBaseObject o in found)
            using (o) answers.Add(new Answer(o.Properties.Cast<PropertyData>().Select(p => KeyValuePair.Create<string, object?>(p.Name, p.Value))));
        return answers;
    }

    /// <summary>Windows gives everything built into the PC one fixed "container"; a dock or an external box gets its own.</summary>
    public bool IsInside(string deviceId)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + deviceId);
        return key?.GetValue("ContainerID") is not string container || container.Equals(InsideThisPc, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly Guid BatteryDevices = new("72631E54-78A4-11D0-BCF7-00AA00B7B32A");

    public IReadOnlyList<Part> Batteries()
    {
        var list = new List<Part>();
        var info = stackalloc uint[9];
        foreach (var path in DevicePaths(BatteryDevices))
        {
            using var device = CreateFile(path, 0x80000000 /* read */, 3, 0, 3, 0, 0);
            if (device.IsInvalid) throw new IOException("battery");
            uint wait = 0, tag = 0;
            if (DeviceIoControl(device, 0x294040, &wait, 4, &tag, 4, out _, 0) == 0 && Marshal.GetLastPInvokeError() != 2) throw new IOException("battery");
            if (tag == 0) continue; // the holder is there, the battery is not
            if (!Battery(device, tag, 0, info, 36, out _)) throw new IOException("battery");
            uint abilities = info[0];
            if ((abilities & 0x20000000) != 0) continue; // a UPS, not a laptop battery
            var numbers = new SortedDictionary<string, long>(StringComparer.Ordinal);
            if ((abilities & 0x40000000) == 0) // otherwise the capacity is in unknown units
            {
                if (info[3] is > 0 and < 1_000_000) numbers["designMwh"] = info[3];
                if (info[4] is > 0 and < 1_000_000) numbers["fullMwh"] = info[4];
            }
            if (info[8] is > 0 and < 100_000) numbers["cycles"] = info[8];
            list.Add(new Part
            {
                Kind = PartKind.Battery, Maker = BatteryText(device, tag, 6), Name = BatteryText(device, tag, 4), Code = BatteryText(device, tag, 4),
                Ids = HardwareReader.Ids(("serial", BatteryText(device, tag, 8))), Numbers = numbers,
            });
        }
        return list;
    }

    private static bool Battery(SafeFileHandle device, uint tag, int level, void* answer, int size, out int got)
    {
        var question = stackalloc uint[3] { tag, (uint)level, 0 };
        return DeviceIoControl(device, 0x294044, question, 12, answer, size, out got, 0) != 0;
    }

    private static string? BatteryText(SafeFileHandle device, uint tag, int level)
    {
        var text = stackalloc char[256];
        if (!Battery(device, tag, level, text, 510, out int got)) return null;
        var s = new string(text, 0, got / 2);
        int end = s.IndexOf('\0');
        s = (end < 0 ? s : s[..end]).Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>The SSD's own health page. The handle is opened with no rights at all: it can ask, but not read or write data.</summary>
    public void DiskHealth(int index, IDictionary<string, long> numbers)
    {
        using var disk = CreateFile($@"\\.\PhysicalDrive{index}", 0, 3, 0, 3, 0, 0);
        if (disk.IsInvalid) return;
        const int head = 8 + 40, page = 512;
        var buffer = new byte[head + page];
        // property 50 = this disk's protocol data, 3 = NVMe, 2 = log page, 2 = health, then offset and length of the answer
        int[] question = [50, 0, 3, 2, 2, 0, 40, page];
        Buffer.BlockCopy(question, 0, buffer, 0, 32);
        fixed (byte* p = buffer)
            if (DeviceIoControl(disk, 0x2D1400, p, buffer.Length, p, buffer.Length, out int got, 0) == 0 || got < buffer.Length) return;
        var log = buffer.AsSpan(head);
        long hours = BitConverter.ToInt64(log[128..]);
        if (BitConverter.ToUInt16(log[1..]) > 0) // every real disk has a temperature; an empty page has not
        {
            if (hours is >= 0 and < 200_000) numbers["hours"] = hours;
            numbers["wear"] = log[5];
            numbers["warning"] = log[0];
            numbers["errors"] = Math.Max(0, BitConverter.ToInt64(log[160..]));
        }
    }

    private static List<string> DevicePaths(Guid kind)
    {
        var list = new List<string>();
        nint set = SetupDiGetClassDevs(in kind, 0, 0, 0x12 /* present, by interface */);
        if (set == -1) throw new IOException("devices");
        try
        {
            var item = new InterfaceData { Size = (uint)sizeof(InterfaceData) };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, 0, in kind, i, ref item) != 0; i++)
            {
                _ = SetupDiGetDeviceInterfaceDetail(set, in item, null, 0, out uint size, 0);
                if (size is < 6 or > 4096) continue;
                var detail = new byte[size];
                fixed (byte* p = detail)
                {
                    *(uint*)p = nint.Size == 8 ? 8u : 6u;
                    if (SetupDiGetDeviceInterfaceDetail(set, in item, p, size, out _, 0) != 0)
                        list.Add(Encoding.Unicode.GetString(detail, 4, detail.Length - 4).TrimEnd('\0'));
                }
            }
        }
        finally { _ = SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    [StructLayout(LayoutKind.Sequential)] private struct InterfaceData { public uint Size; public Guid Kind; public uint Flags; public nint Reserved; }

    [DllImport("setupapi", EntryPoint = "SetupDiGetClassDevsW")] private static extern nint SetupDiGetClassDevs(in Guid kind, nint filter, nint window, uint flags);
    [DllImport("setupapi")] private static extern int SetupDiEnumDeviceInterfaces(nint set, nint device, in Guid kind, uint index, ref InterfaceData item);
    [DllImport("setupapi", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")] private static extern int SetupDiGetDeviceInterfaceDetail(nint set, in InterfaceData item, byte* detail, uint size, out uint needed, nint device);
    [DllImport("setupapi")] private static extern int SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")] private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32", SetLastError = true)] private static extern int DeviceIoControl(SafeFileHandle device, uint code, void* input, int inputSize, void* output, int outputSize, out int got, nint overlapped);
}
