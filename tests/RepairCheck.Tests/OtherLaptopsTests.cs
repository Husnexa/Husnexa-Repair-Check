using RepairCheck.Core;
using static RepairCheck.Core.RowStatus;

namespace RepairCheck.Tests;

/// <summary>
/// Whole laptops as Windows would describe them. The habits (padding, fillers, name styles) follow public reports; every number is made up.
/// </summary>
public class OtherLaptopsTests
{
    private sealed class FakePc : IPcSource
    {
        public Dictionary<string, List<Answer>> Tables { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<Part> BatteryList { get; } = [];
        public Dictionary<int, Dictionary<string, long>> Health { get; } = [];
        public HashSet<string> Outside { get; } = [];
        public HashSet<string> Broken { get; } = new(StringComparer.OrdinalIgnoreCase);

        public FakePc Add(string table, params (string, object?)[] values)
        {
            if (!Tables.TryGetValue(table, out var rows)) Tables[table] = rows = [];
            rows.Add(new Answer(values.Select(v => KeyValuePair.Create(v.Item1, v.Item2))));
            return this;
        }

        public IReadOnlyList<Answer> Ask(string query, string scope)
        {
            var table = query[(query.IndexOf(" FROM ", StringComparison.Ordinal) + 6)..].Split(' ')[0];
            if (Broken.Contains(table) || Broken.Contains("*")) throw new InvalidOperationException("no answer");
            return Tables.GetValueOrDefault(table) ?? [];
        }

        public bool IsInside(string deviceId) => !Outside.Contains(deviceId);
        public IReadOnlyList<Part> Batteries() => Broken.Contains("*") ? throw new InvalidOperationException() : BatteryList;
        public void DiskHealth(int index, IDictionary<string, long> numbers)
        {
            foreach (var (key, value) in Health.GetValueOrDefault(index) ?? []) numbers[key] = value;
        }

        public FakePc Stick(string slot, ulong gb, string? maker, string? part, string? serial) => Add("Win32_PhysicalMemory",
            ("DeviceLocator", slot), ("BankLabel", ""), ("Capacity", gb << 30), ("Manufacturer", maker), ("PartNumber", part), ("SerialNumber", serial));

        public FakePc Disk(int index, ushort bus, string model, ulong size, string? serial, string? adapter = null, string? id = null)
        {
            Add("Win32_DiskDrive", ("Index", (uint)index), ("PNPDeviceID", id ?? @"SCSI\DISK" + index));
            return Add("MSFT_PhysicalDisk", ("DeviceId", index.ToString()), ("BusType", bus), ("Model", model), ("FriendlyName", model), ("Size", size),
                ("SerialNumber", serial), ("AdapterSerialNumber", adapter), ("HealthStatus", (ushort)0));
        }

        public FakePc Pci(string chip, string classCode, string name, string? mac = null)
        {
            string id = $@"PCI\{chip}&SUBSYS_00000000&REV_01\3&11583659&0&00";
            Add("Win32_PnPEntity", ("Name", name), ("PNPDeviceID", id), ("CompatibleID", new[] { $@"PCI\{chip}", $@"PCI\{classCode}00", $@"PCI\{classCode}" }));
            return mac is null ? this : Add("MSFT_NetAdapter", ("PnPDeviceID", id.ToLowerInvariant()), ("PermanentAddress", mac));
        }

        public FakePc Panel(string maker, string product, string? name, string serial, byte week, ushort year, uint link = 0x80000000)
        {
            static ushort[] Letters(string? s) => [.. (s ?? "").Select(c => (ushort)c), 0, 0, 0];
            string id = $@"DISPLAY\{maker}{product}\4&1&0&UID{link}_0";
            Add("WmiMonitorConnectionParams", ("InstanceName", id), ("VideoOutputTechnology", link));
            return Add("WmiMonitorID", ("InstanceName", id), ("ManufacturerName", Letters(maker)), ("ProductCodeID", Letters(product)),
                ("UserFriendlyName", name is null ? null : Letters(name)), ("SerialNumberID", Letters(serial)), ("WeekOfManufacture", week), ("YearOfManufacture", year));
        }

        public FakePc Computer(string vendor, string product, string? board, string? serial, string cpu)
        {
            Add("Win32_BaseBoard", ("Manufacturer", vendor), ("Product", product), ("SerialNumber", board));
            Add("Win32_ComputerSystemProduct", ("Vendor", vendor), ("Name", product + " Book"), ("Version", ""), ("IdentifyingNumber", serial));
            Add("Win32_BIOS", ("SMBIOSBIOSVersion", "1.10"));
            return Add("Win32_Processor", ("Name", cpu), ("SocketDesignation", "U3E1"));
        }

        public FakePc Battery(string maker, string name, string? serial, long design = 50_000, long full = 41_000, long cycles = 210)
        {
            BatteryList.Add(new Part { Kind = PartKind.Battery, Maker = maker, Name = name, Code = name, Ids = serial is null ? [] : new() { ["serial"] = serial },
                Numbers = new() { ["designMwh"] = design, ["fullMwh"] = full, ["cycles"] = cycles } });
            return this;
        }
    }

