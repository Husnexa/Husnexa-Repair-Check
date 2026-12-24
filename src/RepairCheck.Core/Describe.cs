using System.Globalization;

namespace RepairCheck.Core;

/// <summary>Puts a part into one short line. Of a serial number it shows at most four characters and never more than half.</summary>
public static class Describe
{
    public static string Line(Part p, Part? unlike = null, bool withUse = true)
    {
        var bits = new List<string>();
        if (p.Size is > 0) bits.Add(Text.Ltr(Size(p)));
        bits.Add(Name(p));
        if (withUse) bits.AddRange(Use(p));
        if (unlike is not null)
        {
            if (Difference(p, unlike) is { } serial) bits.Add(serial);
            if (p.Ids.TryGetValue("made", out var made)) bits.Add(Text.Get("part.made", Text.Ltr(made.Split('-')[0])));
        }
        return string.Join(" · ", bits);
    }

    private static string Name(Part p)
    {
        // The laptop's row is about its serial number; its name is enough. Codes are for comparing, except where they are the model.
        string? model = p.Kind is PartKind.WiFi or PartKind.Gpu or PartKind.Screen or PartKind.Laptop ? p.Name ?? p.Code : p.Code ?? p.Name;
        model = model?.Replace("(R)", "").Replace("(TM)", "");
        bool addMaker = p.Maker is not null && (model is null || !model.Contains(p.Maker.Split(' ')[0], StringComparison.OrdinalIgnoreCase));
        var name = string.Join(' ', new[] { addMaker ? p.Maker : null, model }.OfType<string>());
        return name.Length == 0 ? Text.Get("part.unnamed") : Text.Ltr(name);
    }

    private static IEnumerable<string> Use(Part p)
    {
        var n = p.Numbers;
        if (n.TryGetValue("fullMwh", out var full) && n.TryGetValue("designMwh", out var design))
            yield return Text.Get("part.battery", Round(full / 1000.0), Round(design / 1000.0));
        if (n.TryGetValue("cycles", out var cycles)) yield return Text.Get("part.cycles", cycles);
        if (n.TryGetValue("hours", out var hours)) yield return Text.Get("part.hours", hours.ToString("N0", CultureInfo.CurrentCulture));
        if (n.TryGetValue("health", out var health) && health is 1 or 2) yield return Text.Get("part.health." + health);
    }

    private static string Size(Part p)
    {
        double gb = p.Size!.Value / (p.Kind == PartKind.Ram ? 1024.0 * 1024 * 1024 : 1e9);
        return gb >= 1000 ? Round(gb / 1000) + " TB" : Math.Round(gb).ToString(CultureInfo.CurrentCulture) + " GB";
    }

    private static string Round(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>A few characters of the serial that differ from the other part's, or nothing when that would show too much.</summary>
    private static string? Difference(Part p, Part other)
    {
        foreach (var key in new[] { "serial", "mac" })
        {
            if (!p.Ids.TryGetValue(key, out var x) || !Serials.IsUsable(key, x, p.Kind)) continue;
            string mine = Serials.Tidy(x), theirs = Serials.Tidy(other.Ids.GetValueOrDefault(key));
            int n = Math.Min(4, Math.Min(mine.Length, theirs.Length == 0 ? 8 : theirs.Length) / 2);
            if (theirs.Length == 0 || mine[^n..] != theirs[^n..]) return Text.Get("part.serialEnds", Text.Ltr(mine[^n..]));
            if (mine[..n] != theirs[..n]) return Text.Get("part.serialStarts", Text.Ltr(mine[..n]));
        }
        return null;
    }
}
