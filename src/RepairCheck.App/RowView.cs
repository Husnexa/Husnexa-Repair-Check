using System.Windows;
using System.Windows.Media;
using RepairCheck.Core;

namespace RepairCheck.App;

/// <summary>One row, ready to show.</summary>
public sealed class RowView
{
    public string Kind { get; private init; } = "";
    public string Line { get; private init; } = "";
    public string Before { get; private init; } = "";
    public string After { get; private init; } = "";
    public string Notes { get; private init; } = "";
    public string Status { get; private init; } = "";
    public string Icon { get; private init; } = "";
    /// <summary>Green, Grey, Amber or Red.</summary>
    public string Tone { get; private init; } = "Grey";
    public Brush PillBack => Colour(Tone + "Bg");
    public Brush PillInk => Colour(Tone);
    public Visibility PillShown => Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NotesShown => Notes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string BeforeLabel => Text.Get("row.before");
    public string AfterLabel => Text.Get("row.after");
    public Visibility PairShown => Before.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LineShown => Line.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static RowView Of(Row row)
    {
        bool pair = row.Status is RowStatus.Changed or RowStatus.Missing || (row.Status == RowStatus.NotKnown && row.Before is not null && row.After is not null);
        string before = "", after = "", line = "";
        if (pair)
        {
            // Four characters of the serial only where the two parts would otherwise look alike.
            bool alike = row.Before is not null && row.After is not null && Describe.Line(row.Before, withUse: false) == Describe.Line(row.After, withUse: false);
            before = row.Before is null ? Text.Get("row.nothing") : Describe.Line(row.Before, alike ? row.After : null, withUse: false);
            after = row.After is null ? Text.Get("row.nothing") : Describe.Line(row.After, alike ? row.Before : null, withUse: false);
        }
        else if ((row.After ?? row.Before) is { } part) line = Describe.Line(part);

        var (icon, colour) = row.Status switch
        {
            RowStatus.Same => ("\uE73E", "Green"),
            RowStatus.SameModel => ("\uE73E", "Grey"),
            RowStatus.Changed => ("\uE8AB", "Red"),
            RowStatus.Missing => ("\uE711", "Red"),
            _ => ("\uE9CE", "Grey"),
        };
        return new RowView
        {
            Kind = Text.Get("kind." + row.Kind), Line = line, Before = before, After = after,
            Notes = string.Join(" ", row.Notes.Select(Text.Of)),
            Status = Text.Get("status." + row.Status), Icon = icon, Tone = colour,
        };
    }

    /// <summary>A row of the "what was recorded" list: how well this part can be recognised later.</summary>
    public static RowView Recorded(Snapshot s, PartKind kind, Part? part)
    {
        string how = s.Unreadable.Contains(kind) ? "unread" : part is null ? "none" : Comparer.HasOwnSerial(s, part) ? "serial" : "model";
        return new RowView
        {
            Kind = Text.Get("kind." + kind), Line = part is null ? "" : Describe.Line(part),
            Notes = Text.Get("detail." + how), Status = Text.Get("pill." + how),
            Icon = how == "serial" ? "\uE73E" : how == "model" ? "\uE946" : "\uE9CE",
            Tone = how == "serial" ? "Green" : "Grey",
        };
    }

    /// <summary>A row of the "before you buy" list.</summary>
    public static RowView ToBuy(BuyRow row)
    {
        var (icon, colour) = row.Finding switch
        {
            Finding.Good => ("\uE73E", "Green"),
            Finding.Look => ("\uE7BA", "Amber"),
            Finding.Info => ("\uE946", "Grey"),
            _ => ("\uE9CE", "Grey"),
        };
        return new RowView
        {
            Kind = Text.Get("kind." + row.Kind), Line = row.Part is null ? "" : Describe.Line(row.Part),
            Notes = row.NoteKey is null ? "" : Text.Get("buy.note." + row.NoteKey, row.Args), Status = row.Finding == Finding.Info ? "" : Text.Get("buy." + row.Finding), Icon = icon, Tone = colour,
        };
    }

    public ReportRow ForReport() => new(Kind, Status, Tone,
        Line.Length > 0 || Before.Length == 0 ? [Line, Notes] : [$"{BeforeLabel}: {Before}", $"{AfterLabel}: {After}", Notes]);

    public static Brush Colour(string name) => (Brush)Application.Current.FindResource(name);
}
