using System.Text.RegularExpressions;

namespace RepairCheck.Core;

/// <summary>One answer from Windows. A value Windows does not know is null.</summary>
public sealed class Answer(IEnumerable<KeyValuePair<string, object?>> values)
{
    private readonly Dictionary<string, object?> _values = new(values, StringComparer.OrdinalIgnoreCase);
    public object? this[string name] => _values.GetValueOrDefault(name);
}

/// <summary>Where the answers come from: this PC, or a made-up one in the tests.</summary>
public interface IPcSource
{
    IReadOnlyList<Answer> Ask(string query, string scope);
    /// <summary>False when the device sits in a dock or an external box.</summary>
    bool IsInside(string deviceId);
    IReadOnlyList<Part> Batteries();
    void DiskHealth(int index, IDictionary<string, long> numbers);
}

/// <summary>Turns the answers into a list of parts. Only questions, nothing is written, and no admin rights are needed.</summary>
public sealed partial class HardwareReader
{
    private readonly IPcSource _pc;
    private HardwareReader(IPcSource pc) => _pc = pc;

    public static Snapshot Read() => Read(new ThisPc());
    public static Snapshot Read(IPcSource pc) => new HardwareReader(pc).ReadAll();

    private Snapshot ReadAll()
    {
        var parts = new List<Part>();
        var unreadable = new List<PartKind>();
        int disks = 0, screens = 0, graphics = 0;

        // An answer that cannot be true (a running PC without RAM) counts as "not read".
        void Try(PartKind kind, bool mustExist, Func<IEnumerable<Part>> read)
        {
            try
            {
                var found = read().ToList();
                parts.AddRange(found);
                if (mustExist && found.Count == 0) unreadable.Add(kind);
            }
            catch (Exception) // drivers fail in many ways; one odd answer must not stop the other parts
            {
                unreadable.Add(kind);
            }
        }

        Try(PartKind.Ram, true, Ram);
        Try(PartKind.Disk, true, () => Disks(ref disks));
        Try(PartKind.Battery, false, _pc.Batteries);
        Try(PartKind.Screen, false, () => Screens(ref screens));
        Try(PartKind.WiFi, false, WiFi);
        Try(PartKind.Board, true, Board);
        Try(PartKind.Laptop, true, Laptop);
        Try(PartKind.Cpu, true, Cpu);
        Try(PartKind.Gpu, true, () => Graphics(ref graphics));

        string? bios = null;
        try { bios = Ask("SELECT SMBIOSBIOSVersion FROM Win32_BIOS").Select(b => Str(b, "SMBIOSBIOSVersion")).FirstOrDefault(); }
        catch (Exception) { } // only used for a remark

        return new Snapshot
        {
            Taken = DateTimeOffset.Now,
            AppVersion = typeof(HardwareReader).Assembly.GetName().Version?.ToString(3) ?? "",
            BiosVersion = bios,
            Parts = parts,
            Unreadable = unreadable,
            ExternalDisks = disks,
            ExternalScreens = screens,
            ExternalGraphics = graphics,
        };
    }

    private IEnumerable<Part> Ram() =>
        from m in Ask("SELECT * FROM Win32_PhysicalMemory")
        let size = Num(m, "Capacity")
        where size > 0
        select new Part
        {
            Kind = PartKind.Ram, Maker = Str(m, "Manufacturer"), Code = Str(m, "PartNumber"), Size = size,
            Slot = string.Join(" / ", new[] { Str(m, "DeviceLocator"), Str(m, "BankLabel") }.OfType<string>()),
            Ids = Ids(("serial", Str(m, "SerialNumber"))),
        };

