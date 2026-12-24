namespace RepairCheck.Core;

public enum Finding { Good, Look, Info, NotKnown }

public sealed record BuyRow(PartKind Kind, Finding Finding, Part? Part, string? NoteKey, params object[] Args);

/// <summary>What is worth knowing about a used laptop. It reports what the parts say and never guesses a price or a cause.</summary>
public static class BuyCheck
{
    public const int GoodBatteryPercent = 80;
    public const int WornDiskPercent = 80;

    public static IReadOnlyList<BuyRow> Look(Snapshot s) => Enum.GetValues<PartKind>().SelectMany(kind =>
    {
        if (s.Unreadable.Contains(kind)) return [new BuyRow(kind, Finding.NotKnown, null, "NotRead")];
        var parts = s.Of(kind).ToList();
        if (parts.Count == 0) return [kind == PartKind.Battery ? new(kind, Finding.Look, null, "NoBattery") : new BuyRow(kind, Finding.NotKnown, null, "NotFound")];
        return parts.Select(p => kind switch { PartKind.Battery => Battery(p), PartKind.Disk => Disk(p), _ => new BuyRow(kind, Finding.Info, p, null) });
    }).ToList();

    private static BuyRow Battery(Part p)
    {
        if (!p.Numbers.TryGetValue("designMwh", out var design) || !p.Numbers.TryGetValue("fullMwh", out var full) || design <= 0 || full <= 0)
            return new(p.Kind, Finding.NotKnown, p, "BatteryUnknown");
        long percent = Math.Min(100, full * 100 / design); // a new battery often holds a little more than it promises
        return percent >= GoodBatteryPercent ? new(p.Kind, Finding.Good, p, "BatteryGood", percent) : new(p.Kind, Finding.Look, p, "BatteryWorn", percent);
    }

    private static BuyRow Disk(Part p)
    {
        long? N(string key) => p.Numbers.TryGetValue(key, out var v) ? v : null;
        if (N("health") is 1 or 2 || N("warning") > 0) return new(p.Kind, Finding.Look, p, "DiskWarning");
        if (N("errors") > 0) return new(p.Kind, Finding.Look, p, "DiskErrors", N("errors")!);
        if (N("wear") is { } wear) return new(p.Kind, wear >= WornDiskPercent ? Finding.Look : Finding.Good, p, wear >= WornDiskPercent ? "DiskWorn" : "DiskGood", wear);
        return N("health") == 0 ? new(p.Kind, Finding.Info, p, "DiskHealthy") : new(p.Kind, Finding.NotKnown, p, "DiskUnknown");
    }
}
