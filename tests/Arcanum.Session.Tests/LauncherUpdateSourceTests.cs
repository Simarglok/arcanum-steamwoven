using System.Security.Cryptography;
using System.Text;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>The look for a published build and the download of a package, against a local server (ARC-DEV-6399).</summary>
[TestClass]
public sealed class LauncherUpdateSourceTests
{
    private const string Tag = "nightly-2026-12-28", Commit = "0123456789abcdef0123456789abcdef01234567", Zip = "Arcanum.Steamwoven.Windows.x64.zip";
    private static readonly byte[] Package = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();
    private static readonly string Sum = Convert.ToHexStringLower(SHA256.HashData(Package));

    private readonly LauncherUpdateServer _server = new();
    private string _root = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-update-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() { _server.Dispose(); Directory.Delete(_root, recursive: true); }

    internal static string Build(string tag = Tag, string commit = Commit, string time = "2026-12-28T01:02:03Z", long bytes = 300_000, string? sum = null, string file = Zip, int schema = 1, string system = "windows-x64")
        => $$"""{"schema":{{schema}},"tag":"{{tag}}","commit":"{{commit}}","date":"2026-12-28","time":"{{time}}","later":[1],"packages":[{"system":"amiga"},{"system":"{{system}}","file":"{{file}}","bytes":{{bytes}},"sha256":"{{sum ?? Sum}}"}]}""";

