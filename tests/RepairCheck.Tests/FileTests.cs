using RepairCheck.Core;

namespace RepairCheck.Tests;

public class FileTests
{
    private static readonly string Saved = SnapshotFile.Write(Demo.Laptop());

    [Fact]
    public void Saved_record_opens_with_nothing_lost()
    {
        var opened = SnapshotFile.Open(Saved);
        Assert.Equal(FileProblem.None, opened.Problem);
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", opened.Code);
        Assert.Equal(Saved, SnapshotFile.Write(opened.Snapshot!));
        Assert.DoesNotContain(Comparer.Compare(Demo.Laptop(), opened.Snapshot!), r => r.Status is RowStatus.Changed or RowStatus.Missing or RowStatus.NotKnown);
    }

    [Fact]
    public void Line_ends_and_byte_order_mark_from_a_phone_are_not_an_edit()
    {
        var opened = SnapshotFile.Open("\uFEFF" + Saved.Replace("\n", "\r\n") + "\r\n");
        Assert.Equal(FileProblem.None, opened.Problem);
        Assert.Equal(SnapshotFile.Open(Saved).Code, opened.Code);
    }

    [Theory]
    [InlineData("", FileProblem.Empty)]
    [InlineData("  \r\n ", FileProblem.Empty)]
    [InlineData("a shopping list", FileProblem.NotOurs)]
    [InlineData("REPAIRCHECK 1", FileProblem.Damaged)]
    [InlineData("REPAIRCHECK 1\nSEAL 00\n{}", FileProblem.Damaged)]
    [InlineData("REPAIRCHECK 2\nSEAL 00\n{}", FileProblem.NewerVersion)]
    [InlineData("REPAIRCHECK x\nSEAL 00\n{}", FileProblem.Damaged)]
    public void Other_files_are_refused_with_the_right_reason(string text, FileProblem problem) => Assert.Equal(problem, SnapshotFile.Open(text).Problem);

    [Fact]
    public void Every_kind_of_damage_is_noticed()
    {
        Assert.Equal(FileProblem.Damaged, SnapshotFile.Open(Saved.Replace("EX51A7C3", "EX51A7C4")).Problem);
        Assert.Equal(FileProblem.Damaged, SnapshotFile.Open(Saved[..(Saved.Length / 2)]).Problem);
        Assert.Equal(FileProblem.Damaged, SnapshotFile.Open(Saved + "x").Problem);
        for (int i = 14; i < Saved.TrimEnd().Length; i += 37)
        {
            var broken = Saved.ToCharArray();
            broken[i] = broken[i] == '#' ? '!' : '#';
            Assert.Equal(FileProblem.Damaged, SnapshotFile.Open(new string(broken)).Problem);
        }
    }

    [Fact]
    public void A_careful_edit_with_a_new_seal_passes_the_seal_but_not_the_owners_code()
    {
        var forged = SnapshotFile.Open(SnapshotFile.Write(Demo.LaptopWithSmallerRam()));
        Assert.Equal(FileProblem.None, forged.Problem); // the honest limit of a seal kept inside the file
        Assert.False(SnapshotFile.CodesMatch(forged.Code, SnapshotFile.Open(Saved).Code));
    }

    [Theory]
    [InlineData("0A1B-2C3D-4E5F", true)]
    [InlineData(" oaib 2c3d4e5f ", true)]
    [InlineData("0A1B-2C3D-4E5G", false)]
    [InlineData("0A1B", false)]
    [InlineData("", false)]
    public void Codes_forgive_typing_style_only(string typed, bool match) => Assert.Equal(match, SnapshotFile.CodesMatch("0A1B-2C3D-4E5F", typed));

    [Fact]
    public void Every_message_has_words()
    {
        var keys = Enum.GetNames<NoteCode>().Select(n => "note." + n)
            .Concat(Enum.GetNames<RowStatus>().Select(n => "status." + n))
            .Concat(Enum.GetNames<PartKind>().Select(n => "kind." + n))
            .Concat(Enum.GetNames<FileProblem>().Where(n => n != "None").Select(n => "file." + n));
        Assert.All(keys, k => Assert.Contains(k, Text.Keys));
    }

    [Fact]
    public void Every_language_has_the_same_messages_and_blanks()
    {
        static Dictionary<string, string> Words(string language)
        {
            using var stream = typeof(Text).Assembly.GetManifestResourceStream("Lang." + language)!;
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        }
        static string Blanks(string s) => string.Concat(System.Text.RegularExpressions.Regex.Matches(s, @"\{\d\}").Select(m => m.Value).Order());

        var english = Words("en");
        Assert.Contains("ur", Text.Languages);
        foreach (var other in Text.Languages.Select(Words))
        {
            Assert.Equal(english.Keys.Order(), other.Keys.Order());
            Assert.All(english, w => Assert.Equal(Blanks(w.Value), Blanks(other[w.Key])));
            Assert.All(other, w => Assert.False(string.IsNullOrWhiteSpace(w.Value), w.Key));
        }
    }

    [Fact]
    public void Lines_hide_serials_unless_asked_and_then_show_four_characters()
    {
        var stick = Demo.Stick("Slot 1", "EX51A7C3");
        Assert.DoesNotContain("A7C3", Describe.Line(stick));
        Assert.Contains("A7C3", Describe.Line(stick, unlike: new Part { Kind = PartKind.Disk }));
        Assert.DoesNotContain("EX51A7C3", Describe.Line(stick, unlike: new Part { Kind = PartKind.Disk }));
    }
}
