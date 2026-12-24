using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RepairCheck.Core;

public enum FileProblem { None, Empty, NotOurs, NewerVersion, Damaged }

public sealed record Opened(FileProblem Problem, Snapshot? Snapshot = null, string Code = "");

/// <summary>
/// The record as a text file. The seal inside it finds damage and simple edits only: anyone can work out a new seal.
/// What finds a careful edit is the check code, and only because the owner keeps it somewhere else.
/// </summary>
public static class SnapshotFile
{
    public const int MaxBytes = 1024 * 1024;
    private const string Magic = "REPAIRCHECK ";
    private const string Version = "1";
    private const string CodeLetters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // no I, L, O, U: easy to copy by hand

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static string Write(Snapshot snapshot)
    {
        var body = Normal(JsonSerializer.Serialize(snapshot, Json));
        return $"{Magic}{Version}\nSEAL {Seal(body)}\n{body}\n";
    }

    public static Opened Open(string text)
    {
        text = Normal(text);
        if (text.Length == 0) return new(FileProblem.Empty);
        var lines = text.Split('\n', 3);
        if (!lines[0].StartsWith(Magic, StringComparison.Ordinal)) return new(FileProblem.NotOurs);
        var version = lines[0][Magic.Length..].Trim();
        if (version != Version) return new(int.TryParse(version, out int v) && v > 1 ? FileProblem.NewerVersion : FileProblem.Damaged);
        if (lines.Length < 3 || lines[1].Trim() != "SEAL " + Seal(lines[2])) return new(FileProblem.Damaged);
        try
        {
            var snapshot = JsonSerializer.Deserialize<Snapshot>(lines[2], Json);
            return IsSound(snapshot) ? new(FileProblem.None, snapshot, CodeOf(lines[2])) : new(FileProblem.Damaged);
        }
        catch (JsonException) { return new(FileProblem.Damaged); }
    }

    /// <summary>Forgives lower case, spaces, dashes and the usual look-alikes.</summary>
    public static bool CodesMatch(string code, string typed)
    {
        static string Clean(string s) => Serials.Plain(s).Replace('O', '0').Replace('I', '1').Replace('L', '1');
        return Clean(typed).Length > 0 && Clean(code) == Clean(typed);
    }

    // A phone or a mail program may change line ends or add a byte order mark. That is not an edit.
    private static string Normal(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n").Trim();

    private static string Seal(string body) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));

    /// <summary>60 bits, made slow on purpose so that nobody can search for another record with the same code.</summary>
    private static string CodeOf(string body)
    {
        var bytes = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(body), "RepairCheck check code 1"u8, 300_000, HashAlgorithmName.SHA256, 12);
        var letters = string.Concat(bytes.Select(b => CodeLetters[b & 31]));
        return $"{letters[..4]}-{letters[4..8]}-{letters[8..]}";
    }

    private static bool IsSound(Snapshot? s) =>
        s is { Parts: not null, Unreadable: not null } && s.Parts.Count <= 200
        && s.Parts.All(p => p is { Ids: not null, Numbers: not null }
            && p.Ids.Values.All(v => v is { Length: <= 300 })
            && new[] { p.Name, p.Maker, p.Code, p.Slot }.All(v => v is null || v.Length <= 300));
}