    internal static string Release(string tag, string published, bool complete = true, bool draft = false)
        => $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"published_at":"{{published}}","assets":[{{(complete ? """{"name":"build.json"}""" : "")}}]}""";

    private static LauncherUpdateManifest? Parse(string json) => LauncherUpdateManifest.Parse(Encoding.UTF8.GetBytes(json));

    [TestMethod]
    public void Manifest_ReadsThisSystemsPackageAndPassesOverTheUnknown()
    {
        var build = Parse(Build())!;
        Assert.AreEqual((Tag, Commit, "2026-12-28"), (build.Tag, build.Commit, build.Date));
        Assert.AreEqual(new LauncherUpdatePackageInfo(LauncherUpdateSystem.WindowsX64, Zip, 300_000, Sum), build.For(LauncherUpdateSystem.WindowsX64));
        Assert.IsNull(build.For(LauncherUpdateSystem.MacArm64));
        const string archive = "Arcanum.Steamwoven.Linux.x86_64.tar.gz";
        var linux = Parse(Build(system: "linux-x64", file: archive))!;
        Assert.AreEqual(new LauncherUpdatePackageInfo(LauncherUpdateSystem.LinuxX64, archive, 300_000, Sum), linux.For(LauncherUpdateSystem.LinuxX64));
        Assert.IsNull(linux.For(LauncherUpdateSystem.WindowsX64));
        Assert.AreEqual(linux, Parse(linux.ToJson().ToJsonString()), "a remembered build is read again");
    }

    [TestMethod]
    public void Manifest_RefusesAnythingNotOfItsForm()
    {
        foreach (var text in new[]
                 {
                     "", "null", "[]", "{}", "{", Build(schema: 2), Build(tag: "v1"), Build(tag: "nightly-2026-12-28/../x"), Build(commit: "abc"), Build(time: "yesterday"),
                     Build(bytes: 0), Build(bytes: -1), Build(bytes: 5_000_000_000), Build(sum: "00"), Build(file: "../x.zip"), Build(file: "a/b.zip"), Build(file: "x y.zip"),
                     Build(file: "..zip"), Build(file: "a?b.zip"), new string(' ', LauncherUpdateManifest.MaxBytes) + Build(),
                 })
            Assert.IsNull(Parse(text), text.Trim());
    }

    [TestMethod]
    public void NewerThan_ComparesTheCommitTimesAndNeverOffersAStepBack()
    {
        var build = Parse(Build())!;
        var other = new string('9', 40);
        Assert.IsTrue(build.NewerThan(other, build.Time.AddSeconds(-1)), "older by a second, the same day");
        Assert.IsFalse(build.NewerThan(other, build.Time.AddSeconds(1)), "made by hand from a later commit");
        Assert.IsFalse(build.NewerThan(Commit, build.Time.AddDays(-1)), "the same commit");
        Assert.IsFalse(build.NewerThan(null, build.Time.AddDays(-1)), "a source run");
        Assert.IsFalse(build.NewerThan(other, null), "a build without its time");
    }

    [TestMethod]
    public async Task Look_TakesTheLatestCompleteReleaseAndSaysNothingAboutThePlayer()
    {
        _server.Ok("/releases", $"[{Release("nightly-2026-12-27", "2026-12-27T03:00:00Z")},{Release(Tag, "2026-12-28T03:00:00Z")},{Release("nightly-2026-12-29", "2026-12-29T03:00:00Z", complete: false)},"
                               + $"{Release("nightly-2026-12-30", "2026-12-30T03:00:00Z", draft: true)},{Release("v9", "2026-12-31T03:00:00Z")}]");
        _server.Ok($"/download/{Tag}/build.json", Build());
        using var source = new LauncherUpdateSource(_server.Addresses);
        var look = await source.LookAsync(TestContext.CancellationToken);
        Assert.AreEqual(LauncherUpdateStatus.Done, look.Status, look.Detail);
        Assert.AreEqual(Tag, look.Build!.Tag);
        Assert.HasCount(2, _server.Requests);
        foreach (var request in _server.Requests)
        {
            var headers = request.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1..].Select(line => line.Split(':')[0].ToLowerInvariant()).Order().ToArray();
            CollectionAssert.AreEqual(new[] { "host", "user-agent" }, headers, request);
            StringAssert.Contains(request, "User-Agent: launcher\r\n");
        }
    }

    [TestMethod]
    public async Task Look_StrangeAnswersAreTypedFailures()
    {
        using var source = new LauncherUpdateSource(_server.Addresses, TimeSpan.FromSeconds(10));
        async Task<LauncherUpdateStatus> Look() => (await source.LookAsync(TestContext.CancellationToken)).Status;
        Assert.AreEqual(LauncherUpdateStatus.NoAnswer, await Look(), "404");
        _server.Ok("/releases", "<html>");
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Look(), "no JSON");
        _server.Ok("/releases", "{\"message\":\"rate limit\"}");
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Look(), "no list");
        _server.Ok("/releases", "[1,{},{\"tag_name\":5}]");
        Assert.AreEqual(new LauncherUpdateLook(LauncherUpdateStatus.Done), await source.LookAsync(TestContext.CancellationToken), "no release");
        _server.Ok("/releases", new byte[5 * 1024 * 1024]);
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Look(), "too long");
        _server.Ok("/releases", $"[{Release(Tag, "2026-12-28T03:00:00Z")}]");
        _server.Ok($"/download/{Tag}/build.json", Build(tag: "nightly-2026-12-01"));
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Look(), "the file of another release");
        _server.Answers["/releases"] = new("302 Found", [], "Location: http://example.invalid/releases\r\n");
        Assert.AreEqual(LauncherUpdateStatus.ForeignAddress, await Look(), "a redirect elsewhere");
        _server.Answers["/releases"] = new("302 Found", [], "Location: /releases\r\n");
        Assert.AreEqual(LauncherUpdateStatus.NoAnswer, await Look(), "a redirect in a circle");
    }

    [TestMethod]
    public async Task Look_ASilentServerEndsItInTime()
    {
        _server.Answers["/releases"] = new("200 OK", [], Before: TimeSpan.FromMinutes(1));
        using var source = new LauncherUpdateSource(_server.Addresses, TimeSpan.FromMilliseconds(300));
        Assert.AreEqual(LauncherUpdateStatus.NoAnswer, (await source.LookAsync(TestContext.CancellationToken)).Status);
        using var cancel = new CancellationTokenSource(100);
        using var patient = new LauncherUpdateSource(_server.Addresses);
        Assert.AreEqual(LauncherUpdateStatus.Cancelled, (await patient.LookAsync(cancel.Token)).Status);
    }

    [TestMethod]
    public void GitHub_IsTheOnlyAddress()
    {
        foreach (var address in new[]
                 {
                     "https://api.github.com/repos/Simarglok/arcanum-steamwoven/releases?per_page=20",
                     "https://github.com/Simarglok/arcanum-steamwoven/releases/download/nightly-2026-12-28/build.json",
                     "https://release-assets.githubusercontent.com/github-production-release-asset/1?sig=x", "https://objects.githubusercontent.com/x",
                 })
            Assert.IsTrue(LauncherUpdateAddresses.IsGitHub(new Uri(address)), address);
        foreach (var address in new[]
                 {
                     "http://api.github.com/repos/Simarglok/arcanum-steamwoven/releases", "https://api.github.com/repos/other/arcanum-steamwoven/releases",
                     "https://github.com/other/arcanum-steamwoven/releases/download/x/y", "https://github.com/Simarglok/arcanum-steamwoven/releases/download/../../../other/x",
                     "https://github.com.example.org/Simarglok/arcanum-steamwoven/releases/download/x", "https://x@github.com/Simarglok/arcanum-steamwoven/releases/download/x",
                     "https://github.com:444/Simarglok/arcanum-steamwoven/releases/download/x", "https://raw.githubusercontent.com/x", "file:///etc/hosts",
                 })
            Assert.IsFalse(LauncherUpdateAddresses.IsGitHub(new Uri(address)), address);
        Assert.IsTrue(LauncherUpdateAddresses.GitHub.Allowed(LauncherUpdateAddresses.GitHub.Releases));
        Assert.IsTrue(LauncherUpdateAddresses.GitHub.Allowed(new Uri(LauncherUpdateAddresses.GitHub.Downloads + Tag + "/" + Zip)));
        Assert.IsTrue(LauncherUpdateSource.Page.StartsWith("https://github.com/Simarglok/arcanum-steamwoven/", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Download_FollowsTheRedirectChecksAndReportsProgress()
    {
        _server.Answers[$"/download/{Tag}/{Zip}"] = new("302 Found", [], $"Location: {_server.Root}/asset?sig=1\r\n");
        _server.Ok("/asset?sig=1", Package);
        using var source = new LauncherUpdateSource(_server.Addresses);
        var build = Parse(Build())!;
        var target = Path.Combine(_root, "package.zip");
        long last = 0;
        Assert.AreEqual((LauncherUpdateStatus.Done, null), await source.DownloadAsync(build, build.Packages[0], target, done => last = done, TestContext.CancellationToken));
        CollectionAssert.AreEqual(Package, File.ReadAllBytes(target));
        Assert.AreEqual(Package.Length, last);
        Assert.HasCount(1, Directory.GetFiles(_root));
        var asked = _server.Requests.Count;
        Assert.AreEqual((LauncherUpdateStatus.Done, null), await source.DownloadAsync(build, build.Packages[0], target, cancel: TestContext.CancellationToken));
        Assert.HasCount(asked, _server.Requests, "a right file is used again");
        File.WriteAllBytes(target, new byte[Package.Length]);
        Assert.AreEqual((LauncherUpdateStatus.Done, null), await source.DownloadAsync(build, build.Packages[0], target, cancel: TestContext.CancellationToken));
        CollectionAssert.AreEqual(Package, File.ReadAllBytes(target), "a damaged one is fetched anew");
    }

    [TestMethod]
    public async Task Download_ABrokenShortOrForeignFileLeavesNothing()
    {
        using var source = new LauncherUpdateSource(_server.Addresses, silence: TimeSpan.FromSeconds(2));
        var build = Parse(Build())!;
        var path = $"/download/{Tag}/{Zip}";
        async Task Expect(LauncherUpdateStatus status, LauncherUpdateServer.Answer answer, string what)
        {
            _server.Answers[path] = answer;
            var result = await source.DownloadAsync(build, build.Packages[0], Path.Combine(_root, "package.zip"), cancel: TestContext.CancellationToken);
            Assert.AreEqual(status, result.Status, what + ": " + result.Detail);
            Assert.IsEmpty(Directory.GetFileSystemEntries(_root), what);
        }
        var wrong = (byte[])Package.Clone();
        wrong[^1] ^= 1;
        await Expect(LauncherUpdateStatus.Broken, new("200 OK", wrong), "another content");
        await Expect(LauncherUpdateStatus.Broken, new("200 OK", Package[..1000]), "a shorter file");
        await Expect(LauncherUpdateStatus.Broken, new("200 OK", [.. Package, 0]), "a longer file");
        await Expect(LauncherUpdateStatus.NoAnswer, new("200 OK", Package[..1000], Length: Package.Length), "a broken connection");
        await Expect(LauncherUpdateStatus.NoAnswer, new("200 OK", Package[..1000], Length: Package.Length, HoldAfter: TimeSpan.FromMinutes(1)), "a silent connection");
        await Expect(LauncherUpdateStatus.NoAnswer, new("500 Error", []), "an error");
        await Expect(LauncherUpdateStatus.ForeignAddress, new("302 Found", [], "Location: https://example.invalid/x.zip\r\n"), "another host");
        await Expect(LauncherUpdateStatus.ForeignAddress, new("302 Found", [], "Location: file:///etc/hosts\r\n"), "a local file");
    }

    [TestMethod]
    public async Task Download_CancelStopsItAndLeavesNothing()
    {
        _server.Answers[$"/download/{Tag}/{Zip}"] = new("200 OK", Package[..100_000], Length: Package.Length, HoldAfter: TimeSpan.FromMinutes(1));
        using var source = new LauncherUpdateSource(_server.Addresses);
        using var cancel = new CancellationTokenSource();
        var build = Parse(Build())!;
        var result = await source.DownloadAsync(build, build.Packages[0], Path.Combine(_root, "package.zip"), _ => cancel.Cancel(), cancel.Token);
        Assert.AreEqual(LauncherUpdateStatus.Cancelled, result.Status);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root));
    }
}
