using RepairCheck.Core;

namespace RepairCheck.Tests;

public class BuyTests
{
    private static BuyRow Of(Part part) => BuyCheck.Look(new Snapshot { Parts = [part] }).Single(r => r.Kind == part.Kind);
    private static Part Disk(params (string, long)[] numbers) => Demo.Ssd("EXSSD0048213") with { Numbers = new(numbers.ToDictionary(n => n.Item1, n => n.Item2)) };

    [Theory]
    [InlineData(72_000, Finding.Good, 100L)] // more than promised is still 100
    [InlineData(56_000, Finding.Good, 80L)]
    [InlineData(55_000, Finding.Look, 78L)]
    public void Battery_wear(long full, Finding finding, long percent)
    {
        var row = Of(Demo.Battery("EX90417", full));
        Assert.Equal((finding, percent), (row.Finding, row.Args[0]));
    }

    [Fact]
    public void What_is_not_reported_is_not_known()
    {
        Assert.Equal(Finding.NotKnown, Of(Demo.Battery("EX90417") with { Numbers = [] }).Finding);
        Assert.Equal(Finding.NotKnown, Of(Disk()).Finding);
        Assert.Equal(Finding.Info, Of(Disk(("health", 0))).Finding);
        Assert.Equal(Finding.NotKnown, BuyCheck.Look(new Snapshot { Unreadable = [PartKind.Battery] }).Single(r => r.Kind == PartKind.Battery).Finding);
        Assert.Equal(Finding.Look, BuyCheck.Look(new Snapshot()).Single(r => r.Kind == PartKind.Battery).Finding);
    }

    [Fact]
    public void Disk_health()
    {
        Assert.Equal(Finding.Good, Of(Disk(("health", 0), ("wear", 3), ("errors", 0), ("warning", 0))).Finding);
        Assert.Equal("DiskWorn", Of(Disk(("health", 0), ("wear", 91))).NoteKey);
        Assert.Equal("DiskErrors", Of(Disk(("health", 0), ("wear", 3), ("errors", 5))).NoteKey);
        Assert.Equal("DiskWarning", Of(Disk(("health", 0), ("warning", 4))).NoteKey);
        Assert.Equal("DiskWarning", Of(Disk(("health", 1))).NoteKey);
    }

    [Fact]
    public void Report_is_safe_html()
    {
        var html = Report.Html("A <b> title", ["x & y"], [new ReportRow("Disk", "Same", "Green", ["<script>alert(1)</script>", ""])], [""], "1.0.0");
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("A &lt;b&gt; title", html);
        Assert.Contains("x &amp; y", html);
    }
}
