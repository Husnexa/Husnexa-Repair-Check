namespace RepairCheck.Core;

/// <summary>Compares two snapshots. "Same" and "changed" need evidence; everything else is "same model" or "not known".</summary>
public static class Comparer
{
    // In this order: the first number that can be compared decides.
    private static readonly string[] IdOrder = ["serial", "mac", "eui", "made"];

    public static IReadOnlyList<Row> Compare(Snapshot before, Snapshot after) =>
        Enum.GetValues<PartKind>().SelectMany(kind => new KindCompare(kind, before, after).Rows()).ToList();

    /// <summary>True when this part has a number of its own that a later check can rely on for "same".</summary>
    public static bool HasOwnSerial(Snapshot snapshot, Part part) =>
        new KindCompare(part.Kind, snapshot, snapshot).IdMatch(part, part) == Match.Same;

    private sealed class KindCompare(PartKind kind, Snapshot before, Snapshot after)
    {
        private readonly List<Part> _before = before.Of(kind).ToList();
        private readonly List<Part> _after = after.Of(kind).ToList();
        private readonly HashSet<string> _repeated = Repeated(before.Of(kind)).Union(Repeated(after.Of(kind))).ToHashSet();
        private readonly List<Row> _rows = [];

        // A "serial" that two parts in one laptop share is not a serial.
        private static IEnumerable<string> Repeated(IEnumerable<Part> parts) =>
            parts.SelectMany(p => p.Ids).GroupBy(i => i.Key + "|" + Serials.Tidy(i.Value)).Where(g => g.Count() > 1).Select(g => g.Key);

        public IReadOnlyList<Row> Rows()
        {
            bool failedBefore = before.Unreadable.Contains(kind), failedAfter = after.Unreadable.Contains(kind);
            if (failedBefore || failedAfter)
                return NotRead().ToList();
            if (_before.Count == 0 && _after.Count == 0)
                return [new Row(kind, RowStatus.NotKnown, null, null, [new Note(NoteCode.NotFoundEitherTime)])];

            // Best evidence first. Slots only break ties: moving a stick to another slot is not a swap.
            Pair((b, a) => IdMatch(b, a) == Match.Same && !SizeDiffers(b, a) && !(kind is PartKind.Battery or PartKind.Ram && ModelMatch(b, a) == Match.Different), Same);
            // Two makers can use the same number, so the number and the model must not contradict each other.
            if (kind == PartKind.Ram) Pair((b, a) => IdMatch(b, a) == Match.Same && !SizeDiffers(b, a), (b, a) => new(kind, RowStatus.NotKnown, b, a, [new Note(NoteCode.SerialAndModelDisagree)]));
            Pair((b, a) => ModelMatch(b, a) == Match.Same && IdMatch(b, a) == Match.Unknown, SameModel);
            Pair((b, a) => Certain(b, a) && ModelMatch(b, a) == Match.Same, (b, a) => Changed(b, a, DifferentUnit(b, a)));
            Pair((b, a) => Certain(b, a) && ModelMatch(b, a) == Match.Unknown, ModelNotClear);
            Pair((b, a) => Certain(b, a) && !AnotherChipIsShown(b, a), (b, a) => Changed(b, a, new Note(SizeDiffers(b, a) ? NoteCode.SizeDiffers : NoteCode.ModelDiffers)));
            Pair((b, a) => b.MaybeExternal && a.MaybeExternal, (b, a) => new(kind, RowStatus.NotKnown, b, a, [new Note(NoteCode.ExternalDiffers)]));
            foreach (var b in _before) _rows.Add(Gone(b));
            foreach (var a in _after) _rows.Add(Extra(a));
            return _rows;
        }

        private IEnumerable<Row> NotRead()
        {
            var why = new[] { new Note(NoteCode.ReadFailed) };
            if (_before.Count + _after.Count == 0) yield return new Row(kind, RowStatus.NotKnown, null, null, why);
            else if (_before.Count > 0) foreach (var b in _before) yield return new Row(kind, RowStatus.NotKnown, b, null, why);
            else foreach (var a in _after) yield return new Row(kind, RowStatus.NotKnown, null, a, why);
        }

        private static bool Certain(Part b, Part a) => !b.MaybeExternal && !a.MaybeExternal;

