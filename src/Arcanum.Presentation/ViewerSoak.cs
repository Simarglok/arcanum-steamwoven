using System.Globalization;
using System.Text;

namespace Arcanum.Presentation;

/// <summary>ARC-DEV-2279: the window a soak run opens and holds idle (<c>ARC_SOAK_WINDOW</c>).</summary>
public enum ViewerSoakWindow
{
    /// <summary>No window is opened: the run only logs counters wherever the viewer stands.</summary>
    None,
    /// <summary>The New Character window (menu window 12, the race, gender, background and portrait choice).</summary>
    NewCharacter,
    /// <summary>The character editor in creation mode (menu window 14, the art-heaviest creation window).</summary>
    Editor,
}

/// <summary>
/// ARC-DEV-2279: the soak run's settings, read from environment variables (a development opt-in, never a command-line argument, so
/// the viewer's argument contract and the exported builds' launchers do not change). <c>ARC_SOAK_LOG</c> (a file path) turns it on;
/// <c>ARC_SOAK_WINDOW</c> (<c>new-character</c> or <c>editor</c>) opens that window over the main menu and leaves it idle;
/// <c>ARC_SOAK_INTERVAL</c> (seconds, default 30) is the counters' period; <c>ARC_SOAK_MINUTES</c> (optional) ends the viewer by
/// itself after that long, with a summary line.
/// </summary>
public sealed record ViewerSoakSettings(string LogPath, int IntervalSeconds, int? RunMinutes, ViewerSoakWindow Window)
{
    public const string LogVariable = "ARC_SOAK_LOG";
    public const string WindowVariable = "ARC_SOAK_WINDOW";
    public const string IntervalVariable = "ARC_SOAK_INTERVAL";
    public const string MinutesVariable = "ARC_SOAK_MINUTES";
    public const int DefaultIntervalSeconds = 30;
    public const int MaxIntervalSeconds = 3600;
    public const int MaxRunMinutes = 24 * 60;
    /// <summary>ARC-DEV-1398: the length of the <c>soak</c> smoke stage in minutes (<c>ARC_SOAK_STAGE_MINUTES</c>).</summary>
    public const string StageMinutesVariable = "ARC_SOAK_STAGE_MINUTES";
    public const int DefaultStageMinutes = 6;
    /// <summary>The shortest stage: the 120 s warm-up plus two minutes of readings, so the verdict has at least two readings after the warm-up.</summary>
    public const int MinStageMinutes = 4;
    public const int MaxStageMinutes = 120;

    /// <summary>ARC-DEV-1398: the soak stage's length: the variable (<see cref="MinStageMinutes"/> to <see cref="MaxStageMinutes"/>) or <see cref="DefaultStageMinutes"/>;
    /// null with <paramref name="problem"/> set for a value that cannot be used. The default leaves four minutes after the 120 s warm-up.</summary>
    public static int? StageMinutes(Func<string, string?> get, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(get);
        problem = null;
        if (get(StageMinutesVariable) is not { Length: > 0 } text) return DefaultStageMinutes;
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes is >= MinStageMinutes and <= MaxStageMinutes) return minutes;
        problem = $"{StageMinutesVariable} must be {MinStageMinutes} to {MaxStageMinutes} minutes, not '{text}'";
        return null;
    }

    /// <summary>Reads the settings; null when <c>ARC_SOAK_LOG</c> is unset (no soak), else the settings or, with <paramref name="problem"/>
    /// set, null for a value that cannot be used (the viewer then logs the problem and runs without a soak).</summary>
    public static ViewerSoakSettings? Read(Func<string, string?> get, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(get);
        problem = null;
        var path = get(LogVariable);
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (path.Any(char.IsControl)) { problem = $"{LogVariable} has a control character"; return null; }
        var window = ViewerSoakWindow.None;
        if (get(WindowVariable) is { Length: > 0 } name)
        {
            switch (name)
            {
                case "new-character": window = ViewerSoakWindow.NewCharacter; break;
                case "editor": window = ViewerSoakWindow.Editor; break;
                default: problem = $"{WindowVariable} must be new-character or editor, not '{name}'"; return null;
            }
        }
        var interval = DefaultIntervalSeconds;
        if (get(IntervalVariable) is { Length: > 0 } intervalText
            && (!int.TryParse(intervalText, NumberStyles.None, CultureInfo.InvariantCulture, out interval) || interval is < 1 or > MaxIntervalSeconds))
        { problem = $"{IntervalVariable} must be 1 to {MaxIntervalSeconds} seconds, not '{intervalText}'"; return null; }
        int? minutes = null;
        if (get(MinutesVariable) is { Length: > 0 } minutesText)
        {
            if (!int.TryParse(minutesText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed is < 1 or > MaxRunMinutes)
            { problem = $"{MinutesVariable} must be 1 to {MaxRunMinutes} minutes, not '{minutesText}'"; return null; }
            minutes = parsed;
        }
        return new(path, interval, minutes, window);
    }
}

