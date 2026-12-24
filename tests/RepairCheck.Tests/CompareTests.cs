using RepairCheck.Core;
using static RepairCheck.Core.RowStatus;

namespace RepairCheck.Tests;

/// <summary>All parts here are made up.</summary>
public class CompareTests
{
    private static Snapshot With(params Part[] parts) => new() { Taken = DateTimeOffset.UnixEpoch, Parts = [.. parts] };

    /// <summary>The demo laptop with every part of one kind replaced by these.</summary>
    private static Snapshot Swap(PartKind kind, params Part[] parts)
    {
        var s = Demo.Laptop();
        return s with { Parts = [.. s.Parts.Where(p => p.Kind != kind), .. parts] };
    }

    private static List<Row> Rows(PartKind kind, Snapshot before, Snapshot after) => Comparer.Compare(before, after).Where(r => r.Kind == kind).ToList();
    private static RowStatus[] Statuses(PartKind kind, Snapshot before, Snapshot after) => Rows(kind, before, after).Select(r => r.Status).Order().ToArray();
    private static bool Has(Row row, NoteCode code) => row.Notes.Any(n => n.Code == code);

    private static void NoAlarm(Snapshot before, Snapshot after) =>
        Assert.DoesNotContain(Comparer.Compare(before, after), r => r.Status is Changed or Missing);

    private static Part One(PartKind kind) => Demo.Laptop().Of(kind).Single();

    [Fact]
    public void Nothing_changed_gives_no_alarm()
    {
        var rows = Comparer.Compare(Demo.Laptop(), Demo.Laptop());
        Assert.Equal(10, rows.Count);
        Assert.Equal(7, rows.Count(r => r.Status == Same));      // two sticks, disk, battery, Wi-Fi, board, laptop
        Assert.Equal(3, rows.Count(r => r.Status == SameModel)); // screen, processor, graphics
    }

    // ---- RAM ----

    [Fact]
    public void Smaller_ram_is_changed_and_nothing_else_is()
    {
        var rows = Comparer.Compare(Demo.Laptop(), Demo.LaptopWithSmallerRam());
        Assert.Equal(2, rows.Count(r => r.Status == Changed));
        Assert.All(rows.Where(r => r.Status == Changed), r => { Assert.Equal(PartKind.Ram, r.Kind); Assert.True(Has(r, NoteCode.SizeDiffers)); });
        Assert.DoesNotContain(rows, r => r.Status == Missing);
    }

    [Fact]
    public void One_stick_gone_is_missing_and_the_other_is_same()
    {
        var after = Swap(PartKind.Ram, Demo.Stick("Slot 1", "EX51A7D9")); // the remaining stick also moved
        Assert.Equal([Same, Missing], Statuses(PartKind.Ram, Demo.Laptop(), after));
    }

    [Fact]
    public void Same_model_with_another_serial_is_changed()
    {
        var after = Swap(PartKind.Ram, Demo.Stick("Slot 1", "EX51A7C3"), Demo.Stick("Slot 2", "EX99FF10"));
        Assert.Equal([Same, Changed], Statuses(PartKind.Ram, Demo.Laptop(), after));
    }

    [Fact]
    public void Swapped_slots_are_the_same_parts()
    {
        var after = Swap(PartKind.Ram, Demo.Stick("Slot 1", "EX51A7D9"), Demo.Stick("Slot 2", "EX51A7C3"));
        var rows = Rows(PartKind.Ram, Demo.Laptop(), after);
        Assert.All(rows, r => { Assert.Equal(Same, r.Status); Assert.True(Has(r, NoteCode.SlotMoved)); });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("0x00000000")]
    [InlineData("FFFFFFFF")]
    [InlineData("12345678")]
    [InlineData("01234567")]
    [InlineData("SerNum00")]
    [InlineData("Unknown")]
    [InlineData("To Be Filled By O.E.M.")]
    [InlineData("Default string")]
    [InlineData("Not Specified")]
    [InlineData("0001")]
    [InlineData("\u0001\u0002\u0003\u0004\u0005")]
    public void A_serial_without_meaning_is_never_same_and_never_changed(string? filler)
    {
        var blank = With(Demo.Stick("Slot 1", filler));
        var good = With(Demo.Stick("Slot 1", "EX51A7C3"));
        Assert.Equal([SameModel], Statuses(PartKind.Ram, blank, blank));
        Assert.Equal([SameModel], Statuses(PartKind.Ram, good, blank));
        Assert.Equal([SameModel], Statuses(PartKind.Ram, blank, good));
    }

