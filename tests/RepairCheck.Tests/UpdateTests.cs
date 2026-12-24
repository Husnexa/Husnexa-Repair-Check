using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using RepairCheck.Core;

namespace RepairCheck.Tests;

/// <summary>Updates against a made-up GitHub; nothing here goes online.</summary>
public sealed class UpdateTests : IDisposable
{
    private static readonly byte[] New = [.. Enumerable.Range(0, 200_000).Select(i => (byte)(i * 7))];
    private readonly string _folder = Directory.CreateTempSubdirectory("repaircheck-update").FullName;
    private string Exe => Path.Combine(_folder, "RepairCheck.exe");
    public UpdateTests() => File.WriteAllText(Exe, "old");
    public void Dispose() => Directory.Delete(_folder, true);

    internal static string Answer(string tag = "v1.1.0", string name = "RepairCheck.exe", string? sha = null, long? size = null, bool draft = false, bool pre = false) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(pre ? "true" : "false")}},"assets":[{"name":"{{name}}","size":{{size ?? New.Length}},"digest":"sha256:{{sha ?? Convert.ToHexString(SHA256.HashData(New)).ToLowerInvariant()}}"}]}""";

    internal sealed class FakeGitHub(string? answer, byte[]? file = null) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
        {
            Asked.Add(r);
            if (answer is null) throw new HttpRequestException("offline");
            bool latest = r.RequestUri!.ToString() == Updater.Latest;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = latest ? new StringContent(answer) : new ByteArrayContent(file ?? New) });
        }
    }

    [Theory]
    [InlineData("1.0.0", "v1.1.0", true)]
    [InlineData("1.0.9", "v1.0.10", true)]
    [InlineData("1.1.0", "v1.1.0", false)]
    [InlineData("2.0.0", "v1.9.9", false)]
    [InlineData("1.0.0", "1.1.0", false)]
    [InlineData("1.0.0", "v1.1.0-beta", false)]
    [InlineData("1.0.0", "v1.1.0/../../x", false)]
    public void Only_a_newer_version_is_offered(string now, string tag, bool offered) =>
        Assert.Equal(offered, Updater.Read(Answer(tag), new Version(now)) is not null);

    [Fact]
    public void Drafts_other_files_and_nonsense_are_ignored()
    {
        var now = new Version(1, 0, 0);
        foreach (var bad in new[] { Answer(draft: true), Answer(pre: true), Answer(name: "Other.exe"), Answer(sha: "12"), Answer(size: 0), Answer(size: 1L << 40), "", "[]", "{}", "<html>" })
            Assert.Null(Updater.Read(bad, now));
    }

    [Fact]
    public async Task The_new_file_takes_the_place_of_the_app()
    {
        var web = new FakeGitHub(Answer());
        var updater = new Updater(new Version(1, 0, 0), web);
        var found = await updater.LookAsync();
        await updater.InstallAsync(found!, Exe);
        Assert.Equal(New, File.ReadAllBytes(Exe));
        Assert.Equal("old", File.ReadAllText(Exe + ".old"));
        await Updater.RemoveOldAsync(Exe);
        Assert.Equal([Exe], Directory.GetFiles(_folder));

        // Only GitHub is asked, over https, and nothing about the PC goes along.
        Assert.All(web.Asked, r =>
        {
            Assert.StartsWith("https://", r.RequestUri!.ToString());
            Assert.Contains("github.com/", r.RequestUri.ToString());
            Assert.Null(r.Content);
            Assert.Equal("RepairCheck", r.Headers.ToString().Split(':')[1].Trim());
        });
    }

    [Fact]
    public async Task A_wrong_short_or_long_file_is_refused_and_the_app_stays()
    {
        foreach (var bad in new byte[][] { [.. New.Reverse()], New[..^1], [.. New, 1], [] })
        {
            var updater = new Updater(new Version(1, 0, 0), new FakeGitHub(Answer(), bad));
            var found = await updater.LookAsync();
            await Assert.ThrowsAsync<InvalidDataException>(() => updater.InstallAsync(found!, Exe));
            Assert.Equal("old", File.ReadAllText(Exe));
            Assert.Equal([Exe], Directory.GetFiles(_folder));
        }
    }

    [Fact]
    public async Task Stopping_leaves_everything_as_it_was()
    {
        var updater = new Updater(new Version(1, 0, 0), new FakeGitHub(Answer()));
        var found = await updater.LookAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.InstallAsync(found!, Exe, null, new CancellationToken(true)));
        Assert.Equal([Exe], Directory.GetFiles(_folder));
        Assert.Equal("old", File.ReadAllText(Exe));
    }

    [Fact]
    public void Settings_are_remembered_and_a_damaged_file_is_no_problem()
    {
        var folder = Path.Combine(_folder, "state");
        new SettingsStore(folder).Now = new("dark", "ur", false, "1.0.0");
        Assert.Equal(new Settings("dark", "ur", false, "1.0.0"), new SettingsStore(folder).Now);
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{broken");
        Assert.Equal(new Settings(), new SettingsStore(folder).Now);
    }
}