/// <summary>ARC-DEV-2279: one reading of the process's resource counters. Byte counts are whole bytes; <see cref="Window"/> is what the
/// menu showed at the reading (the window name, or "none" while no menu stands). <see cref="GcHeapBytes"/> counts garbage not yet collected
/// (it saw-tooths with the collections); <see cref="GcLiveBytes"/> is what survived the last full collection (the leak signal).</summary>
public sealed record ViewerSoakSample(
    int ElapsedSeconds, string Window, double Fps,
    long TextureBytes, long VideoBytes, long BufferBytes,
    long Objects, long Resources, long Nodes, long OrphanNodes,
    long GodotStaticBytes, long GcHeapBytes, long GcLiveBytes, int Gen0, int Gen1, int Gen2, long WorkingSetBytes, int Threads, int OpenFiles = -1,
    ViewerFrameStats? Frames = null)
{
    /// <summary>The CSV header of <see cref="Line"/>.</summary>
    public const string Header = "elapsed_s,window,fps,texture_bytes,video_bytes,buffer_bytes,objects,resources,nodes,orphan_nodes,godot_static_bytes,gc_heap_bytes,gc_live_bytes,gc0,gc1,gc2,working_set_bytes,threads,open_files";

    /// <summary>The reading as one CSV row (invariant culture, no quoting needed: the window is an enum name).</summary>
    public string Line()
    {
        var c = CultureInfo.InvariantCulture;
        return string.Join(',', ElapsedSeconds.ToString(c), Window, Fps.ToString("0.0", c),
            TextureBytes.ToString(c), VideoBytes.ToString(c), BufferBytes.ToString(c),
            Objects.ToString(c), Resources.ToString(c), Nodes.ToString(c), OrphanNodes.ToString(c),
            GodotStaticBytes.ToString(c), GcHeapBytes.ToString(c), GcLiveBytes.ToString(c), Gen0.ToString(c), Gen1.ToString(c), Gen2.ToString(c),
            WorkingSetBytes.ToString(c), Threads.ToString(c), OpenFiles.ToString(c));
    }

    /// <summary>ARC-DEV-1398: the reading as the one resource line the viewer's log prints every half minute and the bug report carries
    /// (the CSV row holds the same numbers, but for the frame cost; this is the form a person reads).</summary>
    public string Text()
    {
        var c = CultureInfo.InvariantCulture;
        const double Mib = 1024 * 1024;
        string M(long bytes) => (bytes / Mib).ToString("0.0", c) + "MiB";
        return $"{ViewerResourceLine.Prefix} t={ElapsedSeconds}s fps={Fps.ToString("0.0", c)} texture={(TextureBytes == ViewerResourceLine.NoTexture ? "n/a(metal)" : M(TextureBytes))} video={M(VideoBytes)} buffer={M(BufferBytes)}"
            + $" objects={Objects} resources={Resources} nodes={Nodes} orphans={OrphanNodes} godotStatic={M(GodotStaticBytes)}"
            + $" gcLive={M(GcLiveBytes)} gcHeap={M(GcHeapBytes)} gc={Gen0}/{Gen1}/{Gen2} workingSet={M(WorkingSetBytes)} threads={Threads}"
            + $" openFiles={(OpenFiles < 0 ? "?" : OpenFiles.ToString(c))}"
            // ARC-DEV-3128: fps is the last second's count; the frame cost and collection rates are over the last 30 s (the CSV row keeps its columns).
            + (Frames is { } frames ? " " + frames.Text() : " frameMs=?");
    }
}

/// <summary>ARC-DEV-1398: the resource line and the reading of the one counter Godot has no monitor for.</summary>
public static class ViewerResourceLine
{
    /// <summary>The start of every resource line in the viewer log (grep this).</summary>
    public const string Prefix = "ARC-DEV-1398 resources";
    /// <summary>The period of the resource line when no soak interval is set.</summary>
    public const int DefaultIntervalSeconds = 30;