    [Fact]
    public void A_serial_shared_by_two_sticks_proves_nothing()
    {
        var twins = With(Demo.Stick("Slot 1", "EX51A7C3"), Demo.Stick("Slot 2", "EX51A7C3"));
        Assert.Equal([SameModel, SameModel], Statuses(PartKind.Ram, twins, twins));
        // and it still proves nothing when only one of the two is left
        Assert.Equal([SameModel, Missing], Statuses(PartKind.Ram, twins, With(Demo.Stick("Slot 1", "EX51A7C3"))));
    }

    [Fact]
    public void Blank_serials_with_another_size_are_changed() =>
        Assert.Equal([Changed], Statuses(PartKind.Ram, With(Demo.Stick("Slot 1", null)), With(Demo.Stick("Slot 1", null, 8))));

    [Fact]
    public void Blank_serials_and_different_models_in_swapped_slots_give_no_alarm()
    {
        Part a = Demo.Stick("Slot 1", null, 16), b = Demo.Stick("Slot 2", null, 8, "EX-RAM4800-8");
        Assert.Equal([SameModel, SameModel], Statuses(PartKind.Ram, With(a, b), With(a with { Slot = "Slot 2" }, b with { Slot = "Slot 1" })));
    }

    [Fact]
    public void No_serial_and_no_part_number_is_not_known()
    {
        var bare = With(Demo.Stick("Slot 1", null, 16, "") with { Maker = null });
        Assert.Equal([NotKnown], Statuses(PartKind.Ram, bare, bare));
        Assert.Equal([NotKnown], Statuses(PartKind.Ram, With(Demo.Stick("Slot 1", null)), bare));
    }

    [Fact]
    public void A_stick_added_to_a_free_slot_is_reported_as_new()
    {
        var row = Rows(PartKind.Ram, With(Demo.Stick("Slot 1", "EX51A7C3")), With(Demo.Stick("Slot 1", "EX51A7C3"), Demo.Stick("Slot 2", "EX51A7D9"))).Single(r => r.Status == Changed);
        Assert.Null(row.Before);
        Assert.True(Has(row, NoteCode.NewPart));
    }

    [Fact]
    public void A_bios_update_that_prints_things_differently_is_no_alarm()
    {
        var before = With(Demo.Stick("DIMM A", "1A2B3C4D"), Demo.Stick("DIMM B", "0A2B3C4E"));
        var after = With(
            Demo.Stick("Channel0", "4D3C2B1A") with { Maker = "80CE" },          // bytes in the other order, maker as a number
            Demo.Stick("Channel1", "0xA2B3C4E", 16, "EX-RAM5600-16 A1")) with { BiosVersion = "EX200" };
        var rows = Rows(PartKind.Ram, before, after);
        Assert.All(rows, r => { Assert.Equal(Same, r.Status); Assert.False(Has(r, NoteCode.SlotMoved)); });
    }

    // ---- disks ----

    [Fact]
    public void Another_ssd_is_changed()
    {
        Assert.Equal([Changed], Statuses(PartKind.Disk, Demo.Laptop(), Swap(PartKind.Disk, Demo.Ssd("EXSSD0099999"))));
        Assert.Equal([Changed], Statuses(PartKind.Disk, Demo.Laptop(), Swap(PartKind.Disk, Demo.Ssd("EXOTHER55501", "OTHER DISK 500", 500_107_862_016))));
    }

