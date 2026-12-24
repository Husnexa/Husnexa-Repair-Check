using RepairCheck.Core;
using static RepairCheck.Core.RowStatus;

namespace RepairCheck.Tests;

/// <summary>Cases found in the review before the first release. All numbers are made up.</summary>
[Collection("alone")]
public class ReviewTests
{
    private static Part P(PartKind kind, string? code, string? serial = null, string? slot = null, bool box = false) => new()
    {
        Kind = kind, Name = code, Code = code, Slot = slot, MaybeExternal = box, Ids = serial is null ? [] : new() { ["serial"] = serial },
    };

    private static Snapshot S(params Part[] parts) => new() { Parts = [.. parts] };
    private static List<Row> Rows(Snapshot b, Snapshot a, PartKind kind) => [.. Comparer.Compare(b, a).Where(r => r.Kind == kind)];

    [Theory]
    [InlineData("123456789012")]
    [InlineData("1234567890123456")]
    [InlineData("BSN12345678901234567")]
    [InlineData("SSN12345678901234567")]
    [InlineData("MB-1234567890")]
    [InlineData("NB-1234567890")]
    [InlineData("SN1234567890")]
    [InlineData("ABCDEF0123456789")]
    [InlineData("65535")]
    [InlineData("4294967295")]
    [InlineData("98765432")]
    public void Typed_in_numbers_prove_nothing(string filler)
    {
        foreach (var kind in new[] { PartKind.Ram, PartKind.Disk, PartKind.Battery, PartKind.Board, PartKind.Laptop })
        {
            Assert.False(Serials.IsUsable("serial", filler, kind));
            Assert.Equal(SameModel, Rows(S(P(kind, "EX-5000", filler)), S(P(kind, "EX-5000", filler)), kind).Single().Status);
            Assert.Equal(SameModel, Rows(S(P(kind, "EX-5000", filler)), S(P(kind, "EX-5000", "EX83KQ71")), kind).Single().Status);
        }
    }

    [Fact]
    public void A_battery_that_gives_only_its_date_has_no_number()
    {
        Assert.False(Serials.IsUsable("serial", "2021/03/10", PartKind.Battery));
        Assert.False(Serials.IsUsable("serial", "00000 2021/03/10", PartKind.Battery));
        Assert.True(Serials.IsUsable("serial", "53741 2021/03/10", PartKind.Battery));
    }

    [Theory]
    [InlineData(PartKind.Ram, "PartNum0")]
    [InlineData(PartKind.Ram, "Array1_PartNumber0")]
    [InlineData(PartKind.Board, "Base Board Product Name")]
    [InlineData(PartKind.Board, "Type2 - Board Product Name1")]
    [InlineData(PartKind.Board, "Not Available")]
    [InlineData(PartKind.Board, "INVALID")]
    [InlineData(PartKind.Board, "OEM")]
    [InlineData(PartKind.Laptop, "System Product Name")]
    [InlineData(PartKind.Battery, "Battery 0")]
    [InlineData(PartKind.Battery, "Li-ion Battery")]
    [InlineData(PartKind.Battery, "UNKNOWN BATTERY")]
    [InlineData(PartKind.Battery, "Rechargeable")]
    [InlineData(PartKind.Battery, "Primary")]
    public void A_filler_name_is_no_model(PartKind kind, string name)
    {
        Assert.Equal(NotKnown, Rows(S(P(kind, name)), S(P(kind, name)), kind).Single().Status);
        Assert.Equal(NotKnown, Rows(S(P(kind, name)), S(P(kind, "EX-5000")), kind).Single().Status);
    }

    [Theory]
    [InlineData(PartKind.Battery, "BAT5B11C")]
    [InlineData(PartKind.Battery, "DELL EX9K23")]
    [InlineData(PartKind.Board, "0EX5F1")]
    [InlineData(PartKind.Ram, "HMA81GS6AFR8N-UH")]
    public void A_real_name_stays_a_model(PartKind kind, string name) =>
        Assert.Equal(SameModel, Rows(S(P(kind, name)), S(P(kind, name)), kind).Single().Status);

    [Fact]
    public void Same_board_text_is_never_changed_when_the_laptop_number_is_missing_once()
    {
        var full = S(P(PartKind.Board, "0EX5F1", "/EXTAG77/CNEXAMPLE0123/"), P(PartKind.Laptop, "Example 7480", "EXTAG77"));
        var blank = S(P(PartKind.Board, "0EX5F1", "/EXTAG77/CNEXAMPLE0123/"), P(PartKind.Laptop, "Example 7480"));
        var other = S(P(PartKind.Board, "0EX5F1", "/EXTAG77/CNEXAMPLE0999/"), P(PartKind.Laptop, "Example 7480"));
        Assert.Equal(Same, Rows(full, blank, PartKind.Board).Single().Status);
        Assert.Equal(Same, Rows(blank, full, PartKind.Board).Single().Status);
        Assert.Equal(Changed, Rows(full, other, PartKind.Board).Single().Status);
    }

    [Fact]
    public void A_graphics_mode_is_no_swap_but_another_chip_of_the_same_maker_is()
    {
        var builtIn = S(P(PartKind.Gpu, "VEN_8086&DEV_9A49"));
        var extra = S(P(PartKind.Gpu, "VEN_10DE&DEV_1F97"));
        Assert.All(Rows(builtIn, extra, PartKind.Gpu).Concat(Rows(extra, builtIn, PartKind.Gpu)), r => Assert.Equal(NotKnown, r.Status));
        Assert.Equal(Changed, Rows(extra, S(P(PartKind.Gpu, "VEN_10DE&DEV_2520")), PartKind.Gpu).Single().Status);
    }