    /// <summary>ARC-DEV-3333: the texture byte count where there is none to read.</summary>
    public const long NoTexture = -1;

    /// <summary>ARC-DEV-3333: Godot's texture memory monitor as bytes. On the Metal driver the counter underflows (2^63 bytes, or a number
    /// that falls with every map load), so it is not read and the answer is <see cref="NoTexture"/>; video memory holds the textures.</summary>
    public static long TextureBytes(string renderingDriver, Func<long> monitor) => renderingDriver == "metal" ? NoTexture : monitor();

    /// <summary>How many file descriptors the process has open (the listing of <c>/dev/fd</c>, which holds the descriptor of the listing
    /// itself: a constant one more), or -1 where the system has no such folder (Windows) or it cannot be read.</summary>
    public static int OpenFileDescriptors()
    {
        try
        {
            foreach (var folder in new[] { "/dev/fd", "/proc/self/fd" })
                if (Directory.Exists(folder)) return Directory.EnumerateFileSystemEntries(folder).Count();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        return -1;
    }
}

/// <summary>ARC-DEV-2279: the summary of a soak run: for each counter its first and last reading after the warm-up and the change, so
/// a leak (a counter that only climbs) reads at a glance, and the log's rows give the shape.</summary>
public static class ViewerSoakReport
{
    /// <summary>Seconds at the start that count as warm-up (caches fill; the 2274 idle run was flat after two minutes).</summary>
    public const int WarmupSeconds = 120;

    /// <summary>ARC-DEV-2734: the largest amount a later reading stood above an earlier one (0 for a counter that only fell): the most a first-to-last
    /// comparison over any span of these readings could have seen, which the allowances are derived from.</summary>
    public static long LargestRise(IReadOnlyList<ViewerSoakSample> samples, Func<ViewerSoakSample, long> read)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(read);
        long lowest = long.MaxValue, rise = 0;
        foreach (var sample in samples)
        {
            var value = read(sample);
            lowest = Math.Min(lowest, value);
            rise = Math.Max(rise, value - lowest);
        }
        return rise;
    }

    /// <summary>ARC-DEV-3845: the span a floor is taken over: half of what the shortest soak stage keeps after the warm-up, so such a run still compares
    /// its first minute with its last.</summary>
    public const int FloorSeconds = (ViewerSoakSettings.MinStageMinutes * 60 - WarmupSeconds) / 2;

