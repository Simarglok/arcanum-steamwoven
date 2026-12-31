using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-2279: the soak run's settings and summary.</summary>
[TestClass]
public sealed class ViewerSoakTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] values)
        => name => values.Where(pair => pair.Name == name).Select(pair => pair.Value).FirstOrDefault();

    [TestMethod]
    public void NoLogVariableMeansNoSoak()
    {
        Assert.IsNull(ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "  ")), out var blank));
        Assert.IsNull(blank);
        Assert.IsNull(ViewerSoakSettings.Read(Env(), out var problem));
        Assert.IsNull(problem);
        Assert.IsNull(ViewerSoakSettings.Read(Env(("ARC_SOAK_WINDOW", "editor")), out problem));
        Assert.IsNull(problem);
    }

    [TestMethod]
    public void DefaultsAndEveryVariable()
    {
        var plain = ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "/tmp/soak.csv")), out var problem);
        Assert.IsNull(problem);
        Assert.AreEqual(new ViewerSoakSettings("/tmp/soak.csv", 30, null, ViewerSoakWindow.None), plain);
        var full = ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "/tmp/soak.csv"), ("ARC_SOAK_WINDOW", "editor"), ("ARC_SOAK_INTERVAL", "5"), ("ARC_SOAK_MINUTES", "31")), out problem);
        Assert.IsNull(problem);
        Assert.AreEqual(new ViewerSoakSettings("/tmp/soak.csv", 5, 31, ViewerSoakWindow.Editor), full);
        Assert.AreEqual(ViewerSoakWindow.NewCharacter, ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "x"), ("ARC_SOAK_WINDOW", "new-character")), out _)!.Window);
    }

    [TestMethod]
    [DataRow("ARC_SOAK_WINDOW", "shop")]
    [DataRow("ARC_SOAK_INTERVAL", "0")]
    [DataRow("ARC_SOAK_INTERVAL", "3601")]
    [DataRow("ARC_SOAK_INTERVAL", "-5")]
    [DataRow("ARC_SOAK_INTERVAL", "abc")]
    [DataRow("ARC_SOAK_MINUTES", "0")]
    [DataRow("ARC_SOAK_MINUTES", "1441")]
    [DataRow("ARC_SOAK_MINUTES", "1.5")]
    public void BadValuesAreRefusedWithAReason(string name, string value)
    {
        Assert.IsNull(ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "/tmp/soak.csv"), (name, value)), out var problem));
        StringAssert.Contains(problem, name);
    }

    [TestMethod]
    public void ALogPathWithAControlCharacterIsRefused()
    {
        Assert.IsNull(ViewerSoakSettings.Read(Env(("ARC_SOAK_LOG", "a\nb")), out var problem));
        StringAssert.Contains(problem, "ARC_SOAK_LOG");
    }

    private static ViewerSoakSample Sample(int seconds, long texture, long gc = 100, long workingSet = 1000, string window = "CharacterEditor", int objects = -1, int files = 40, int threads = 33, long live = 50, long video = 7)
        => new(seconds, window, 59.94, texture, video, 8, objects >= 0 ? objects : 5000 + seconds, 700, 300, 0, 9, gc, live, 3, 2, 1, workingSet, threads, files);

    [TestMethod]
    public void RowMatchesTheHeaderColumns()
    {
        var row = Sample(30, 1048576).Line();
        Assert.AreEqual(ViewerSoakSample.Header.Split(',').Length, row.Split(',').Length);
        Assert.IsTrue(row.StartsWith("30,CharacterEditor,59.9,1048576,", StringComparison.Ordinal), row);
    }

    [TestMethod]
    public void SummaryLeavesOutTheWarmupAndShowsTheChange()
    {
        var mib = 1024L * 1024;
        var samples = new[] { Sample(0, 5 * mib), Sample(60, 9 * mib), Sample(120, 10 * mib, workingSet: 100 * mib), Sample(1800, 12 * mib, workingSet: 103 * mib) };
        var summary = ViewerSoakReport.Summary(samples);
        StringAssert.Contains(summary, "samples=4 span=1800s window=CharacterEditor");
        StringAssert.Contains(summary, "texture 10.0MiB -> 12.0MiB (+2.0MiB)");
        StringAssert.Contains(summary, "workingSet 100.0MiB -> 103.0MiB (+3.0MiB)");
        StringAssert.Contains(summary, "threads 33.0 -> 33.0 (0.0)");
        Assert.IsFalse(summary.Contains("warm-up", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SummaryGivesTheMaximumAndTheOpenFiles()
    {
        // ARC-DEV-1398: first, last and maximum of each counter after the warm-up (the maximum is of the readings kept).
        var mib = 1024L * 1024;
        var samples = new[] { Sample(0, 99 * mib), Sample(120, 10 * mib, files: 40), Sample(300, 15 * mib, files: 44), Sample(600, 12 * mib, files: 41) };
        var summary = ViewerSoakReport.Summary(samples);
        StringAssert.Contains(summary, "texture 10.0MiB -> 12.0MiB (+2.0MiB) max 15.0MiB");
        StringAssert.Contains(summary, "openFiles 40.0 -> 41.0 (+1.0) max 44.0");
        // A system that cannot read the descriptors (-1) leaves the counter out.
        Assert.IsFalse(ViewerSoakReport.Summary([Sample(0, 1, files: -1), Sample(130, 1, files: -1)]).Contains("openFiles", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheLargestRiseIsTheMostAnyLaterReadingStoodAboveAnEarlierOne()
    {
        // ARC-DEV-2734: the statistic the allowances are derived from; a fall before the climb counts from the low point, a climb that fell again still counts.
        Assert.AreEqual(9, ViewerSoakReport.LargestRise([Sample(0, 10), Sample(1, 3), Sample(2, 12), Sample(3, 4)], x => x.TextureBytes));
        Assert.AreEqual(0, ViewerSoakReport.LargestRise([Sample(0, 10), Sample(1, 7), Sample(2, 7)], x => x.TextureBytes));
        Assert.AreEqual(0, ViewerSoakReport.LargestRise([], x => x.TextureBytes));
        var mib = 1024L * 1024;
        StringAssert.Contains(ViewerSoakReport.Summary([Sample(120, 10 * mib), Sample(300, 15 * mib), Sample(600, 12 * mib)]), "texture 10.0MiB -> 12.0MiB (+2.0MiB) max 15.0MiB rise 5.0MiB");
    }

    [TestMethod]
    public void VideoMemoryIsJudgedAndTheTextureCounterIsNot()
    {
        // ARC-DEV-2734: on Metal the texture counter falls with every map load (#3333), so only the video memory, which holds the textures, is judged.
        var mib = 1024L * 1024;
        Assert.AreEqual(0, ViewerSoakLimits.Exceeded([Sample(130, 1, objects: 5000), Sample(300, 900 * mib, objects: 5000)]).Count);
        var problems = ViewerSoakLimits.Exceeded([Sample(130, 1, video: 1 * mib, objects: 5000), Sample(300, 1, video: 900 * mib, objects: 5000)]);
        Assert.AreEqual(1, problems.Count, string.Join("; ", problems));
        StringAssert.Contains(problems[0], "video grew by");
    }

    // One reading every 12 s from the end of the warm-up, as the stage's cycles give them; video memory in MiB.
    private static ViewerSoakSample[] VideoRun(params double[] mib)
        => [.. mib.Select((value, i) => Sample(120 + 12 * i, 1, objects: 5000, video: (long)(value * 1024 * 1024)))];

    private static double[] Series(Func<int, double> mib) => [.. Enumerable.Range(0, 21).Select(mib)];

    private static IReadOnlyList<string> VideoVerdict(double[] mib)
        => ViewerSoakLimits.Exceeded(VideoRun(mib), screenBufferBytes: ViewerSoakLimits.ScreenBufferBytes(2560, 1440));

    [TestMethod]
    public void VideoMemoryThatGoesBetweenTwoLevelsPasses()
    {
        // The readings after the warm-up of the run of 2026-12-27 that failed with "video grew by 29868032" while it drew at 400 to 990 fps.
        double[] measured = [140.0, 168.4, 139.8, 168.4, 168.6, 168.6, 168.6, 140.0, 168.6, 140.0, 168.4, 168.4, 168.6, 168.6, 168.6, 139.8, 168.4, 140.0, 168.4];
        Assert.AreEqual(0, VideoVerdict(measured).Count);
        // The levels come back within a minute, so their distance does not matter and neither does the size of the screen.
        Assert.AreEqual(0, ViewerSoakLimits.Exceeded(VideoRun(measured)).Count);
        Assert.AreEqual(0, VideoVerdict(Series(i => i % 3 == 0 ? 140 : 200)).Count);
        // The two buffers of the screen in any order: from the middle on, from the start until the middle, in one stretch.
        Assert.AreEqual(0, VideoVerdict(Series(i => i < 10 ? 140 : 168.5)).Count);
        Assert.AreEqual(0, VideoVerdict(Series(i => i < 10 ? 168.5 : 140)).Count);
        Assert.AreEqual(0, VideoVerdict(Series(i => i is > 6 and < 15 ? 168.5 : 140)).Count);
        // What the floors do not see: a step in the last minute, and growth that had not added 12 MiB by a minute before the end.
        Assert.AreEqual(0, VideoVerdict(Series(i => 140 + 3 * Math.Max(0, i - 12))).Count);
        Assert.AreEqual(0, VideoVerdict(Series(i => i < 19 ? 140 : 200)).Count);
    }

    [TestMethod]
    public void VideoMemoryThatRisesOverTheRunFails()
    {
        void Fails(string what, Func<int, double> mib) => StringAssert.Contains(VideoVerdict(Series(mib)).SingleOrDefault() ?? "passed: " + what, "video grew by", what);
        foreach (var leak in new[] { 1.0, 1.42, 2, 3, 5, 14, 28.5 }) Fails($"{leak} MiB a cycle", i => 140 + leak * i);
        Fails("3 MiB a cycle under the two levels", i => 140 + 3 * i + (i % 2 == 0 ? 28.5 : 0));
        Fails("3 MiB a cycle that starts on the upper level", i => i == 0 ? 168.5 : 140 + 3 * i);
        // The first minute stands wholly on the upper level, the rest below it: the lost level hides no leak.
        foreach (var leak in new[] { 1.0, 2, 2.5, 3 }) Fails($"{leak} MiB a cycle from the upper level", i => 140 + leak * i + (i < 6 ? 28.5 : 0));
        Fails("a slow leak and a step of 16 MiB, 34 MiB in all", i => 140 + Math.Min(i, 18) + (i >= 7 ? 16 : 0));
        Fails("two buffers of the screen a cycle", i => 140 + 28.125 * i);
        // A step that stays is the screen's only when it has the size of two of its buffers, and only once.
        Fails("a step of 14 MiB", i => i < 10 ? 140 : 154);
        Fails("a step of 20 MiB", i => i < 10 ? 140 : 160);
        Fails("a step of 40 MiB", i => i < 10 ? 140 : 180);
        Fails("two steps of the screen's size", i => i < 7 ? 140 : i < 14 ? 168.5 : 197);
        // Without the size of the screen no step is excused, nor where two buffers are too small to leave a gap between the levels.
        var step = VideoRun(Series(i => i < 10 ? 140 : 168.5));
        Assert.AreEqual(1, ViewerSoakLimits.Exceeded(step).Count);
        Assert.AreEqual(1, ViewerSoakLimits.Exceeded(VideoRun(Series(i => i < 10 ? 140 : 155)), screenBufferBytes: ViewerSoakLimits.ScreenBufferBytes(1600, 1200)).Count);
    }

    [TestMethod]
    public void TheTextureCounterIsNotReadOnMetal()
    {
        // ARC-DEV-3333: Godot's counter underflows on Metal.
        Assert.AreEqual(ViewerResourceLine.NoTexture, ViewerResourceLine.TextureBytes("metal", () => throw new AssertFailedException("read on Metal")));
        foreach (var driver in new[] { "opengl3", "vulkan", "d3d12" }) Assert.AreEqual(7, ViewerResourceLine.TextureBytes(driver, () => 7));
        var none = Sample(130, ViewerResourceLine.NoTexture);
        StringAssert.Contains(none.Text(), " texture=n/a(metal) video=");
        Assert.AreEqual("-1", none.Line().Split(',')[3]);
        StringAssert.Contains(ViewerSoakReport.Summary([none, Sample(300, ViewerResourceLine.NoTexture)]), "| texture n/a | video ");
    }

    [TestMethod]
    public void TheAllowancesAreTwiceTheMeasuredRiseRoundedUp()
    {
        // ARC-DEV-2734: the rule of docs/workflow/mac-crash-forensics.md, "Soak allowances", and its results for the measured run.
        Assert.AreEqual(2, ViewerSoakLimits.FromRise(0, 1));
        Assert.AreEqual(2, ViewerSoakLimits.FromRise(0.3, 1));
        Assert.AreEqual(19, ViewerSoakLimits.FromRise(9.1, 1));
        const long mib = 1024 * 1024;
        CollectionAssert.AreEqual(new[] { "gcLive=19", "godotStatic=2", "video=12", "workingSet=190", "objects=2", "resources=2", "nodes=2", "orphanNodes=2", "threads=8", "openFiles=4" },
            ViewerSoakLimits.Allowances.Select(a => $"{a.Name}={(a.Allowed >= mib ? a.Allowed / mib : a.Allowed)}").ToArray());
    }

    [TestMethod]
    public void AFloorIgnoresAValueThatComesAndGoesAndKeepsOneThatStays()
    {
        // ARC-DEV-3845: a reading every 10 s; the counted objects jump now and then (a sound voice) around 5,000.
        static ViewerSoakSample[] Run(Func<int, int> objects) => [.. Enumerable.Range(12, 13).Select(i => Sample(10 * i, 1, objects: objects(10 * i)))];
        var jumping = Run(t => t is 120 or 180 or 240 ? 5500 : 5000);
        CollectionAssert.AreEqual(new long[] { 5000, 5000, 5000, 5000, 5000, 5000, 5000, 5000 }, ViewerSoakReport.Floors(jumping, x => x.Objects).ToArray());
        // The last reading alone stands 500 higher than the first: the two-reading verdict fails on it, the floors do not.
        var spikedEnd = Run(t => t == 240 ? 5500 : 5000);
        Assert.AreEqual(1, ViewerSoakLimits.Exceeded(spikedEnd).Count);
        Assert.AreEqual(0, ViewerSoakLimits.ExceededFloors(spikedEnd, ViewerSoakLimits.MoveAllowances).Count);
        // 181 objects that stay raise the floor past the allowance of 180, though a spike on the first reading hides them from the two-reading verdict.
        var leaking = Run(t => t == 120 ? 5500 : t >= 180 ? 5181 : 5000);
        var problems = ViewerSoakLimits.ExceededFloors(leaking, ViewerSoakLimits.MoveAllowances);
        Assert.AreEqual(1, problems.Count, string.Join("; ", problems));
        StringAssert.Contains(problems[0], "objects floor grew by 181 (allowed 180): 5000 -> 5181");
        Assert.AreEqual(0, ViewerSoakLimits.Exceeded(leaking).Count);
        var summary = ViewerSoakReport.FloorSummary(leaking, ViewerSoakLimits.MoveAllowances);
        StringAssert.Contains(summary, "readings=13 floor=60s");
        StringAssert.Contains(summary, "objects 5000.0 -> 5181.0 rise 181.0 allowed 180.0");
    }

    [TestMethod]
    public void FloorsNeedReadingsThatSpanOneOfThemAndLeaveOutAnUnreadableCounter()
    {
        // A floor spans 60 s (half of what a 4-minute run keeps after the warm-up): 50 s of readings make none, 60 s make two.
        Assert.AreEqual(2, ViewerSoakReport.Floors([Sample(120, 1), Sample(180, 1)], x => x.Objects).Count);
        Assert.AreEqual(0, ViewerSoakReport.Floors([Sample(120, 1), Sample(170, 1)], x => x.Objects).Count);
        var problems = ViewerSoakLimits.ExceededFloors([Sample(0, 1), Sample(130, 1), Sample(180, 1)], ViewerSoakLimits.MoveAllowances);
        StringAssert.Contains(problems.Single(), "too few readings after the 120s warm-up (2)");
        Assert.AreEqual(0, ViewerSoakLimits.ExceededFloors([Sample(130, 1, objects: 5000, files: -1), Sample(200, 1, objects: 5000, files: -1)], ViewerSoakLimits.MoveAllowances).Count);
    }

    [TestMethod]
    public void TheWindowMoveAllowancesAreTwiceTheMeasuredFloorRiseRoundedUp()
    {
        // ARC-DEV-3845: docs/workflow/mac-crash-forensics.md, "Soak of window moves".
        const long mib = 1024 * 1024;
        CollectionAssert.AreEqual(new[] { "gcLive=3", "godotStatic=5", "video=17", "workingSet=397", "objects=180", "resources=2", "nodes=20", "orphanNodes=2", "threads=6", "openFiles=4" },
            ViewerSoakLimits.MoveAllowances.Select(a => $"{a.Name}={(a.Allowed >= mib ? a.Allowed / mib : a.Allowed)}").ToArray());
    }

    [TestMethod]
    public void ResourceLineHasEveryCounterAndTheDescriptorCount()
    {
        var mib = 1024L * 1024;
        var line = Sample(90, 3 * mib, workingSet: 500 * mib, files: 52).Text();
        Assert.IsTrue(line.StartsWith(ViewerResourceLine.Prefix + " t=90s fps=59.9 texture=3.0MiB video=0.0MiB", StringComparison.Ordinal), line);
        foreach (var part in new[] { "objects=5090", "resources=700", "nodes=300", "orphans=0", "workingSet=500.0MiB", "threads=33", "openFiles=52", "gc=3/2/1" })
            StringAssert.Contains(line, part);
        StringAssert.Contains(Sample(0, 0, files: -1).Text(), "openFiles=?");
    }

    [TestMethod]
    public void OpenFileDescriptorsAreCountedWhereTheSystemListsThem()
    {
        var count = ViewerResourceLine.OpenFileDescriptors();
        if (OperatingSystem.IsWindows()) { Assert.AreEqual(-1, count); return; }
        Assert.IsTrue(count >= 3, "a process holds at least stdin, stdout and stderr: " + count);
        var before = count;
        var files = Enumerable.Range(0, 5).Select(_ => File.OpenRead(typeof(ViewerSoakTests).Assembly.Location)).ToList();
        try { Assert.IsTrue(ViewerResourceLine.OpenFileDescriptors() >= before + 5, "five opened files show"); }
        finally { foreach (var file in files) file.Dispose(); }
    }

    [TestMethod]
    public void ASteadyRunPassesTheLimits()
    {
        var mib = 1024L * 1024;
        var samples = new[] { Sample(0, 5 * mib, live: 10 * mib, objects: 100), Sample(130, 30 * mib, live: 100 * mib, files: 60, threads: 40, objects: 5000),
            Sample(400, 31 * mib, live: 101 * mib, files: 61, threads: 41, objects: 5001), Sample(700, 30 * mib, live: 119 * mib, files: 64, threads: 48, objects: 5002) };
        Assert.AreEqual(0, ViewerSoakLimits.Exceeded(samples).Count, string.Join("; ", ViewerSoakLimits.Exceeded(samples)));
    }

    [TestMethod]
    public void ACounterThatClimbsPastItsAllowanceFailsAfterTheWarmupOnly()
    {
        var mib = 1024L * 1024;
        // The early rise (before 120 s) is the warm-up; the climb after it is the leak: live heap +20 MiB (allowed 19), descriptors +5 (allowed 4).
        var samples = new[] { Sample(0, 1, live: 1 * mib, files: 10, objects: 5000), Sample(130, 1, live: 100 * mib, files: 40, objects: 5000), Sample(700, 1, live: 120 * mib, files: 45, objects: 5000) };
        var problems = ViewerSoakLimits.Exceeded(samples);
        Assert.AreEqual(2, problems.Count, string.Join("; ", problems));
        StringAssert.Contains(problems[0], "gcLive grew by 20971520 (allowed 19922944)");
        StringAssert.Contains(problems[1], "openFiles grew by 5 (allowed 4)");
        // Objects grown past 2 fail too, and the unreadable descriptor count is not a failure.
        Assert.AreEqual(1, ViewerSoakLimits.Exceeded([Sample(130, 1, objects: 5000, files: -1), Sample(300, 1, objects: 5003, files: -1)]).Count);
    }

    [TestMethod]
    public void ATooShortRunProvesNothingAndSaysSo()
    {
        var problems = ViewerSoakLimits.Exceeded([Sample(0, 1), Sample(60, 1), Sample(150, 1)]);
        Assert.AreEqual(1, problems.Count);
        StringAssert.Contains(problems[0], "too few readings after the 120s warm-up (1)");
    }

    [TestMethod]
    public void TheStageLengthDefaultsAndIsRangeChecked()
    {
        Assert.AreEqual(6, ViewerSoakSettings.StageMinutes(Env(), out var problem));
        Assert.IsNull(problem);
        Assert.AreEqual(30, ViewerSoakSettings.StageMinutes(Env(("ARC_SOAK_STAGE_MINUTES", "30")), out problem));
        Assert.AreEqual(4, ViewerSoakSettings.StageMinutes(Env(("ARC_SOAK_STAGE_MINUTES", "4")), out problem));
        foreach (var bad in new[] { "0", "1", "3", "121", "-1", "2.5", "abc" })
        {
            Assert.IsNull(ViewerSoakSettings.StageMinutes(Env(("ARC_SOAK_STAGE_MINUTES", bad)), out problem), bad);
            StringAssert.Contains(problem, "ARC_SOAK_STAGE_MINUTES");
        }
    }

    [TestMethod]
    public void AShortRunUsesEveryReadingAndSaysSo()
    {
        var summary = ViewerSoakReport.Summary([Sample(0, 1048576), Sample(30, 2097152)]);
        StringAssert.Contains(summary, "run shorter than 120s of warm-up");
        StringAssert.Contains(summary, "texture 1.0MiB -> 2.0MiB (+1.0MiB)");
        Assert.AreEqual("ARC-DEV-2279 soak summary: no samples", ViewerSoakReport.Summary([]));
    }
}