    [Fact]
    public void Another_disk_driver_is_no_alarm()
    {
        var before = With(Demo.Ssd("EXSSD0048213") with { Ids = new() { ["serial"] = "EXSSD0048213", ["eui"] = "0011_2233_4455_6677." } });
        var suffix = With(Demo.Ssd("EXSSD0048213_00000001"));
        var euiOnly = With(Demo.Ssd(null) with { Ids = new() { ["eui"] = "0011_2233_4455_6677." } });
        Assert.Equal([Same], Statuses(PartKind.Disk, before, suffix));
        Assert.Equal([SameModel], Statuses(PartKind.Disk, before, euiOnly)); // cheap disks can share an eui, so equal is not proof
        Assert.Equal([SameModel], Statuses(PartKind.Disk, suffix, euiOnly)); // two kinds of number cannot be compared
    }

    [Fact]
    public void External_devices_give_no_alarm()
    {
        var plugged = Demo.Laptop() with { ExternalDisks = 2, ExternalScreens = 2, ExternalGraphics = 1 };
        NoAlarm(Demo.Laptop(), plugged);
        NoAlarm(plugged, Demo.Laptop());

        var box = Demo.Ssd("EXBOX0000777", "EXAMPLE BOX 2000", 2_000_398_934_016) with { MaybeExternal = true };
        var with = Swap(PartKind.Disk, Demo.Ssd("EXSSD0048213"), box);
        Assert.Equal([Same, NotKnown], Statuses(PartKind.Disk, Demo.Laptop(), with));
        Assert.Equal([Same, NotKnown], Statuses(PartKind.Disk, with, Demo.Laptop()));
        var otherBox = Swap(PartKind.Disk, Demo.Ssd("EXSSD0048213"), box with { Ids = new() { ["serial"] = "EXBOX0000888" } });
        NoAlarm(with, otherBox);
    }

    [Fact]
    public void Disk_removed_and_only_an_external_one_left_is_missing() =>
        Assert.Equal([Missing, NotKnown], Statuses(PartKind.Disk, With(Demo.Ssd("EXSSD0048213")), With(Demo.Ssd("EXBOX0000777") with { MaybeExternal = true })));

    // ---- battery ----

    [Fact]
    public void Battery_wear_is_no_alarm()
    {
        var row = Rows(PartKind.Battery, Demo.Laptop(), Swap(PartKind.Battery, Demo.Battery("EX90417", 60_500, 146))).Single();
        Assert.Equal(Same, row.Status);
        Assert.Single(row.Notes);
    }

    [Fact]
    public void Another_battery_is_changed_and_no_battery_is_missing()
    {
        Assert.Equal([Changed], Statuses(PartKind.Battery, Demo.Laptop(), Swap(PartKind.Battery, Demo.Battery("EX55555A", 70_000, 1))));
        Assert.Equal([Missing], Statuses(PartKind.Battery, Demo.Laptop(), Swap(PartKind.Battery)));
    }

    [Fact]
    public void Battery_without_serial_says_so_but_mentions_a_drop_in_cycles()
    {
        var before = Swap(PartKind.Battery, Demo.Battery(null, 40_000, 300));
        var row = Rows(PartKind.Battery, before, Swap(PartKind.Battery, Demo.Battery(null, 70_000, 2))).Single();
        Assert.Equal(SameModel, row.Status);
        Assert.True(Has(row, NoteCode.CyclesWentDown));
    }

    // ---- screen, Wi-Fi, board, processor, graphics ----

    [Fact]
    public void Screens_are_never_called_same_by_serial_but_a_difference_counts()
    {
        var screen = One(PartKind.Screen) with { Ids = new() { ["serial"] = "EXPANEL12", ["made"] = "2024-20" } };
        var s = Swap(PartKind.Screen, screen);
        Assert.Equal([SameModel], Statuses(PartKind.Screen, s, s));
        Assert.Equal([Changed], Statuses(PartKind.Screen, s, Swap(PartKind.Screen, screen with { Ids = new() { ["serial"] = "EXPANEL12", ["made"] = "2025-03" } })));
        Assert.Equal([Changed], Statuses(PartKind.Screen, s, Swap(PartKind.Screen, screen with { Code = "OTH-9999" })));
    }