    /// <summary>ARC-DEV-3845: a counter's floors, the least reading of each <see cref="FloorSeconds"/>: of the span that starts at each reading and lies
    /// wholly inside the run, then of the span that ends at the last reading. A value that comes and goes (a sound voice) does not raise a floor, one
    /// that stays does. Empty when the readings span less than <see cref="FloorSeconds"/>.</summary>
    public static IReadOnlyList<long> Floors(IReadOnlyList<ViewerSoakSample> samples, Func<ViewerSoakSample, long> read)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(read);
        if (samples.Count < 2 || samples[^1].ElapsedSeconds - samples[0].ElapsedSeconds < FloorSeconds) return [];
        var floors = new List<long>();
        long Floor(int from, int to) => samples.Where(s => s.ElapsedSeconds >= from && s.ElapsedSeconds <= to).Min(read);
        foreach (var sample in samples)
            if (sample.ElapsedSeconds + FloorSeconds <= samples[^1].ElapsedSeconds) floors.Add(Floor(sample.ElapsedSeconds, sample.ElapsedSeconds + FloorSeconds));
        floors.Add(Floor(samples[^1].ElapsedSeconds - FloorSeconds, samples[^1].ElapsedSeconds));
        return floors;
    }

    /// <summary>ARC-DEV-3845: the floors of the counters a table of allowances judges, after the warm-up: first, last and the largest rise of a later
    /// floor over an earlier one (the number a floor allowance is derived from), memory in MiB.</summary>
    public static string FloorSummary(IReadOnlyList<ViewerSoakSample> samples, IReadOnlyList<(string Name, long Allowed, Func<ViewerSoakSample, long> Read)> allowances)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(allowances);
        var steady = samples.Where(sample => sample.ElapsedSeconds >= WarmupSeconds).ToList();
        var text = new StringBuilder("ARC-DEV-3845 soak floors: ");
        text.Append(CultureInfo.InvariantCulture, $"readings={steady.Count} floor={FloorSeconds}s");
        foreach (var (name, allowed, read) in allowances)
        {
            var floors = Floors(steady, read);
            if (floors.Count == 0 || floors[0] < 0) continue;
            var memory = steady.Max(read) >= 1024 * 1024;
            double scale = memory ? 1024 * 1024 : 1; var unit = memory ? "MiB" : "";
            long rise = 0, lowest = long.MaxValue;
            foreach (var floor in floors) { lowest = Math.Min(lowest, floor); rise = Math.Max(rise, floor - lowest); }
            string N(long value) => (value / scale).ToString("0.0", CultureInfo.InvariantCulture) + unit;
            text.Append(CultureInfo.InvariantCulture, $" | {name} {N(floors[0])} -> {N(floors[^1])} rise {N(rise)} allowed {N(allowed)}");
        }
        return text.ToString();
    }

    /// <summary>The one-line summary; the readings before <see cref="WarmupSeconds"/> are left out (all of them when the run was shorter,
    /// with the note).</summary>
    public static string Summary(IReadOnlyList<ViewerSoakSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0) return "ARC-DEV-2279 soak summary: no samples";
        var steady = samples.Where(sample => sample.ElapsedSeconds >= WarmupSeconds).ToList();
        var note = "";
        if (steady.Count < 2) { steady = [.. samples]; note = $" (run shorter than {WarmupSeconds}s of warm-up: all readings used)"; }
        var first = steady[0]; var last = steady[^1];
        var text = new StringBuilder("ARC-DEV-2279 soak summary: ");
        text.Append(CultureInfo.InvariantCulture, $"samples={samples.Count} span={last.ElapsedSeconds}s window={last.Window}{note}");
        void Counter(string name, Func<ViewerSoakSample, long> read, double scale = 1, string unit = "")
        {
            var c = CultureInfo.InvariantCulture;
            long from = read(first), to = read(last), max = steady.Max(read);
            text.Append(c, $" | {name} {(from / scale).ToString("0.0", c)}{unit} -> {(to / scale).ToString("0.0", c)}{unit} ({((to - from) / scale).ToString("+0.0;-0.0;0.0", c)}{unit}) max {(max / scale).ToString("0.0", c)}{unit} rise {(LargestRise(steady, read) / scale).ToString("0.0", c)}{unit}");
        }
        const double Mib = 1024 * 1024;
        if (steady.Any(x => x.TextureBytes == ViewerResourceLine.NoTexture)) text.Append(" | texture n/a");
        else Counter("texture", x => x.TextureBytes, Mib, "MiB");
        Counter("video", x => x.VideoBytes, Mib, "MiB");
        Counter("godotStatic", x => x.GodotStaticBytes, Mib, "MiB");
        Counter("gcHeap", x => x.GcHeapBytes, Mib, "MiB");
        Counter("gcLive", x => x.GcLiveBytes, Mib, "MiB");
        Counter("workingSet", x => x.WorkingSetBytes, Mib, "MiB");
        Counter("objects", x => x.Objects);
        Counter("resources", x => x.Resources);
        Counter("nodes", x => x.Nodes);
        Counter("orphanNodes", x => x.OrphanNodes);
        Counter("threads", x => x.Threads);
        if (first.OpenFiles >= 0 && last.OpenFiles >= 0) Counter("openFiles", x => x.OpenFiles);
        return text.ToString();
    }
}

/// <summary>
/// ARC-DEV-1398: the verdict of a scripted soak (the <c>soak</c> smoke stage). A counter that grows by more than its allowance between
/// the first and the last reading after the warm-up fails the run (video memory: between its first and last floor). ARC-DEV-2734: every allowance is derived by <see cref="FromRise"/> from the
/// largest rise of the counter in a measured 45-minute run on the Mac (205 cycles, 1,020 window moves; the table and the way to measure again
/// are in docs/workflow/mac-crash-forensics.md, "Soak allowances"). The render texture counter is not judged: on Metal it is no growth signal
/// (#3333), and the video memory, which holds the textures, is judged.
/// </summary>
public static class ViewerSoakLimits
{
    private const long Mib = 1024 * 1024;

    /// <summary>ARC-DEV-2734: the allowance of a counter from the largest rise measured for it, in <paramref name="unit"/>s (bytes of a MiB, or 1 for
    /// a count): twice the rise, a rise under one unit taken as one unit, rounded up to a whole unit.</summary>
    public static long FromRise(double measuredRise, long unit) => (long)Math.Ceiling(2 * Math.Max(measuredRise, 1)) * unit;