        /// <summary>A graphics mode can hide one maker's chip and show the other's. That is not a swap.</summary>
        private bool AnotherChipIsShown(Part b, Part a) => kind == PartKind.Gpu && b.Code?.Split('&')[0] != a.Code?.Split('&')[0];

        private void Pair(Func<Part, Part, bool> fits, Func<Part, Part, Row> row)
        {
            foreach (bool sameSlot in new[] { true, false })
                foreach (var b in _before.ToList())
                {
                    var a = _after.FirstOrDefault(x => (!sameSlot || x.Slot == b.Slot) && fits(b, x));
                    if (a is null) continue;
                    _before.Remove(b);
                    _after.Remove(a);
                    _rows.Add(row(b, a));
                }
        }

        private Row Same(Part b, Part a) => new(kind, RowStatus.Same, b, a, [new Note(NoteCode.SerialMatches), .. Remarks(b, a)]);

        private Row SameModel(Part b, Part a)
        {
            bool sameBoardNumber = kind == PartKind.Board && b.Ids.TryGetValue("serial", out var x) && a.Ids.TryGetValue("serial", out var y)
                && Serials.IsUsable("serial", x) && Serials.AreEqual(kind, x, y);
            var why = kind switch
            {
                PartKind.Cpu or PartKind.Gpu => NoteCode.NoSerialByDesign,
                PartKind.Screen => NoteCode.ScreenSerialShared,
                PartKind.Board when sameBoardNumber => NoteCode.BoardSerialIsLaptopSerial,
                PartKind.Ram or PartKind.Disk or PartKind.Battery when HasSerial(b) != HasSerial(a) => NoteCode.SerialReadOnce,
                _ => NoteCode.SerialNotAvailable,
            };
            return new(kind, RowStatus.SameModel, b, a, [new Note(why), .. Remarks(b, a)]);
        }

        private bool HasSerial(Part p) => p.Ids.TryGetValue("serial", out var x) && Usable("serial", x);

        private Row Changed(Part b, Part a, Note why) => new(kind, RowStatus.Changed, b, a, [why]);

        private Note DifferentUnit(Part b, Part a) => new(DecidingId(b, a) == "made" ? NoteCode.MadeDateDiffers
            : ModelMatch(b, a) == Match.Same ? NoteCode.SerialDiffers : NoteCode.OnlySerialDiffers);

        private Row ModelNotClear(Part b, Part a) => IdMatch(b, a) == Match.Different
            ? Changed(b, a, DifferentUnit(b, a))
            : new(kind, RowStatus.NotKnown, b, a, [new Note(NoteCode.ModelNotClear), .. Remarks(b, a)]);

        private Row Gone(Part b) => kind switch
        {
            // A closed lid or a "screen off" mode hides the laptop's own screen; a power saving mode hides a graphics chip.
            PartKind.Screen => new(kind, RowStatus.NotKnown, b, null, [new Note(NoteCode.ScreenNotSeen)]),
            PartKind.Gpu => new(kind, RowStatus.NotKnown, b, null, [new Note(NoteCode.GraphicsHidden)]),
            _ when b.MaybeExternal => new(kind, RowStatus.NotKnown, b, null, [new Note(NoteCode.MaybeExternal)]),
            _ => new(kind, RowStatus.Missing, b, null, [new Note(NoteCode.NotFoundNow)]),
        };

        private Row Extra(Part a) => kind switch
        {
            PartKind.Screen => new(kind, RowStatus.NotKnown, null, a, [new Note(NoteCode.ScreenNotSeen)]),
            PartKind.Gpu => new(kind, RowStatus.NotKnown, null, a, [new Note(NoteCode.GraphicsNew)]),
            _ when a.MaybeExternal => new(kind, RowStatus.NotKnown, null, a, [new Note(NoteCode.MaybeExternal)]),
            _ => new(kind, RowStatus.Changed, null, a, [new Note(NoteCode.NewPart)]),
        };