    [Fact]
    public void Closed_lid_is_not_a_missing_screen()
    {
        Assert.Equal([NotKnown], Statuses(PartKind.Screen, Demo.Laptop(), Swap(PartKind.Screen)));
        Assert.Equal([NotKnown], Statuses(PartKind.Screen, Swap(PartKind.Screen), Demo.Laptop()));
    }

    [Fact]
    public void Fresh_windows_without_drivers_is_no_alarm()
    {
        var s = Demo.Laptop();
        var fresh = s with
        {
            Parts = [.. s.Parts.Select(p => p.Kind switch
            {
                PartKind.WiFi => p with { Name = "Network Controller", Ids = [] },
                PartKind.Gpu => p with { Name = "Microsoft Basic Display Adapter" },
                _ => p,
            })],
        };
        NoAlarm(s, fresh);
        Assert.Equal([SameModel], Statuses(PartKind.WiFi, s, fresh));
    }

    [Fact]
    public void Wifi_with_a_random_address_proves_nothing()
    {
        Part Card(string mac) => One(PartKind.WiFi) with { Ids = new() { ["mac"] = mac } };
        Assert.Equal([SameModel], Statuses(PartKind.WiFi, With(Card("021122AB45CD")), With(Card("0611FFAB45CE"))));
        Assert.Equal([Changed], Statuses(PartKind.WiFi, With(Card("001122AB45CD")), With(Card("001122AB45CE"))));
    }

    [Fact]
    public void Board_that_only_repeats_the_laptop_serial_is_not_called_same()
    {
        var s = Swap(PartKind.Board, One(PartKind.Board) with { Ids = new() { ["serial"] = "EXLAP30951" } });
        var row = Rows(PartKind.Board, s, s with { BiosVersion = "EX200" }).Single();
        Assert.Equal(SameModel, row.Status);
        Assert.True(Has(row, NoteCode.BoardSerialIsLaptopSerial));
        Assert.True(Has(row, NoteCode.BiosVersionChanged));
        Assert.Equal([Same], Statuses(PartKind.Laptop, s, s));
    }

    [Fact]
    public void Another_board_is_changed() =>
        Assert.Equal([Changed], Statuses(PartKind.Board, Demo.Laptop(), Swap(PartKind.Board, One(PartKind.Board) with { Ids = new() { ["serial"] = "EXBRD99999" } })));

    [Fact]
    public void Hidden_graphics_chip_is_not_missing()
    {
        var two = Swap(PartKind.Gpu, One(PartKind.Gpu), new Part { Kind = PartKind.Gpu, Name = "Example RTX", Code = "VEN_0EEE&DEV_0E99" });
        Assert.Equal([SameModel, NotKnown], Statuses(PartKind.Gpu, two, Demo.Laptop()));
        Assert.Equal([SameModel, NotKnown], Statuses(PartKind.Gpu, Demo.Laptop(), two));
    }

    // ---- patterns seen in public reports from other makers' laptops, with made-up numbers ----

    private static Snapshot BoardAndLaptop(string board, string laptop) =>
        With(One(PartKind.Board) with { Ids = new() { ["serial"] = board } }, One(PartKind.Laptop) with { Ids = new() { ["serial"] = laptop } });

    [Fact]
    public void Dell_boards_carry_the_laptop_number_and_their_own()
    {
        var s = BoardAndLaptop("/EXTAG77/CNEXAMPLE0123/", "EXTAG77");
        Assert.Equal([Same], Statuses(PartKind.Board, s, s));
        Assert.Equal([Same], Statuses(PartKind.Board, s, BoardAndLaptop("/NEWTG88/CNEXAMPLE0123/", "NEWTG88")));
        Assert.Equal([Changed], Statuses(PartKind.Board, s, BoardAndLaptop("/EXTAG77/CNEXAMPLE0999/", "EXTAG77")));
    }