    /// <summary>The counters, their allowed growth (in the unit of the counter: bytes, or a count) and how to read them. The number given to
    /// <see cref="FromRise"/> is the measured rise (MiB for the memory counters).</summary>
    public static IReadOnlyList<(string Name, long Allowed, Func<ViewerSoakSample, long> Read)> Allowances { get; } =
    [
        ("gcLive", FromRise(9.1, Mib), x => x.GcLiveBytes), ("godotStatic", FromRise(0.3, Mib), x => x.GodotStaticBytes),
        ("video", FromRise(5.8, Mib), x => x.VideoBytes), ("workingSet", FromRise(94.6, Mib), x => x.WorkingSetBytes),
        ("objects", FromRise(1, 1), x => x.Objects), ("resources", FromRise(0, 1), x => x.Resources), ("nodes", FromRise(0, 1), x => x.Nodes),
        ("orphanNodes", FromRise(0, 1), x => x.OrphanNodes), ("threads", FromRise(4, 1), x => x.Threads), ("openFiles", FromRise(2, 1), x => x.OpenFiles),
    ];

    /// <summary>ARC-DEV-3845: the floor allowances (<see cref="ExceededFloors"/>) of the <c>soak-moves</c> stage, by the same rule from the largest rise of
    /// each counter's floor in its own measured 45-minute run (495 cycles, 990 window moves with the AI host on; the table is in
    /// docs/workflow/mac-crash-forensics.md, "Soak of window moves").</summary>
    public static IReadOnlyList<(string Name, long Allowed, Func<ViewerSoakSample, long> Read)> MoveAllowances { get; } =
    [
        ("gcLive", FromRise(1.5, Mib), x => x.GcLiveBytes), ("godotStatic", FromRise(2.4, Mib), x => x.GodotStaticBytes),
        ("video", FromRise(8.5, Mib), x => x.VideoBytes), ("workingSet", FromRise(198.3, Mib), x => x.WorkingSetBytes),
        ("objects", FromRise(90, 1), x => x.Objects), ("resources", FromRise(0, 1), x => x.Resources), ("nodes", FromRise(10, 1), x => x.Nodes),
        ("orphanNodes", FromRise(0, 1), x => x.OrphanNodes), ("threads", FromRise(3, 1), x => x.Threads), ("openFiles", FromRise(2, 1), x => x.OpenFiles),
    ];

    /// <summary>The counters that grew past their allowance between the first and last reading at or after the warm-up; the single entry
    /// "too few readings after the warm-up" when fewer than two readings are left (a run that short proves nothing). Empty: the soak holds.
    /// A counter the system cannot read (open files -1) is left out. Video memory is judged by its floors (<see cref="VideoGrowth"/>), for which
    /// <paramref name="screenBufferBytes"/> is the size of one screen buffer of the window (0: unknown, no step is excused).</summary>
    public static IReadOnlyList<string> Exceeded(IReadOnlyList<ViewerSoakSample> samples, int warmupSeconds = ViewerSoakReport.WarmupSeconds, long screenBufferBytes = 0) =>
        Exceeded(samples, Allowances, warmupSeconds, screenBufferBytes);

    /// <summary>The screen buffers a window that draws without display sync holds beyond the one it holds with it, as the counter showed them in the
    /// run of issue 6403 (28.5 MiB at 2560 x 1440).</summary>
    public const int UnsyncedScreenBuffers = 2;

    /// <summary>How far a change between two readings may differ from the size of the screen's buffers and still be theirs: the largest rise of video
    /// memory in the run the allowances come from, rounded up to a whole MiB.</summary>
    public const long LevelTolerance = 6 * Mib;

    /// <summary>The size of one screen buffer of a window: four bytes a pixel.</summary>
    public static long ScreenBufferBytes(int width, int height) => 4L * width * height;

    /// <summary>The growth of video memory over readings after the warm-up, the screen's own buffers taken off (<see cref="WithoutScreenBuffers"/>): the
    /// last floor (<see cref="ViewerSoakReport.Floors"/>) against the first, so a level the counter leaves again within a minute is no growth; the last
    /// reading against the first when they span no floor.</summary>
    public static (long From, long To) VideoGrowth(IReadOnlyList<ViewerSoakSample> steady, long screenBufferBytes)
    {
        var own = WithoutScreenBuffers(steady, screenBufferBytes);
        var floors = ViewerSoakReport.Floors(own, x => x.VideoBytes);
        return floors.Count > 0 ? (floors[0], floors[^1]) : (own[0].VideoBytes, own[^1].VideoBytes);
    }