    [Theory]
    [InlineData(PartKind.Ram)]
    [InlineData(PartKind.Disk)]
    [InlineData(PartKind.Battery)]
    public void A_number_seen_only_once_is_mentioned(PartKind kind)
    {
        var row = Rows(S(P(kind, "EX-5000", "EX51A7C3")), S(P(kind, "EX-5000", "00000000")), kind).Single();
        Assert.Equal(SameModel, row.Status);
        Assert.Contains(row.Notes, n => n.Code == NoteCode.SerialReadOnce);
    }

    [Fact]
    public void Same_model_is_not_claimed_when_the_model_is_unknown()
    {
        var row = Rows(S(P(PartKind.Battery, "Primary", "53741 2013/03/10")), S(P(PartKind.Battery, "Primary", "22817 2013/03/10")), PartKind.Battery).Single();
        Assert.Equal(Changed, row.Status);
        Assert.Contains(row.Notes, n => n.Code == NoteCode.OnlySerialDiffers);
        // The two lines must show where the numbers differ, not the date they share.
        Assert.NotEqual(Describe.Line(row.Before!, row.After), Describe.Line(row.After!, row.Before));
    }

    [Theory]
    [InlineData("817", "905")]
    [InlineData("3840", "3841")]
    [InlineData("EX51A7C3", "EX51A7C4")]
    [InlineData("EXAMPLE12700001", "EXAMPLE99900001")]
    public void At_most_half_of_a_number_is_shown(string x, string y)
    {
        foreach (var (mine, other) in new[] { (x, y), (y, x) })
        {
            var line = Describe.Line(P(PartKind.Battery, "Pack", mine), P(PartKind.Battery, "Pack", other));
            Assert.DoesNotContain(mine[..(mine.Length / 2 + 1)], line);
            Assert.DoesNotContain(mine[^(mine.Length / 2 + 1)..], line);
        }
    }

    [Fact]
    public void Two_different_disks_that_may_be_in_a_box_are_shown_in_one_row()
    {
        var row = Rows(S(P(PartKind.Disk, "EXAMPLE A1", "EX83KQ71", box: true)), S(P(PartKind.Disk, "EXAMPLE A1", "EX94LR82", box: true)), PartKind.Disk).Single();
        Assert.Equal(NotKnown, row.Status);
        Assert.Contains(row.Notes, n => n.Code == NoteCode.ExternalDiffers);
    }

    [Fact]
    public void A_battery_that_got_much_better_is_mentioned()
    {
        static Part Pack(long full) => new() { Kind = PartKind.Battery, Name = "EX-5000", Code = "EX-5000", Numbers = new() { ["designMwh"] = 50_000, ["fullMwh"] = full } };
        Assert.Contains(Rows(S(Pack(21_500)), S(Pack(50_000)), PartKind.Battery).Single().Notes, n => n.Code == NoteCode.CapacityWentUp);
        Assert.DoesNotContain(Rows(S(Pack(41_000)), S(Pack(43_000)), PartKind.Battery).Single().Notes, n => n.Code == NoteCode.CapacityWentUp);
    }

    [Fact]
    public void The_same_number_on_another_memory_model_is_not_called_the_same()
    {
        var row = Rows(S(P(PartKind.Ram, "EX-RAM5600-16", "EX51A7C3")), S(P(PartKind.Ram, "KD-4800S-16", "EX51A7C3")), PartKind.Ram).Single();
        Assert.Equal(NotKnown, row.Status);
        Assert.Contains(row.Notes, n => n.Code == NoteCode.SerialAndModelDisagree);
        // A name cut short is not a contradiction.
        Assert.Equal(Same, Rows(S(P(PartKind.Ram, "EX-RAM5600-16", "EX51A7C3")), S(P(PartKind.Ram, "EX-RAM5600", "EX51A7C3")), PartKind.Ram).Single().Status);
    }

    [Theory]
    [InlineData("S4OEMNX0M52918", true)]
    [InlineData("OEM", false)]
    [InlineData("OEM1234", false)]
    [InlineData("OEM NUMBER", false)]
    [InlineData("NONENONE", false)]
    [InlineData("TEST0001", false)]
    public void Short_filler_words_inside_a_real_number_do_not_spoil_it(string serial, bool usable) => Assert.Equal(usable, Serials.IsUsable("serial", serial, PartKind.Disk));

    [Fact]
    public void A_wifi_card_in_a_dock_is_no_alarm_and_an_own_card_marked_removable_is_still_recognised()
    {
        static Part Card(string mac, bool outside) => new() { Kind = PartKind.WiFi, Name = "Example card", Code = "VEN_0EEE&DEV_0E01", MaybeExternal = outside, Ids = new() { ["mac"] = mac } };
        Assert.Equal(Same, Rows(S(Card("001122AB45CD", true)), S(Card("001122AB45CD", true)), PartKind.WiFi).Single().Status);
        Assert.All(Rows(S(Card("001122AB45CD", false)), S(Card("001122AB45CD", false), Card("001122AB99EE", true)), PartKind.WiFi), r => Assert.True(r.Status is Same or NotKnown));
        Assert.Contains(Rows(S(Card("001122AB45CD", false)), S(Card("001122AB99EE", true)), PartKind.WiFi), r => r.Status == Missing);
    }

    [Fact]
    public void A_record_with_an_empty_id_is_refused()
    {
        var bad = S(new Part { Kind = PartKind.Disk, Name = "EX-5000", Code = "EX-5000", Ids = new() { ["made"] = null! } });
        Assert.Null(SnapshotFile.Open(SnapshotFile.Write(bad)).Snapshot);
    }
}