    [Theory]
    [InlineData("123490EN400015")]
    [InlineData("Not Applicable")]
    [InlineData("Base Board Serial Number")]
    [InlineData("-")]
    public void Boards_with_a_filler_number_prove_nothing(string filler)
    {
        var s = BoardAndLaptop(filler, "EXLAP30951");
        Assert.Equal([SameModel], Statuses(PartKind.Board, s, s));
    }

    [Theory]
    [InlineData("Primary")]
    [InlineData("BAT")]
    [InlineData("standard")]
    [InlineData("ASUS Battery")]
    public void A_battery_name_shared_by_many_models_is_not_a_model(string name)
    {
        Snapshot B(string? serial, long cycles = 100) => With(Demo.Battery(serial, 50_000, cycles, name));
        Assert.Equal([NotKnown], Statuses(PartKind.Battery, B(null), B(null)));
        Assert.Equal([Same], Statuses(PartKind.Battery, B("40817 2021/03/10"), B("40817 2021/03/10")));
        Assert.Equal([Changed], Statuses(PartKind.Battery, B("40817 2021/03/10"), B("22345 2021/03/10")));
        Assert.Equal([NotKnown], Statuses(PartKind.Battery, B("00000 2021/03/10"), B("00000 2021/03/10"))); // only a date
    }

    [Fact]
    public void Short_battery_numbers_count_but_not_across_models()
    {
        Assert.Equal([Same], Statuses(PartKind.Battery, With(Demo.Battery("817")), With(Demo.Battery("817"))));
        Assert.Equal([Changed], Statuses(PartKind.Battery, With(Demo.Battery("817")), With(Demo.Battery("902"))));
        Assert.Equal([Changed], Statuses(PartKind.Battery, With(Demo.Battery("817")), With(Demo.Battery("817", code: "OTHERBAT55"))));
        Assert.Equal([SameModel], Statuses(PartKind.Battery, With(Demo.Battery("Unknown")), With(Demo.Battery("Unknown"))));
    }

    [Fact]
    public void Soldered_memory_with_one_number_for_all_chips_proves_nothing()
    {
        var s = With([.. Enumerable.Range(0, 8).Select(i => Demo.Stick("Chip " + i, "20416031", 2, "None"))]);
        Assert.All(Statuses(PartKind.Ram, s, s), x => Assert.Equal(NotKnown, x)); // no part number either
    }

    // ---- reading problems ----

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Parts_that_could_not_be_read_are_not_known_and_never_missing(bool first, bool second)
    {
        Snapshot Maybe(bool failed) => failed ? Swap(PartKind.Ram) with { Unreadable = [PartKind.Ram] } : Demo.Laptop();
        Assert.All(Statuses(PartKind.Ram, Maybe(first), Maybe(second)), s => Assert.Equal(NotKnown, s));
    }

    [Fact]
    public void Kinds_found_in_neither_check_are_not_known() => Assert.All(Comparer.Compare(With(), With()), r => Assert.Equal(NotKnown, r.Status));

    [Fact]
    public void Comparing_never_loses_a_part_whatever_the_mix()
    {
        // Every mix of up to three sticks from this pool, both ways round.
        Part[] pool = [Demo.Stick("Slot 1", "EX51A7C3"), Demo.Stick("Slot 2", "EX51A7D9"), Demo.Stick("Slot 1", null), Demo.Stick("Slot 2", "00000000", 8), Demo.Stick("Slot 3", null, 16, ""), Demo.Stick("Slot 3", "EX777A21", 8, "EX-RAM4800-8")];
        var mixes = Enumerable.Range(0, 1 << pool.Length).Select(m => pool.Where((_, i) => (m >> i & 1) == 1).ToArray()).Where(m => m.Length is > 0 and <= 3).ToList();
        foreach (var x in mixes)
            foreach (var y in mixes)
            {
                var rows = Rows(PartKind.Ram, With(x), With(y));
                Assert.Equal(x.Length, rows.Count(r => r.Before is not null));
                Assert.Equal(y.Length, rows.Count(r => r.After is not null));
                if (x == y) Assert.DoesNotContain(rows, r => r.Status is Changed or Missing);
            }
    }
}