    /// <summary>The readings with <see cref="UnsyncedScreenBuffers"/> screen buffers taken off the video memory of those that hold them. The readings are
    /// followed one by one: a rise of that size (within <see cref="LevelTolerance"/>) takes the buffers, a fall of that size gives them back, and a run
    /// whose first such change is a fall began with them. They are held once at most, so a second rise before a fall stays growth, as does every change
    /// of another size. Not told apart: something of just that size that is kept once in the whole run.</summary>
    public static IReadOnlyList<ViewerSoakSample> WithoutScreenBuffers(IReadOnlyList<ViewerSoakSample> steady, long screenBufferBytes)
    {
        ArgumentNullException.ThrowIfNull(steady);
        var step = UnsyncedScreenBuffers * screenBufferBytes;
        // A step this small is no more than the counter's own unrest twice over.
        if (step <= 3 * LevelTolerance) return steady;
        int Change(int i) => steady[i].VideoBytes - steady[i - 1].VideoBytes is var change && Math.Abs(Math.Abs(change) - step) <= LevelTolerance ? Math.Sign(change) : 0;
        var held = Enumerable.Range(1, Math.Max(steady.Count - 1, 0)).Select(Change).FirstOrDefault(change => change != 0) < 0;
        var own = new List<ViewerSoakSample>(steady.Count);
        for (var i = 0; i < steady.Count; i++)
        {
            if (i > 0 && Change(i) is not 0 and var change) held = change > 0;
            own.Add(held ? steady[i] with { VideoBytes = steady[i].VideoBytes - step } : steady[i]);
        }
        return own;
    }

    /// <summary>ARC-DEV-3845: the verdict on floors: a counter whose last floor (<see cref="ViewerSoakReport.Floors"/>) after the warm-up stands more than
    /// its allowance above the first fails. The single entry "too few readings ..." when the readings after the warm-up do not span one floor.</summary>
    public static IReadOnlyList<string> ExceededFloors(IReadOnlyList<ViewerSoakSample> samples,
        IReadOnlyList<(string Name, long Allowed, Func<ViewerSoakSample, long> Read)> allowances, int warmupSeconds = ViewerSoakReport.WarmupSeconds)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(allowances);
        var steady = samples.Where(sample => sample.ElapsedSeconds >= warmupSeconds).ToList();
        if (steady.Count < 2 || steady[^1].ElapsedSeconds - steady[0].ElapsedSeconds < ViewerSoakReport.FloorSeconds)
            return ["too few readings after the " + warmupSeconds.ToString(CultureInfo.InvariantCulture) + "s warm-up (" + steady.Count.ToString(CultureInfo.InvariantCulture) + ")"];
        var problems = new List<string>();
        foreach (var (name, allowed, read) in allowances)
        {
            var floors = ViewerSoakReport.Floors(steady, read);
            if (floors[0] < 0 || floors[^1] < 0) continue;
            if (floors[^1] - floors[0] > allowed) problems.Add($"{name} floor grew by {(floors[^1] - floors[0]).ToString(CultureInfo.InvariantCulture)} (allowed {allowed.ToString(CultureInfo.InvariantCulture)}): {floors[0].ToString(CultureInfo.InvariantCulture)} -> {floors[^1].ToString(CultureInfo.InvariantCulture)}");
        }
        return problems;
    }

    private static IReadOnlyList<string> Exceeded(IReadOnlyList<ViewerSoakSample> samples,
        IReadOnlyList<(string Name, long Allowed, Func<ViewerSoakSample, long> Read)> allowances, int warmupSeconds, long screenBufferBytes)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var steady = samples.Where(sample => sample.ElapsedSeconds >= warmupSeconds).ToList();
        if (steady.Count < 2) return ["too few readings after the " + warmupSeconds.ToString(CultureInfo.InvariantCulture) + "s warm-up (" + steady.Count.ToString(CultureInfo.InvariantCulture) + ")"];
        var problems = new List<string>();
        foreach (var (name, allowed, read) in allowances)
        {
            var (from, to) = name == "video" ? VideoGrowth(steady, screenBufferBytes) : (read(steady[0]), read(steady[^1]));
            if (from < 0 || to < 0) continue;
            if (to - from > allowed) problems.Add($"{name} grew by {(to - from).ToString(CultureInfo.InvariantCulture)} (allowed {allowed.ToString(CultureInfo.InvariantCulture)}): {from.ToString(CultureInfo.InvariantCulture)} -> {to.ToString(CultureInfo.InvariantCulture)}");
        }
        return problems;
    }
}
