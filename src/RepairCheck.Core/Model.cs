namespace RepairCheck.Core;

public enum PartKind { Ram, Disk, Battery, Screen, WiFi, Board, Laptop, Cpu, Gpu }

/// <summary>One part as Windows reported it. Raw values are kept; whether a serial can be trusted is decided when comparing.</summary>
public sealed record Part
{
    public PartKind Kind { get; init; }
    /// <summary>Name shown to people. It can change with a driver, so it is never compared when Code is there.</summary>
    public string? Name { get; init; }
    public string? Maker { get; init; }
    /// <summary>The model in a form that survives a new driver or a new Windows.</summary>
    public string? Code { get; init; }
    public string? Slot { get; init; }
    /// <summary>Bytes, for RAM and disks.</summary>
    public long? Size { get; init; }
    /// <summary>Values that belong to this one unit: serial, eui, mac, made.</summary>
    public SortedDictionary<string, string> Ids { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Values that change with use: designMwh, fullMwh, cycles, hours, wear, health, errors, warning.</summary>
    public SortedDictionary<string, long> Numbers { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The disk may sit in an external box (Thunderbolt), so its absence proves nothing.</summary>
    public bool MaybeExternal { get; init; }
}

public sealed record Snapshot
{
    public DateTimeOffset Taken { get; init; }
    public string AppVersion { get; init; } = "";
    public string? BiosVersion { get; init; }
    public List<Part> Parts { get; init; } = [];
    /// <summary>Kinds Windows gave no usable answer for. Their parts are "not known", never "missing".</summary>
    public List<PartKind> Unreadable { get; init; } = [];
    public int ExternalDisks { get; init; }
    public int ExternalScreens { get; init; }
    public int ExternalGraphics { get; init; }

    public IEnumerable<Part> Of(PartKind kind) => Parts.Where(p => p.Kind == kind);
}

public enum RowStatus { Same, SameModel, Changed, Missing, NotKnown }

public enum NoteCode
{
    SerialMatches, SerialDiffers, OnlySerialDiffers, SerialNotAvailable, SerialReadOnce, NoSerialByDesign, ScreenSerialShared, BoardSerialIsLaptopSerial,
    MadeDateDiffers, ModelDiffers, SizeDiffers, ModelNotClear, SlotMoved,
    NotFoundNow, NewPart, GraphicsHidden, GraphicsNew, ScreenNotSeen, MaybeExternal, ExternalDiffers, SerialAndModelDisagree,
    ReadFailed, NotFoundEitherTime,
    CyclesWentDown, HoursWentDown, DesignCapacityDiffers, CapacityWentUp, BiosVersionChanged,
}

/// <summary>A reason, as a code: the wording lives in Lang\*.json.</summary>
public sealed record Note(NoteCode Code, params object[] Args);

public sealed record Row(PartKind Kind, RowStatus Status, Part? Before, Part? After, IReadOnlyList<Note> Notes);
