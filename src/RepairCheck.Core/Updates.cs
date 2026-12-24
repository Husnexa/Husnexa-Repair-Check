using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepairCheck.Core;

/// <summary>What the app remembers between two starts. Nothing about the laptop is in here.</summary>
public sealed record Settings(string? Theme = null, string? Language = null, bool LookForUpdates = true, string LastRun = "");

/// <summary>Keeps the settings in a small file; without a folder only in memory.</summary>
public sealed class SettingsStore(string? folder)
{
    private Settings? _now;
    private string FilePath => Path.Combine(folder!, "settings.json");

    public Settings Now
    {
        get
        {
            if (_now is not null || folder is null) return _now ??= new();
            try { _now = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
            return _now ??= new();
        }
        set
        {
            _now = value;
            if (folder is null) return;
            try { Directory.CreateDirectory(folder); File.WriteAllText(FilePath, JsonSerializer.Serialize(value)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // works, only not remembered
        }
    }
}

/// <summary>A version on GitHub that is newer than this one.</summary>
public sealed record NewVersion(Version Version, string Sha256, long Size)
{
    public string Text => Version.ToString(3);
    public string Page => $"{Updater.Home}/releases/tag/v{Text}";
    public string Address => $"{Updater.Home}/releases/download/v{Text}/{Updater.FileName}";
}

/// <summary>
/// Asks GitHub for the latest version, fetches its file and checks it. Only files of this project's own releases are
/// taken, and only when their SHA-256 is the one GitHub lists for them. The question holds nothing about this PC.
/// </summary>
public sealed partial class Updater(Version now, HttpMessageHandler? network = null)
{
    public const string FileName = "RepairCheck.exe";
    public const string Home = "https://github.com/Husnexa/Husnexa-Repair-Check";
    public const string Latest = "https://api.github.com/repos/Husnexa/Husnexa-Repair-Check/releases/latest";
    private const long Largest = 300L << 20;

    [GeneratedRegex(@"^v(\d{1,5}\.\d{1,5}\.\d{1,5})$")] private static partial Regex Tag();
    [GeneratedRegex("^sha256:([0-9a-f]{64})$")] private static partial Regex Digest();

    /// <summary>Null when nothing newer is there. Throws when GitHub cannot be reached.</summary>
    public async Task<NewVersion?> LookAsync(CancellationToken stop = default)
    {
        using var web = Web(TimeSpan.FromSeconds(20));
        web.MaxResponseContentBufferSize = 4 << 20;
        using var answer = await web.GetAsync(Latest, stop).ConfigureAwait(false);
        if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no release yet
        answer.EnsureSuccessStatusCode();
        return Read(await answer.Content.ReadAsStringAsync(stop).ConfigureAwait(false), now);
    }

    public static NewVersion? Read(string answer, Version now)
    {
        try
        {
            using var json = JsonDocument.Parse(answer);
            var top = json.RootElement;
            if (top.GetProperty("draft").GetBoolean() || top.GetProperty("prerelease").GetBoolean()) return null;
            var tag = Tag().Match(top.GetProperty("tag_name").GetString() ?? "");
            if (!tag.Success) return null;
            var version = Version.Parse(tag.Groups[1].Value);
            if (version <= new Version(now.Major, now.Minor, Math.Max(0, now.Build))) return null;
            foreach (var a in top.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != FileName) continue;
                var digest = Digest().Match(a.GetProperty("digest").GetString() ?? "");
                long size = a.GetProperty("size").GetInt64();
                return digest.Success && size is > 0 and < Largest ? new(version, digest.Groups[1].Value, size) : null;
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { } // not the answer of a release
        return null;
    }

    /// <summary>Fetches the new file next to the app, checks it and puts it in the app's place. When a step fails, the app stays as it was.</summary>
    public async Task InstallAsync(NewVersion wanted, string exe, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        string fresh = exe + ".new";
        try
        {
            using (var web = Web(TimeSpan.FromMinutes(30)))
            using (var answer = await web.GetAsync(wanted.Address, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false))
            {
                answer.EnsureSuccessStatusCode();
                using var from = await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
                // Nobody else can write to the file until it is checked.
                using var to = new FileStream(fresh, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                var part = new byte[1 << 16];
                long done = 0;
                for (int n; (n = await from.ReadAsync(part, stop).ConfigureAwait(false)) > 0;)
                {
                    if ((done += n) > wanted.Size) break;
                    await to.WriteAsync(part.AsMemory(0, n), stop).ConfigureAwait(false);
                    progress?.Report((double)done / wanted.Size);
                }
                await to.FlushAsync(stop).ConfigureAwait(false);
                to.Position = 0;
                if (done != wanted.Size || !Convert.ToHexString(await SHA256.HashDataAsync(to, stop).ConfigureAwait(false)).Equals(wanted.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("not the published file");
            }
            stop.ThrowIfCancellationRequested();
            // Windows lets a running exe be renamed, not overwritten.
            File.Move(exe, exe + ".old", true);
            try { File.Move(fresh, exe); }
            catch { File.Move(exe + ".old", exe); throw; }
        }
        catch
        {
            try { File.Delete(fresh); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>The version before is still closing for a moment, so this tries a few times.</summary>
    public static async Task RemoveOldAsync(string exe)
    {
        for (int i = 0; i < 10 && File.Exists(exe + ".old"); i++)
        {
            try { File.Delete(exe + ".old"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(1000).ConfigureAwait(false); }
        }
    }

    private HttpClient Web(TimeSpan patience)
    {
        var web = network is null ? new HttpClient() : new HttpClient(network, false);
        web.Timeout = patience;
        web.DefaultRequestHeaders.UserAgent.ParseAdd("RepairCheck"); // GitHub answers only programs that give a name
        return web;
    }
}
