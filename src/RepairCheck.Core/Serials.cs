using System.Text.RegularExpressions;

namespace RepairCheck.Core;

public enum Match { Same, Different, Unknown }

/// <summary>Decides which serial numbers mean anything. When in doubt the answer is "cannot be used".</summary>
public static partial class Serials
{
    private static readonly string[] Fillers =
    [
        "UNKNOWN", "UNDEFINED", "INVALID", "EMPTY", "DEFAULT", "NOTSPECIFIED", "NOTAVAILABLE", "NOTAPPLICABLE",
        "NOTPRESENT", "TOBEFILLED", "FILLEDBY", "SERNUM", "SERIAL", "SYSTEMSERIAL", "NOASSET", "SAMPLE",
        "123490EN400015", // on every Samsung main board
    ];

    // These can also stand by chance inside a long real number.
    private static readonly string[] ShortFillers = ["NONE", "NULL", "OEM", "TEST"];

    private static readonly string[] AllOnes = ["32767", "65535", "2147483647", "4294967295"];

    private static readonly string[] ModelFillers =
    [
        "UNKNOWN", "UNDEFINED", "NOTSPECIFIED", "NOTAVAILABLE", "NOTAPPLICABLE", "NOTPRESENT", "INVALID", "DEFAULTSTRING", "TOBEFILLED", "FILLEDBY",
        "PARTNUM", "PRODUCTNAME", "SYSTEMVERSION",
    ];

    // Names that many different batteries share: "Primary" is on most HP batteries.
    private static readonly string[] BatteryNames =
    [
        "PRIMARY", "SECONDARY", "MAIN", "INTERNAL", "BAT", "BATT", "BATTERY", "MAINBATTERY", "INTERNALBATTERY", "STANDARD", "RECHARGEABLE", "RECHARGEABLEBATTERY",
        "LION", "LIION", "LIPO", "LIP", "LIIONBATTERY", "LIPOBATTERY", "LITHIUMBATTERY", "ASUSBATTERY", "SMARTBATTERY", "NOTEBOOKBATTERY", "LAPTOPBATTERY",
        "BASEBAT", "SRREALBATTERY", "DELL", "HP", "LENOVO", "ACER", "ASUS",
    ];

    /// <summary>Upper case letters and digits only, without a leading 0x or leading zeros.</summary>
    public static string Tidy(string? value)
    {
        // HP batteries add the date they were made, even when the number itself is empty.
        var text = Plain(BatteryDate().Replace(value ?? "", ""));
        if (text.StartsWith("0X", StringComparison.Ordinal)) text = text[2..];
        return text.TrimStart('0');
    }

    public static string Plain(string? value) =>
        string.Concat((value ?? "").ToUpperInvariant().Where(char.IsAsciiLetterOrDigit));

    /// <summary>False for blanks, zeros, "To be filled by O.E.M.", 12345678 and other values shared by many units.</summary>
    public static bool IsUsable(string key, string? value, PartKind? kind = null)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(c => c < ' ' || c > '~')) return false;
        var text = Tidy(value);
        if (key == "made") return text.Length > 0;
        // Battery numbers only go up to 65535, so three digits are common there.
        if (text.Length < (kind == PartKind.Battery ? 3 : 4)) return false;
        if (text.Where(c => c != '0').Distinct().Count() < 2) return false; // 0000, FFFFFFFF, 10000000
        if (Fillers.Any(text.Contains)) return false;
        if (ShortFillers.Any(f => text.Contains(f) && text.Replace(f, "") is var rest && (rest.Length < 6 || rest.Count(char.IsAsciiDigit) < 3))) return false;
        if (HasCountingRun(text) || AllOnes.Contains(text)) return false;
        if ("0123456789ABCDEF".Contains(text) || "1234567890".Contains(text) || "9876543210".Contains(text)) return false;
        if (key == "mac")
        {
            var mac = Plain(value);
            // The second bit of the first byte marks an address made up by software.
            return mac.Length == 12 && Uri.IsHexDigit(mac[1]) && (Convert.ToInt32(mac[1].ToString(), 16) & 2) == 0;
        }
        return true;
    }

    /// <summary>The model name in a form that can be compared, or an empty text when it names nothing.</summary>
    public static string Model(PartKind kind, string? name)
    {
        var text = Plain(name);
        if (text.Length < 3 || text.Distinct().Count() < 2 || text is "NONE" or "NULL" or "EMPTY" or "OEM" or "DEFAULT") return "";
        if (ModelFillers.Any(text.Contains)) return "";
        return kind == PartKind.Battery && BatteryNames.Contains(text.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')) ? "" : text;
    }

    /// <summary>Six digits that count up or down, as in "BSN12345678901234567", are typed by a person and not given to one unit.</summary>
    private static bool HasCountingRun(string text)
    {
        int up = 1, down = 1;
        for (int i = 1; i < text.Length; i++)
        {
            bool digits = char.IsAsciiDigit(text[i]) && char.IsAsciiDigit(text[i - 1]);
            int step = digits ? (text[i] - text[i - 1] + 10) % 10 : 0;
            up = step == 1 ? up + 1 : 1;
            down = step == 9 ? down + 1 : 1;
            if (up >= 6 || down >= 6) return true;
        }
        return false;
    }

    public static bool AreEqual(PartKind kind, string a, string b)
    {
        a = Tidy(a);
        b = Tidy(b);
        if (a == b) return true;
        // Another disk driver may add a prefix or suffix to the same serial.
        if (kind == PartKind.Disk) return Math.Min(a.Length, b.Length) >= 8 && (a.Contains(b) || b.Contains(a));
        // A BIOS update may print the four bytes of a RAM serial in the other order.
        return kind == PartKind.Ram && Hex8().IsMatch(a.PadLeft(8, '0')) && Reverse(a.PadLeft(8, '0')) == b.PadLeft(8, '0');
    }

    private static string Reverse(string hex) => hex[6..8] + hex[4..6] + hex[2..4] + hex[0..2];

    [GeneratedRegex(@"(^|\s)\d{4}/\d{2}/\d{2}\s*$")] private static partial Regex BatteryDate();
    [GeneratedRegex("^[0-9A-F]{8}$")] private static partial Regex Hex8();
}