        private IEnumerable<Note> Remarks(Part b, Part a)
        {
            // Only when the same slot names are still in use: a BIOS update can rename every slot.
            if (kind == PartKind.Ram && b.Slot is { } from && a.Slot is { } to && from != to && before.Of(kind).Any(p => p.Slot == to))
                yield return new Note(NoteCode.SlotMoved, from, to);
            // Wear only goes up, so a drop is worth a question. Small capacity changes are normal and are not mentioned.
            if (Drop("cycles", b, a) is var (c1, c2)) yield return new Note(NoteCode.CyclesWentDown, c1, c2);
            if (Drop("hours", b, a) is var (h1, h2)) yield return new Note(NoteCode.HoursWentDown, h1, h2);
            if (b.Numbers.GetValueOrDefault("designMwh") is var d1 && a.Numbers.TryGetValue("designMwh", out var d2) && d1 > 0 && d2 > 0
                && Math.Abs(d1 - d2) > d1 / 10)
                yield return new Note(NoteCode.DesignCapacityDiffers);
            else if (d1 > 0 && IdMatch(b, a) != Match.Same && b.Numbers.TryGetValue("fullMwh", out var f1) && a.Numbers.TryGetValue("fullMwh", out var f2) && f2 - f1 > d1 / 5)
                yield return new Note(NoteCode.CapacityWentUp, f1 * 100 / d1, f2 * 100 / d1);
            if (kind == PartKind.Board && before.BiosVersion is { } v1 && after.BiosVersion is { } v2 && v1 != v2)
                yield return new Note(NoteCode.BiosVersionChanged);
        }

        private static (long, long)? Drop(string key, Part b, Part a) =>
            b.Numbers.TryGetValue(key, out var x) && a.Numbers.TryGetValue(key, out var y) && y < x ? (x, y) : null;

        private bool SizeDiffers(Part b, Part a) => (kind, b.Size, a.Size) switch
        {
            (PartKind.Ram, > 0, > 0) => b.Size != a.Size,
            (PartKind.Disk, > 0, > 0) => Math.Abs(b.Size.Value - a.Size.Value) > b.Size / 50,
            _ => false,
        };

        private Match ModelMatch(Part b, Part a)
        {
            if (SizeDiffers(b, a)) return Match.Different;
            string x = Model(b), y = Model(a);
            if (x.Length < 3 || y.Length < 3) return Match.Unknown;
            if (x == y) return Match.Same;
            // One name cut short by a driver or an older BIOS is not another model.
            return Math.Min(x.Length, y.Length) >= 6 && (x.StartsWith(y) || y.StartsWith(x)) ? Match.Unknown : Match.Different;
        }

        private static string Model(Part p) => Serials.Model(p.Kind, p.Code ?? p.Name);

        public Match IdMatch(Part b, Part a) => Decide(b, a).Result;
        private string? DecidingId(Part b, Part a) => Decide(b, a).Key;

        private (Match Result, string? Key) Decide(Part b, Part a)
        {
            foreach (var key in IdOrder)
            {
                if (!b.Ids.TryGetValue(key, out var x) || !a.Ids.TryGetValue(key, out var y)) continue;
                if (!Usable(key, x) || !Usable(key, y)) continue;
                // Some makers put the laptop's number inside the board's number. The rest is the board's own.
                if (kind == PartKind.Board && OwnBoardNumber(x) is { } own1 && OwnBoardNumber(y) is { } own2)
                    return (own1 == own2 ? Match.Same : Match.Different, key);
                if (!Serials.AreEqual(kind, x, y)) return (Match.Different, key);
                if (IsProofWhenEqual(key)) return (Match.Same, key);
            }
            return (Match.Unknown, null);
        }

        private bool Usable(string key, string value) => Serials.IsUsable(key, value, kind) && !_repeated.Contains(key + "|" + Serials.Tidy(value));

        /// <summary>Some numbers prove a swap when they differ but prove nothing when they match.</summary>
        private bool IsProofWhenEqual(string key) => kind switch
        {
            PartKind.Screen => false,             // makers often give a whole batch one number
            PartKind.Cpu or PartKind.Gpu => false,
            PartKind.Board => false,              // only the laptop's number, which a new board can be given
            _ => key is "serial" or "mac",        // cheap disks can share one "eui"
        };

        /// <summary>The board's number without the laptop's number in it, or null when nothing of its own is left.</summary>
        private string? OwnBoardNumber(string board)
        {
            var own = Serials.Tidy(board);
            foreach (var laptop in before.Of(PartKind.Laptop).Concat(after.Of(PartKind.Laptop)))
                if (laptop.Ids.TryGetValue("serial", out var number) && Serials.Tidy(number) is { Length: >= 4 } n) own = own.Replace(n, "");
            return Serials.IsUsable("serial", own) ? own : null;
        }
    }
}