    private List<Part> Disks(ref int external)
    {
        var devices = Ask("SELECT Index, PNPDeviceID FROM Win32_DiskDrive").ToDictionary(d => Num(d, "Index") ?? -1, d => Str(d, "PNPDeviceID"));
        var windows = Running();
        var list = new List<Part>();
        foreach (var d in Ask("SELECT * FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
        {
            long bus = Num(d, "BusType") ?? 0;
            if (bus is 4 or 6 or 7 or 9 or 12 or 14 or 15 or 16) { external++; continue; } // FireWire, fibre, USB, iSCSI, SD, virtual
            _ = int.TryParse(Str(d, "DeviceId"), out int index);
            string? serial = Str(d, "SerialNumber"), eui = null;
            if (serial is not null && Eui().IsMatch(serial)) (serial, eui) = (null, serial);
            if (bus == 17 && Str(d, "AdapterSerialNumber") is { } own) serial = own; // NVMe
            if (serial is not null) serial = NamespaceSuffix().Replace(serial, "").Trim();
            var numbers = new SortedDictionary<string, long>(StringComparer.Ordinal);
            if (Num(d, "HealthStatus") is { } health and <= 2) numbers["health"] = health;
            if (bus == 17) _pc.DiskHealth(index, numbers);
            string? model = Str(d, "Model") ?? Str(d, "FriendlyName");
            list.Add(new Part
            {
                Kind = PartKind.Disk, Name = model, Code = model is null ? null : ModelPrefix().Replace(model, ""), Size = Num(d, "Size"),
                Ids = Ids(("serial", serial), ("eui", eui)), Numbers = numbers,
                // Some BIOSes mark an internal slot as removable. The disk Windows runs from is not a box on the desk.
                MaybeExternal = !windows.Contains(index) && devices.GetValueOrDefault(index) is { } id && !_pc.IsInside(id),
            });
        }
        return list;
    }

    private HashSet<int> Running()
    {
        try
        {
            return Ask("SELECT Number, IsBoot FROM MSFT_Disk", @"root\Microsoft\Windows\Storage").Where(d => d["IsBoot"] is true).Select(d => (int)(Num(d, "Number") ?? -1)).ToHashSet();
        }
        catch (Exception) { return []; }
    }

    private List<Part> Screens(ref int external)
    {
        const string wmi = @"root\wmi";
        var links = Ask("SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams", wmi);
        var own = links.Where(l => (uint)(Num(l, "VideoOutputTechnology") ?? 0) is 0x80000000 or 6 or 11 or 13)
            .Select(l => Str(l, "InstanceName")).ToHashSet();
        var list = new List<Part>();
        foreach (var m in Ask("SELECT * FROM WmiMonitorID", wmi))
        {
            if (!own.Contains(Str(m, "InstanceName"))) { external++; continue; }
            string? maker = Chars(m, "ManufacturerName");
            long week = Num(m, "WeekOfManufacture") ?? 0, year = Num(m, "YearOfManufacture") ?? 0;
            list.Add(new Part
            {
                Kind = PartKind.Screen, Maker = maker, Name = Chars(m, "UserFriendlyName"), Code = $"{maker}-{Chars(m, "ProductCodeID")}",
                Ids = Ids(("serial", Chars(m, "SerialNumberID")), ("made", year > 1990 ? $"{year}-{week:00}" : null)),
            });
        }
        return list;
    }

    private IEnumerable<Part> WiFi()
    {
        var adapters = Ask("SELECT PnPDeviceID, PermanentAddress, InterfaceDescription FROM MSFT_NetAdapter", @"root\StandardCimv2");
        return from d in PciDevices("CC_0280")
               let mine = adapters.Where(a => string.Equals(Str(a, "PnPDeviceID"), d.Id, StringComparison.OrdinalIgnoreCase)).ToList()
               select new Part
               {
                   Kind = PartKind.WiFi, MaybeExternal = !_pc.IsInside(d.Id), Name = d.Name, Code = d.Chip,
                   Ids = Ids(("mac", mine.Select(a => Str(a, "PermanentAddress")).FirstOrDefault(a => a is not null))),
               };
    }

    private List<Part> Graphics(ref int external)
    {
        var all = PciDevices("CC_03");
        var inside = all.Where(d => _pc.IsInside(d.Id)).ToList();
        external += all.Count - inside.Count;
        return inside.Select(d => new Part { Kind = PartKind.Gpu, Name = d.Name, Code = d.Chip }).ToList();
    }

    private IEnumerable<Part> Board() =>
        from b in Ask("SELECT Manufacturer, Product, SerialNumber FROM Win32_BaseBoard")
        select new Part { Kind = PartKind.Board, Maker = Str(b, "Manufacturer"), Code = Str(b, "Product"), Ids = Ids(("serial", Str(b, "SerialNumber"))) };

    private IEnumerable<Part> Laptop() =>
        from b in Ask("SELECT Vendor, Name, Version, IdentifyingNumber FROM Win32_ComputerSystemProduct")
        select new Part
        {
            Kind = PartKind.Laptop, Maker = Str(b, "Vendor"), 
            // Lenovo keeps the name people know in "Version"; other makers keep a revision there.
            Name = Str(b, "Vendor")?.Contains("LENOVO", StringComparison.OrdinalIgnoreCase) == true ? Str(b, "Version") ?? Str(b, "Name") : Str(b, "Name"), Code = Str(b, "Name"),
            Ids = Ids(("serial", Str(b, "IdentifyingNumber"))),
        };

    private IEnumerable<Part> Cpu() =>
        from c in Ask("SELECT Name, SocketDesignation FROM Win32_Processor")
        select new Part { Kind = PartKind.Cpu, Name = Str(c, "Name"), Slot = Str(c, "SocketDesignation") };

    // ---- small helpers ----

    /// <summary>Found by what the chip itself reports, so it works even when a fresh Windows has no driver yet.</summary>
    private List<(string Id, string? Name, string Chip)> PciDevices(string classCode)
    {
        var list = new List<(string, string?, string)>();
        foreach (var d in Ask(@"SELECT Name, PNPDeviceID, CompatibleID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'PCI\\%'"))
        {
            if (d["CompatibleID"] is not string[] ids || !ids.Any(i => i.Contains(@"PCI\" + classCode, StringComparison.OrdinalIgnoreCase))) continue;
            string id = Str(d, "PNPDeviceID")!;
            if (Chip().Match(id) is { Success: true } chip) list.Add((id, Str(d, "Name"), chip.Value.ToUpperInvariant()));
        }
        return list;
    }

    private IReadOnlyList<Answer> Ask(string query, string scope = @"root\cimv2") => _pc.Ask(query, scope);

    private static string? Str(Answer o, string name) => o[name]?.ToString()?.Trim() is { Length: > 0 } s ? s : null;
    private static long? Num(Answer o, string name) => o[name] is { } v ? unchecked((long)Convert.ToDecimal(v)) : null;

    private static string? Chars(Answer o, string name) =>
        o[name] is ushort[] letters && string.Concat(letters.TakeWhile(c => c != 0).Select(c => (char)c)).Trim() is { Length: > 0 } s ? s : null;

    internal static SortedDictionary<string, string> Ids(params (string Key, string? Value)[] ids)
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in ids) if (!string.IsNullOrWhiteSpace(value)) all[key] = value;
        return all;
    }

    [GeneratedRegex(@"^[0-9A-Fa-f]{4}(_[0-9A-Fa-f]{4})+\.?$")] private static partial Regex Eui();
    [GeneratedRegex(@"\s*_\d{4,8}\.?\s*$")] private static partial Regex NamespaceSuffix();
    [GeneratedRegex(@"^(NVMe|ATA|SCSI)\s+", RegexOptions.IgnoreCase)] private static partial Regex ModelPrefix();
    [GeneratedRegex("VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}", RegexOptions.IgnoreCase)] private static partial Regex Chip();
}
