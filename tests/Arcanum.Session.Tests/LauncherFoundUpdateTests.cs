using System.Text;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>What a start remembers of the published builds, asked of a local server (ARC-DEV-6423).</summary>
[TestClass]
public sealed class LauncherFoundUpdateTests
{
    private const string First = "nightly-2026-12-28", Second = "nightly-2026-12-29";
    private static readonly string Running = new('f', 40);
    private static readonly DateTimeOffset RunningTime = new(2026, 12, 27, 1, 0, 0, TimeSpan.Zero);

    private readonly LauncherUpdateServer _server = new();

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void Stop() => _server.Dispose();

    private void Publish(params (string Tag, string Time)[] builds)
    {
        _server.Ok("/releases", "[" + string.Join(',', builds.Select(build => LauncherUpdateSourceTests.Release(build.Tag, build.Time))) + "]");
        foreach (var (tag, time) in builds) _server.Ok($"/download/{tag}/build.json", LauncherUpdateSourceTests.Build(tag, new string(tag[^1], 40), time));
    }

    private async Task<LauncherFoundUpdate?> Look(LauncherFoundUpdate? before, LauncherUpdateSystem system = LauncherUpdateSystem.WindowsX64, DateTimeOffset? running = null)
    {
        using var source = new LauncherUpdateSource(_server.Addresses);
        return LauncherFoundUpdate.After(before, await source.LookAsync(TestContext.CancellationToken), system, Running, running ?? RunningTime);
    }

    [TestMethod]
    public async Task NewerBuild_IsRememberedAndOpensTheLauncherUntilAnswered()
    {
        Publish((First, "2026-12-28T01:00:00Z"));
        var found = await Look(null);
        Assert.AreEqual((First, false, 1), (found!.Build.Tag, found.Answered, found.Build.Packages.Count));
        Assert.IsTrue(found.Opens(Running, RunningTime));
        Assert.AreEqual(2, _server.Requests.Count, "the list and one build.json; nothing is downloaded");
        var answered = found with { Answered = true };
        Assert.IsFalse(answered.Opens(Running, RunningTime));
        Assert.AreEqual(answered, await Look(answered), "the same build stays answered");
        Publish((First, "2026-12-28T01:00:00Z"), (Second, "2026-12-29T01:00:00Z"));
        var newer = await Look(answered);
        Assert.AreEqual((Second, false), (newer!.Build.Tag, newer.Answered), "only a newer one opens it again");
        Publish((First, "2026-12-28T01:00:00Z"));
        Assert.IsFalse((await Look(newer))!.Answered, "the newer one was withdrawn before the player saw it");
        Assert.IsTrue((await Look(newer with { Answered = true }))!.Answered, "withdrawn after the answer: an older one does not open the launcher");
    }

    [TestMethod]
    public async Task InstalledOrWithdrawnBuild_IsForgottenAndNoAnswerChangesNothing()
    {
        Publish((First, "2026-12-28T01:00:00Z"));
        var found = await Look(null);
        Assert.IsNull(await Look(found, running: found!.Build.Time), "installed");
        Assert.IsFalse(found.Opens(found.Build.Commit, found.Build.Time));
        Assert.IsNull(await Look(null, LauncherUpdateSystem.MacArm64), "no package of this system");
        _server.Answers["/releases"] = new("503 Service Unavailable", []);
        Assert.AreSame(found, await Look(found), "no answer");
        Assert.IsNull(await Look(null));
        _server.Ok("/releases", "{}");
        Assert.AreSame(found, await Look(found), "a strange answer");
        _server.Ok("/releases", "[]");
        Assert.IsNull(await Look(found), "withdrawn");
    }

    [TestMethod]
    public void Equality_ComparesThePackages()
    {
        LauncherUpdateManifest Build(long bytes = 5) => LauncherUpdateManifest.Parse(Encoding.UTF8.GetBytes(LauncherUpdateSourceTests.Build(bytes: bytes)))!;
        Assert.AreEqual(new LauncherFoundUpdate(Build(), true), new LauncherFoundUpdate(Build(), true));
        Assert.AreNotEqual(Build(), Build(6));
    }
}
