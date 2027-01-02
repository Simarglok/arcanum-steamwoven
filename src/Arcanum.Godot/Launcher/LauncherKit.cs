using System.Collections.Concurrent;
using System.Diagnostics;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The sizes a part has at once: that of the window, and those of the signs and prompts, which grow with the text as a whole.</summary>
internal enum LauncherPartSize { Usual, Prompt, Side }

/// <summary>The parts of the kit as textures for one window and one size of the text. Empty once the launcher closed or others took their place.</summary>
internal sealed class LauncherParts(PadKit kit, Dictionary<(string Part, LauncherPartSize Size), Texture2D> textures)
{
    public PadKit Kit => kit;
    internal int Count => textures.Count;
    public Texture2D? Texture(string part, LauncherPartSize size) => textures.GetValueOrDefault((part, size));
    public void Drop() => textures.Clear();

    /// <summary>The parts of a kind and state; null, when one of them cannot be drawn: then the element is drawn plainly.</summary>
    public IReadOnlyList<PadLaid>? For(string kind, string state, LauncherPartSize size) => kit.For(kind, state) is { } laid && laid.All(one => textures.ContainsKey((one.Part.Name, size))) ? laid : null;
}

/// <summary>
/// Makes the parts the launcher is drawn with, on a worker, in the theme in use: the first ones are waited for, and while those for another window are made the old ones are drawn larger or smaller. Without a kit there are none
/// and the launcher is drawn plainly; what is wrong with it is told once. (ARC-UI-6420)
/// </summary>
internal sealed class LauncherKit(Func<string, byte[]?>? read = null, Action<string>? say = null)
{
    private static readonly string[] Shared = ["page", "panel", "row", "row.grey", "row.marked", "row.focus", "row.focus.grey", "tab.marked", "divider", "scroll", "scroll.thumb"], Grown = ["prompt", "sign"];

    private sealed record Made(PadKit? Kit, IReadOnlyList<(PadKitPictures.Sized Part, LauncherPartSize Size)> Parts, double Milliseconds);

    private readonly Func<string, byte[]?> _read = read ?? PadKitFiles.Read;
    private readonly Action<string> _say = say ?? GD.PushWarning;
    private (string Theme, double Usual, double Prompt, double Side)? _asked;
    private (string Theme, PadKit? Kit)? _known;
    private Task<Made>? _making;
    private bool _had;

    /// <summary>When the launcher was asked for, in milliseconds since the start.</summary>
    internal ulong Begun { get; } = Time.GetTicksMsec();
    private LauncherParts? _before;
    private string? _theme;

    /// <summary>The theme the launcher is drawn in, that of the player's choice; another one shows with the next frames. A test sets one that stays.</summary>
    internal string Theme { get => _theme ?? PadKitFiles.Theme; set => _theme = value; }

    /// <summary>There is no kit to draw with.</summary>
    internal bool Plain => _had && Parts is null;

    /// <summary>What can be drawn with now; null: nothing, and the launcher is plain.</summary>
    internal LauncherParts? Parts { get; private set; }

    /// <summary>The parts on the screen are those of this very window.</summary>
    internal bool Settled => _making is null;

    /// <summary>Asks for the parts at so many pixels a unit.</summary>
    internal LauncherParts? Fit(double usual, double prompt, double side)
    {
        Ask(usual, prompt, side);
        // Without any yet the launcher would be plain for a moment.
        if (_making is { } making && (making.IsCompleted || !_had)) { _making = null; Take(making); }
        return Parts;
    }

    /// <summary>Begins to make them without waiting, before the launcher is there to draw.</summary>
    internal void Ask(double usual, double prompt, double side)
    {
        // The same window gives the same numbers, however the engine stretches it.
        var wanted = (Theme, Math.Round(usual, 4), Math.Round(prompt, 4), Math.Round(side, 4));
        if (_asked == wanted || _making is not null) return;
        _asked = wanted;
        var known = _known is { } kept && kept.Theme == Theme ? kept : ((string, PadKit?)?)null;
        _making = Task.Run(() => Make(wanted, known));
    }

    /// <summary>Everything is drawn with the present parts: those before them go.</summary>
    internal void Drawn()
    {
        _before?.Drop();
        _before = null;
    }

    /// <summary>The launcher closed: the game needs the memory.</summary>
    internal void Drop()
    {
        Drawn();
        Parts?.Drop();
        (Parts, _asked, _making, _had) = (null, null, null, false);
    }

    private Made Make((string Theme, double Usual, double Prompt, double Side) wanted, (string Theme, PadKit? Kit)? known)
    {
        var started = Stopwatch.GetTimestamp();
        // A kit that was read stays, with what it told is missing.
        var kit = known is { } kept ? kept.Kit : PadKit.Read(wanted.Theme, _read, _say);
        var parts = new ConcurrentBag<(PadKitPictures.Sized, LauncherPartSize)>();
        if (kit is not null)
        {
            PadPart[] Of(IEnumerable<string> kinds) => [.. kinds.SelectMany(kind => kit.For(kind) ?? []).Select(laid => laid.Part).Distinct()];
            var usual = Of(Shared.Concat(kit.Kinds.Where(kind => kind.Value == "launcher").Select(kind => kind.Key)));
            var grown = Of(Grown);
            var jobs = usual.Select(part => (part, wanted.Usual, LauncherPartSize.Usual)).Concat(grown.Select(part => (part, wanted.Prompt, LauncherPartSize.Prompt))).Concat(grown.Select(part => (part, wanted.Side, LauncherPartSize.Side)));
            // The largest first, so that no worker is left with them at the end.
            Parallel.ForEach(Partitioner.Create(jobs.OrderByDescending(job => job.part.Width * job.part.Height).ToArray(), loadBalance: true), job => { if (PadKitPictures.At(kit, job.part, job.Item2) is { } sized) parts.Add((sized, job.Item3)); });
        }
        return new(kit, [.. parts], Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private void Take(Task<Made> making)
    {
        var (theme, waited) = (_asked!.Value.Theme, Stopwatch.GetTimestamp());
        Made made;
        // Whatever went wrong on the worker, the launcher is drawn plainly and goes on.
        try { made = making.GetAwaiter().GetResult(); }
        catch (Exception error) { GD.PushWarning($"the launcher's kit was not made: {error.Message}"); made = new(null, [], 0); }
        var (wait, started) = (Stopwatch.GetElapsedTime(waited).TotalMilliseconds, Stopwatch.GetTimestamp());
        (_known, _had) = ((theme, made.Kit), true);
        _before?.Drop();
        _before = Parts;
        Parts = made.Kit is null ? null : new(made.Kit, made.Parts.ToDictionary(one => (one.Part.Part.Name, one.Size), one => (Texture2D)PadKitPictures.Texture(one.Part, one.Part.Rgba)));
        GD.Print($"ARC-UI-6420 launcher kit theme={(made.Kit is null ? "none" : theme)} parts={Parts?.Count ?? 0} made={made.Milliseconds:0} ms waited={wait:0} ms upload={Stopwatch.GetElapsedTime(started).TotalMilliseconds:0.0} ms textures={made.Parts.Sum(part => (long)part.Part.Rgba.Length) / 1048576d:0.0} MB");
    }
}
