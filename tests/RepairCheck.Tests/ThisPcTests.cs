using RepairCheck.Core;
using Xunit.Abstractions;

namespace RepairCheck.Tests;

/// <summary>Reads the PC the tests run on. Prints kinds and reasons only, never a serial number or a model.</summary>
public class ThisPcTests(ITestOutputHelper output)
{
    /// <summary>Takes this PC's real parts and, in memory only, swaps or removes one at a time. Exactly that part must be reported.</summary>
    [Fact]
    public void One_swapped_or_missing_part_is_found_and_no_other_is_blamed()
    {
        var real = HardwareReader.Read();
        for (int i = 0; i < real.Parts.Count; i++)
        {
            var part = real.Parts[i];
            if (part.MaybeExternal) continue;
            bool shared = real.Parts.Where((p, k) => k != i && p.Kind == part.Kind).Any(p => p.Ids.Values.Any(part.Ids.Values.Contains));
            Snapshot Put(params Part[] instead) => real with { Parts = [.. real.Parts.Take(i), .. instead, .. real.Parts.Skip(i + 1)] };
            void Expect(string what, Snapshot after, RowStatus status)
            {
                var alarms = Comparer.Compare(real, after).Where(r => r.Status is RowStatus.Changed or RowStatus.Missing).ToList();
                output.WriteLine($"{part.Kind} {what}: {(alarms.Count == 0 ? "no alarm" : string.Join(", ", alarms.Select(a => a.Kind + " " + a.Status)))}");
                if (status is RowStatus.Changed or RowStatus.Missing) Assert.Equal((part.Kind, status), (Assert.Single(alarms).Kind, alarms[0].Status));
                else Assert.Empty(alarms);
            }

            // Another graphics chip counts as a swap only when it is from the same maker.
            string other = part.Kind == PartKind.Gpu ? part.Code!.Split('&')[0] + "&DEV_EX77" : "EXOTHERMODEL77";
            Expect("other model", Put(part with { Code = other, Name = "EXOTHERMODEL77", Ids = [] }), RowStatus.Changed);
            if (part.Size is { } size) Expect("half the size", Put(part with { Size = size / 2, Ids = [] }), RowStatus.Changed);
            if (!shared && part.Ids.Any(id => id.Key != "made" && Serials.IsUsable(id.Key, id.Value, part.Kind)))
                Expect("same model, other number", Put(part with { Ids = new(part.Ids.ToDictionary(id => id.Key, id => id.Key == "mac" ? "0011223AB4C5" : "EX7731Q9")) }), RowStatus.Changed);
            Expect("number not given", Put(part with { Ids = [] }), RowStatus.SameModel);
            Expect("gone", Put(), part.Kind is PartKind.Screen or PartKind.Gpu ? RowStatus.NotKnown : RowStatus.Missing);
        }
    }


    [Fact]
    public void Two_reads_with_nothing_changed_give_no_alarm()
    {
        var before = SnapshotFile.Open(SnapshotFile.Write(HardwareReader.Read())).Snapshot!;
        var after = HardwareReader.Read();
        var rows = Comparer.Compare(before, after);
        foreach (var r in rows)
            output.WriteLine($"{r.Kind}: {r.Status} ({string.Join(", ", r.Notes.Select(n => n.Code))}); numbers: {string.Join(", ", r.After?.Numbers.Keys.AsEnumerable() ?? [])}; ids: {string.Join(", ", r.After?.Ids.Select(i => $"{i.Key} {(Serials.IsUsable(i.Key, i.Value) ? "usable" : "not usable")}") ?? [])}");
        output.WriteLine($"Not readable: {string.Join(", ", after.Unreadable)}; external disks {after.ExternalDisks}, screens {after.ExternalScreens}, graphics {after.ExternalGraphics}");
        Assert.DoesNotContain(rows, r => r.Status is RowStatus.Changed or RowStatus.Missing);
    }
}
