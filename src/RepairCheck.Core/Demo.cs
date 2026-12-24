namespace RepairCheck.Core;

/// <summary>Made-up laptops for the simulated examples and the tests. No value here comes from a real part.</summary>
public static class Demo
{
    private const long Gb = 1024L * 1024 * 1024;

    public static Part Stick(string slot, string? serial, long gb = 16, string code = "EX-RAM5600-16") => new()
    {
        Kind = PartKind.Ram, Maker = "Example Memory", Code = code, Size = gb * Gb, Slot = slot, Ids = One("serial", serial),
    };

    public static Part Ssd(string? serial, string code = "EXAMPLE SSD 1000", long bytes = 1_000_204_886_016) => new()
    {
        Kind = PartKind.Disk, Name = code, Code = code, Size = bytes, Ids = One("serial", serial), Numbers = new() { ["health"] = 0, ["hours"] = 1200 },
    };

    public static Part Battery(string? serial, long full = 62_000, long cycles = 140, string code = "EXBAT70") => new()
    {
        Kind = PartKind.Battery, Maker = "Example Power", Name = code, Code = code, Ids = One("serial", serial),
        Numbers = new() { ["designMwh"] = 70_000, ["fullMwh"] = full, ["cycles"] = cycles },
    };

    public static Snapshot Laptop() => new()
    {
        Taken = new DateTimeOffset(2026, 1, 10, 10, 30, 0, TimeSpan.Zero), AppVersion = "1.0.0", BiosVersion = "EX100",
        Parts =
        [
            Stick("Slot 1", "EX51A7C3"), Stick("Slot 2", "EX51A7D9"), Ssd("EXSSD0048213"), Battery("EX90417"),
            new() { Kind = PartKind.Screen, Maker = "EXM", Name = "Example Panel 15", Code = "EXM-1501", Ids = new() { ["made"] = "2024-20", ["serial"] = "0" } },
            new() { Kind = PartKind.WiFi, Name = "Example Wi-Fi 6 card", Code = "VEN_0EEE&DEV_0E01", Ids = One("mac", "001122AB45CD") },
            new() { Kind = PartKind.Board, Maker = "Example", Code = "EXB-200", Ids = One("serial", "EXBRD77120") },
            new() { Kind = PartKind.Laptop, Maker = "Example", Name = "Example Book 15", Code = "EB15", Ids = One("serial", "EXLAP30951") },
            new() { Kind = PartKind.Cpu, Name = "Example CPU 7", Slot = "U1" },
            new() { Kind = PartKind.Gpu, Name = "Example Graphics", Code = "VEN_0EEE&DEV_0E02" },
        ],
    };

    /// <summary>Both 16 GB sticks came back as 8 GB sticks; everything else is untouched.</summary>
    public static Snapshot LaptopWithSmallerRam()
    {
        var s = Laptop();
        return s with
        {
            Taken = s.Taken.AddDays(4),
            Parts = [Stick("Slot 1", "EX20B611", 8, "EX-RAM4800-8"), Stick("Slot 2", "EX20B6F4", 8, "EX-RAM4800-8"), .. s.Parts.Where(p => p.Kind != PartKind.Ram)],
        };
    }

    /// <summary>A used laptop with a tired battery and a disk that reports errors.</summary>
    public static Snapshot WornLaptop()
    {
        var s = Laptop();
        var disk = Ssd("EXSSD0048213") with { Numbers = new() { ["health"] = 0, ["hours"] = 21_400, ["wear"] = 46, ["warning"] = 0, ["errors"] = 12 } };
        return s with { Parts = [.. s.Parts.Where(p => p.Kind is not (PartKind.Battery or PartKind.Disk)), Battery("EX90417", 41_000, 720), disk] };
    }

    private static SortedDictionary<string, string> One(string key, string? value) => value is null ? [] : new() { [key] = value };
}