    // Older business laptop: Intel RAID driver, a hard disk with a padded number, no driver-independent names.
    private static FakePc Dell(string stick2 = "3F81A2C4", string disk = "        EXW1D4QN77", string board = "/EXTAG77/CNEXAMPLE0123/") => new FakePc()
        .Computer("Dell Inc.", "0EX5F1", board, "EXTAG77", "Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz")
        .Stick("DIMM A", 8, "80AD000080AD", "HMA81GS6AFR8N-UH    ", "3F81A2B7").Stick("DIMM B", 8, "802C0000802C", "8ATF1G64HZ-2G6H1    ", stick2)
        .Disk(0, 8, "TOSHIBA MQ01ABD100", 1_000_204_886_016, disk).Disk(1, 7, "Example USB Stick", 31_000_000_000, "EXUSB0001")
        .Pci("VEN_8086&DEV_24FD", "CC_0280", "Intel(R) Dual Band Wireless-AC 8265", "34E12DAB45CD").Pci("VEN_8086&DEV_5917", "CC_0300", "Intel(R) UHD Graphics 620")
        .Panel("AUO", "38ED", null, "0", 1, 2017).Battery("SMP", "DELL EX9K23", "3840");

    private static FakePc Hp(string batterySerial = "53741 2013/03/10") => new FakePc()
        .Computer("HP", "83EX", "PEXAM009XX123A", "5CEXAMPL77", "AMD Ryzen 5 3500U with Radeon Vega Mobile Gfx")
        .Stick("Bottom-Slot 1", 8, "Samsung", "M471A1K43CB1-CTD", "36A2F0B1")
        .Disk(0, 17, "KINGSTON RBUSNS8154P3256GJ1", 256_060_514_304, "0026_B768_30AB_0001.", "50026B7683EX77AB_00000001.")
        .Pci("VEN_10EC&DEV_C822", "CC_0280", "Realtek RTL8822CE 802.11ac PCIe Adapter", "B0ACFA1122CC").Pci("VEN_1002&DEV_15D8", "CC_0300", "AMD Radeon(TM) Vega 8 Graphics")
        .Panel("BOE", "07F6", null, "0", 40, 2018).Battery("Hewlett-Packard", "Primary", batterySerial);

    // Thin laptop: soldered memory, eMMC storage, a battery that gives no number, two graphics chips, a docked screen.
    private static FakePc Asus()
    {
        var pc = new FakePc()
            .Computer("ASUSTeK COMPUTER INC.", "UXEX5", "L7EXCX01M445567P", "M4NXEX01E77716C", "11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz");
        for (int i = 0; i < 4; i++) pc.Stick($"Controller{i}-ChannelA", 2, "Micron Technology", "MT53E512M32D2NP-046", "00000000");
        return pc.Disk(0, 13, "DA4128", 125_069_950_976, "0x3EC4A7B1")
            .Pci("VEN_8086&DEV_A0F0", "CC_0280", "Intel(R) Wi-Fi 6 AX201 160MHz", "70A6CC1122DD").Pci("VEN_8086&DEV_9A49", "CC_0300", "Intel(R) Iris(R) Xe Graphics")
            .Pci("VEN_10DE&DEV_1F97", "CC_0302", "NVIDIA GeForce MX450")
            .Panel("SDC", "4154", "ATNA56YX03-0", "0", 0, 2020).Panel("DEL", "D0EX", "Example Monitor", "EXMON01", 26, 2020, 5).Battery("ASUSTeK", "ASUS Battery", null);
    }

    public static TheoryData<string> Names => ["Dell", "HP", "Asus"];
    private static FakePc Make(string name) => name switch { "Dell" => Dell(), "HP" => Hp(), _ => Asus() };

    private static List<Row> Compare(FakePc before, FakePc after)
    {
        // Through the file, as in real use.
        var opened = SnapshotFile.Open(SnapshotFile.Write(HardwareReader.Read(before)));
        return [.. Comparer.Compare(opened.Snapshot!, HardwareReader.Read(after))];
    }

    private static RowStatus Status(IEnumerable<Row> rows, PartKind kind) => rows.Single(r => r.Kind == kind).Status;

    [Theory, MemberData(nameof(Names))]
    public void Untouched_laptop_gives_no_alarm_and_everything_is_read(string name)
    {
        Assert.Empty(HardwareReader.Read(Make(name)).Unreadable);
        var rows = Compare(Make(name), Make(name));
        Assert.DoesNotContain(rows, r => r.Status is Changed or Missing);
        Assert.Equal(9, rows.Select(r => r.Kind).Distinct().Count());
    }

    [Fact]
    public void Dell_swaps()
    {
        var rows = Compare(Dell(), Dell());
        Assert.Equal(9, rows.Count(r => r.Status is Same or SameModel) - 1); // two sticks, one row for every other kind
        Assert.All(rows.Where(r => r.Kind is PartKind.Ram or PartKind.Disk or PartKind.Battery or PartKind.Board or PartKind.WiFi), r => Assert.Equal(Same, r.Status));
        Assert.Equal(1, HardwareReader.Read(Dell()).ExternalDisks);

        Assert.Equal([PartKind.Ram], Compare(Dell(), Dell(stick2: "11D2E3F4")).Where(r => r.Status == Changed).Select(r => r.Kind));
        Assert.Equal([PartKind.Disk], Compare(Dell(), Dell(disk: "        EXW1D4QN99")).Where(r => r.Status == Changed).Select(r => r.Kind));
        Assert.Equal([PartKind.Board], Compare(Dell(), Dell(board: "/EXTAG77/CNEXAMPLE0999/")).Where(r => r.Status == Changed).Select(r => r.Kind));
    }

    [Fact]
    public void Hp_battery_is_told_apart_by_number_although_the_name_is_shared()
    {
        Assert.Equal(Same, Status(Compare(Hp(), Hp()), PartKind.Battery));
        Assert.Equal(Changed, Status(Compare(Hp(), Hp("22817 2024/06/02")), PartKind.Battery));
        Assert.Equal(Same, Status(Compare(Hp(), Hp()), PartKind.Disk));
    }

    [Fact]
    public void Asus_without_numbers_is_honest()
    {
        var rows = Compare(Asus(), Asus());
        Assert.All(rows.Where(r => r.Kind == PartKind.Ram), r => Assert.Equal(SameModel, r.Status));
        Assert.Equal(NotKnown, Status(rows, PartKind.Battery));
        Assert.Equal(1, HardwareReader.Read(Asus()).ExternalScreens);
        Assert.Equal(2, rows.Count(r => r.Kind == PartKind.Gpu));
        Assert.Equal(Same, Status(rows, PartKind.Board));
    }

    [Fact]
    public void Fresh_windows_before_its_drivers_arrive()
    {
        var after = Hp();
        after.Tables.Remove("MSFT_NetAdapter");
        after.Broken.Add("WmiMonitorConnectionParams"); // what Windows answers while only its basic display driver runs
        var rows = Compare(Hp(), after);
        Assert.DoesNotContain(rows, r => r.Status is Changed or Missing);
        Assert.Equal(SameModel, Status(rows, PartKind.WiFi));
        Assert.Equal(NotKnown, Status(rows, PartKind.Screen));
    }

    [Fact]
    public void A_dock_with_its_own_disk_and_graphics_is_no_alarm()
    {
        var docked = Hp().Disk(1, 17, "EXAMPLE BOX 2000", 2_000_398_934_016, null, "EXBOX0000777", @"SCSI\BOX");
        docked.Pci("VEN_10DE&DEV_2D04", "CC_0300", "Example box graphics");
        docked.Outside.Add(@"SCSI\BOX");
        docked.Outside.Add(@"PCI\VEN_10DE&DEV_2D04&SUBSYS_00000000&REV_01\3&11583659&0&00");
        Assert.DoesNotContain(Compare(Hp(), docked), r => r.Status is Changed or Missing);
        Assert.DoesNotContain(Compare(docked, Hp()), r => r.Status is Changed or Missing);
        Assert.Equal(1, HardwareReader.Read(docked).ExternalGraphics);
    }

    [Fact]
    public void Desktop_pc_without_battery_or_own_screen()
    {
        var pc = Hp();
        pc.BatteryList.Clear();
        pc.Tables.Remove("WmiMonitorID");
        var rows = Compare(pc, pc);
        Assert.Equal(NotKnown, Status(rows, PartKind.Battery));
        Assert.Equal(NotKnown, Status(rows, PartKind.Screen));
        Assert.Empty(HardwareReader.Read(pc).Unreadable);
    }

    [Fact]
    public void Windows_that_answers_nothing_or_nonsense_neither_crashes_nor_alarms()
    {
        var silent = new FakePc();
        silent.Broken.Add("*");
        Assert.All(Comparer.Compare(HardwareReader.Read(Dell()), HardwareReader.Read(silent)), r => Assert.Equal(NotKnown, r.Status));
        Assert.All(Comparer.Compare(HardwareReader.Read(new FakePc()), HardwareReader.Read(new FakePc())), r => Assert.Equal(NotKnown, r.Status));

        var nonsense = Dell();
        nonsense.Tables["Win32_PhysicalMemory"] = [new Answer([new("Capacity", "many"), new("SerialNumber", 12)])];
        nonsense.Tables["MSFT_PhysicalDisk"] = [new Answer([new("BusType", null), new("Size", null), new("Model", null)])];
        var rows = Comparer.Compare(HardwareReader.Read(Dell()), HardwareReader.Read(nonsense));
        Assert.All(rows.Where(r => r.Kind is PartKind.Ram or PartKind.Disk), r => Assert.Equal(NotKnown, r.Status));
    }
}
