using System.Collections.Concurrent;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>How an actor covers one step (ARC-WORLD-020, research ARC-RES-047 L1–L8). ARC-RENDER-2539: <see cref="Sneak"/> is the stealth walk
/// (animation 3) of a concealed critter below prowling expert (the gait function 0x42EDC0); appended so the stored numbers of the others hold.</summary>
public enum MovementGait { Walk, Run, Sneak }

/// <summary>One gait's ART stride: frames per cycle, the ART rate, and what the frame offsets of one cycle add up
/// to on an axis step (one coordinate changes) and on a diagonal step, as positive screen pixels.</summary>
public sealed record GaitStride(int FramesPerCycle, int ArtFramesPerSecond, int AxisDx, int AxisDy, int DiagonalPixels)
{
    public bool IsValid => FramesPerCycle > 0 && ArtFramesPerSecond > 0 && AxisDx >= 0 && AxisDy >= 0
        && AxisDx * AxisAlong + AxisDy * AxisAcross > 0 && DiagonalPixels > 0;
    // One axis step moves the anchor (40, 20) screen pixels, a diagonal step 80 pixels across (or 40 down, the same
    // tile fraction for this symmetric stride), research L7.
    internal const int AxisAlong = 40, AxisAcross = 20, DiagonalStep = 80;

    /// <summary>The offsets of the ART's single frames, which only <see cref="HeroStride"/> reads; null for a stride given by its sums alone or an ART without the eight rotations.</summary>
    public StrideFrames? Frames { get; init; }

    /// <summary>
    /// The stride of a walk or run ART (research L7): the offsets of one cycle on an axis rotation (group 1) and on a diagonal
    /// rotation (group 2), as positive pixels; <see cref="ActorDiagnosticProfile.HumanFixedArea"/>'s strides restate the same sums. Not checked (<see cref="IsValid"/>).
    /// </summary>
    public static GaitStride Of(Arcanum.Data.ArtMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        (int X, int Y) Sum(int group)
        {
            var (x, y) = (0, 0);
            for (var frame = 0; frame < metadata.Header.FramesPerGroup; frame++) { var row = metadata.GetFrame(group, frame); x += row.OffsetX; y += row.OffsetY; }
            return (x, y);
        }
        var (axisX, axisY) = Sum(1); var (diagonal, _) = Sum(2);
        return new(metadata.Header.FramesPerGroup, metadata.Header.FramesPerSecond, Math.Abs(axisX), Math.Abs(axisY), Math.Abs(diagonal)) { Frames = StrideFrames.Of(metadata) };
    }
}

/// <summary>The pixel offset each frame of a walk or run ART adds to the walker, by rotation (<see cref="NeighborDirection"/>, the original's numbers). Compared by value, as the stride that holds it.</summary>
public sealed class StrideFrames : IEquatable<StrideFrames>
{
    private const int Rotations = 8;
    private readonly (int X, int Y)[] _offsets;

    /// <param name="offsets">The frames of rotation 0, then those of rotation 1 and so on.</param>
    public StrideFrames(IEnumerable<(int X, int Y)> offsets)
    {
        _offsets = [.. offsets];
        if (_offsets.Length == 0 || _offsets.Length % Rotations != 0) throw new ArgumentException("STRIDE_FRAMES_INVALID");
    }

    public int Count => _offsets.Length / Rotations;
    public (int X, int Y) this[NeighborDirection rotation, int frame] => _offsets[(int)rotation * Count + frame];

    /// <summary>The frames as 0x5031C0 reads them for a critter: rotations 1 to 3 are 7 to 5 mirrored, their x offset negated.</summary>
    public static StrideFrames? Of(Arcanum.Data.ArtMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var count = metadata.Header.FramesPerGroup;
        if (metadata.Header.PhysicalGroupCount != Rotations || count <= 0) return null;
        return new(from rotation in Enumerable.Range(0, Rotations)
                   let mirrored = rotation is > 0 and < 4
                   from index in Enumerable.Range(0, count)
                   let frame = metadata.GetFrame(mirrored ? Rotations - rotation : rotation, index)
                   select (mirrored ? -frame.OffsetX : frame.OffsetX, frame.OffsetY));
    }

    public bool Equals(StrideFrames? other) => other is not null && _offsets.AsSpan().SequenceEqual(other._offsets);
    public override bool Equals(object? obj) => Equals(obj as StrideFrames);
    public override int GetHashCode() { var hash = new HashCode(); foreach (var offset in _offsets) hash.Add(offset); return hash.ToHashCode(); }
}

/// <summary>
/// ARC-WORLD-5458 (ledger WP1 to WP4): what the original's frame pause of a walk, a run and a stealth walk reads from the critter: its effective Speed (stat 11, 1..100, with
/// haste, slowing, overload, crippled legs and Tempus Fugit in it), whether it is shrunk (spell flag 0x80000: the pause is doubled after its limits) and whether one of the four elemental
/// body spells (spell flags 0x3C) is on it, which plays the ART's own rate instead of the Speed's.
/// </summary>
public readonly record struct GaitPace(int Speed, bool Shrunk = false, bool ArtPaced = false)
{
    /// <summary>The pace of an actor nobody answers for (no hero, no sheet): the middle rate.</summary>
    public static GaitPace Base => new(GaitTiming.BaseSpeed);
}

/// <summary>Exact step durations per gait for one actor: the original's ART-driven stride at a frame rate chosen by
/// Speed. Time per tile = frames × frame time ÷ tiles per cycle, where the tiles per cycle are the cycle's offsets
/// projected on the step (research L6–L8). This is a per-tile average, not per-frame parity (research U1).</summary>
public sealed class GaitTiming
{
    /// <summary>Provenance code a run step's permit carries, so the presentation draws the run ART for it.</summary>
    public const string RunProvenance = "GAIT_RUN";
    public const string WalkProvenance = "GAIT_WALK";
    /// <summary>ARC-RENDER-2539: provenance code of a stealth-walk step (drawn with the stealth ART, animation 3, else the walk ART).</summary>
    public const string SneakProvenance = "GAIT_SNEAK";
    /// <summary>ARC-WORLD-021: provenance code of a window-jump step, drawn with the vault ART.</summary>
    public const string VaultProvenance = "GAIT_VAULT";
    private readonly StepDuration _walkAxis, _walkDiagonal, _runAxis, _runDiagonal, _sneakAxis, _sneakDiagonal;

    // ARC-WORLD-5458: the frame pause of each gait (walk, run, sneak), and the timings of the same body at other paces, built once each and shared by them all.
    private readonly int[] _pauses;
    private readonly GaitTiming _body;
    private readonly ConcurrentDictionary<GaitPace, GaitTiming> _paces;

    /// <summary>The Speed of an actor whose own is not known (the middle rate, research L6).</summary>
    public const int BaseSpeed = 8;

    /// <param name="vaultFrames">The vault ART's frames; with <paramref name="vaultFramesPerSecond"/> it gives the
    /// window-jump step one frame per 1000/fps ms, without Speed scaling (research ARC-RES-047 W4). Zero means no
    /// vault: a window jump then takes the walk or run step time.</param>
    /// <param name="rateBonus">ARC-UI-039: what the body adds to every walk and run rate: 4 for a dwarf or halfling body, else 0
    /// (research L6, <see cref="HeroBody.GaitRateBonus"/>).</param>
    /// <param name="sneak">ARC-RENDER-2539: the stealth ART's stride (animation 3). Null for a body without that ART: the repair then plays the walk ART
    /// (ledger MA1, pair 3 to 1), so the walk's stride goes at the stealth rate.</param>
    /// <param name="vaultActionFrame">The vault ART's action frame, at which the body moves to the far tile (2 for every installed jumping body but one, 8 there).</param>
    public GaitTiming(GaitStride walk, GaitStride run, int speed, int vaultFrames = 0, int vaultFramesPerSecond = 0, int rateBonus = 0, GaitStride? sneak = null, int vaultActionFrame = 2)
    {
        ArgumentNullException.ThrowIfNull(walk); ArgumentNullException.ThrowIfNull(run);
        if (!walk.IsValid || !run.IsValid || sneak is { IsValid: false } || speed < 0 || vaultFrames < 0 || vaultFramesPerSecond < 0
            || (vaultFrames == 0) != (vaultFramesPerSecond == 0) || vaultFramesPerSecond > 1000 || rateBonus is not (0 or 4)) throw new ArgumentException("GAIT_STRIDE_INVALID");
        Walk = walk; Run = run; Sneak = sneak ?? walk; Speed = speed; RateBonus = rateBonus;
        // The vault frame time is the ART rate alone (1000 / fps ms, the source's set-animation pause, research W4); the
        // 30..800 ms clamp belongs to the Speed-scaled move rate (L6) and does not apply.
        Vault = vaultFrames == 0 ? null : StepDuration.Of(vaultFrames * (long)(1000 / vaultFramesPerSecond), 1000);
        VaultFrameMs = vaultFrames == 0 ? 0 : 1000 / vaultFramesPerSecond;
        VaultEntry = vaultFrames < 2 ? null : StepDuration.Of(Arcanum.Simulation.Navigation.WindowJumpRules.FramesBeforeShift(vaultFrames, vaultActionFrame) * (long)VaultFrameMs, 1000);
        (_body, _paces) = (this, new());
        _pauses = [Pause(MovementGait.Walk), Pause(MovementGait.Run), Pause(MovementGait.Sneak)];
        (_walkAxis, _walkDiagonal) = Durations(Walk, _pauses[0]);
        (_runAxis, _runDiagonal) = Durations(Run, _pauses[1]);
        (_sneakAxis, _sneakDiagonal) = Durations(Sneak, _pauses[2]);

        int Pause(MovementGait gait) => FrameMilliseconds(FramesPerSecond(gait, speed, rateBonus));
    }

    // The same body at another pace (Paced): the strides and the vault stay, only the pauses change.
    private GaitTiming(GaitTiming body, GaitPace pace)
    {
        (Walk, Run, Sneak, Vault, VaultEntry, VaultFrameMs, RateBonus, Speed, _body, _paces) = (body.Walk, body.Run, body.Sneak, body.Vault, body.VaultEntry, body.VaultFrameMs, body.RateBonus, pace.Speed, body, body._paces);
        _pauses = [Pause(MovementGait.Walk), Pause(MovementGait.Run), Pause(MovementGait.Sneak)];
        (_walkAxis, _walkDiagonal) = Durations(Walk, _pauses[0]);
        (_runAxis, _runDiagonal) = Durations(Run, _pauses[1]);
        (_sneakAxis, _sneakDiagonal) = Durations(Sneak, _pauses[2]);

        int Pause(MovementGait gait) => FramePause(pace.ArtPaced ? Stride(gait).ArtFramesPerSecond : FramesPerSecond(gait, pace.Speed, body.RateBonus), pace.Shrunk);
    }

    /// <summary>ARC-WORLD-5458: this body's timing at <paramref name="pace"/>: only the time of a frame changes, never the way a frame covers (the original's walk step moves
    /// one frame's offset whatever the pause). Kept per pace, so a step allocates nothing.</summary>
    public GaitTiming Paced(GaitPace pace)
    {
        // From 30 the rate is the high one, and an ART's own rate reads no Speed: one timing each.
        pace = pace with { Speed = pace.ArtPaced ? BaseSpeed : Math.Clamp(pace.Speed, 1, 30) };
        return _paces.GetOrAdd(pace, static (wanted, body) => new(body, wanted), _body);
    }

    /// <summary>ARC-WORLD-5458: the milliseconds of one frame of a gait at this timing's pace.</summary>
    public int FrameMs(MovementGait gait) => _pauses[(int)gait];

    /// <summary>ARC-WORLD-5458: the milliseconds of one frame of the step <paramref name="permit"/> admitted, worked back from its duration, so the frames of a step keep the pace it was
    /// admitted at while the critter's Speed changes. A window jump plays at its ART's own; the walk's pause for no step and a step of a fixed duration.</summary>
    public double FrameMs(StepAssessmentTiming? permit)
    {
        if (permit?.Duration is not { } duration) return FrameMs(MovementGait.Walk);
        if (permit.Provenance.Contains(VaultProvenance) && VaultFrameMs > 0) return VaultFrameMs;
        MovementGait gait;
        if (permit.Provenance.Contains(RunProvenance)) gait = MovementGait.Run;
        else if (permit.Provenance.Contains(SneakProvenance)) gait = MovementGait.Sneak;
        else if (permit.Provenance.Contains(WalkProvenance)) gait = MovementGait.Walk;
        else return FrameMs(MovementGait.Walk);
        var mine = For(gait, permit.Key.Direction).Value;
        var step = duration.Value;
        // The durations of one gait and direction differ by the pause alone.
        return (double)step.Numerator / (double)step.Denominator * (double)mine.Denominator / (double)mine.Numerator * FrameMs(gait);
    }

    /// <summary>The stride of one gait.</summary>
    public GaitStride Stride(MovementGait gait) => gait switch { MovementGait.Run => Run, MovementGait.Sneak => Sneak, _ => Walk };

    public GaitStride Walk { get; }
    public GaitStride Run { get; }
    /// <summary>ARC-RENDER-2539: the stealth walk's stride: the stealth ART's, else the walk's (a body without animation 3).</summary>
    public GaitStride Sneak { get; }
    public int Speed { get; }
    /// <summary>ARC-UI-039: the body's rate bonus (0, or 4 for a dwarf or halfling body).</summary>
    public int RateBonus { get; }
    /// <summary>The window-jump (vault) step duration, or null without a vault.</summary>
    public StepDuration? Vault { get; }
    /// <summary>The time from the vault's start to the moment its body stands on the far tile (ledger R5777-3); null without a vault of two frames.</summary>
    public StepDuration? VaultEntry { get; }
    /// <summary>The milliseconds of one frame of the vault (0 without a vault): its ART's own rate, whatever the Speed.</summary>
    public int VaultFrameMs { get; }

    /// <summary>The fixed diagnostic human (ARC-RES-047 L7, HumanFixed walk 2668 / run 2671, vault 2677) at base Speed 8.</summary>
    public static GaitTiming HumanFixed { get; } = new(ActorDiagnosticProfile.HumanFixedArea.Walk.Stride!, ActorDiagnosticProfile.HumanFixedArea.Run!.Stride!, BaseSpeed,
        ActorDiagnosticProfile.HumanFixedArea.Vault!.FramesPerGroup, ActorDiagnosticProfile.HumanFixedArea.Vault.RawFramesPerSecond);

    public StepDuration For(MovementGait gait, NeighborDirection direction)
    {
        var diagonal = direction is NeighborDirection.XMinusYMinus or NeighborDirection.XMinusYPlus
            or NeighborDirection.XPlusYPlus or NeighborDirection.XPlusYMinus;
        return (gait, diagonal) switch
        {
            (MovementGait.Walk, false) => _walkAxis, (MovementGait.Walk, true) => _walkDiagonal,
            (MovementGait.Run, false) => _runAxis, (MovementGait.Run, true) => _runDiagonal,
            (MovementGait.Sneak, false) => _sneakAxis, (MovementGait.Sneak, true) => _sneakDiagonal,
            _ => throw new ArgumentOutOfRangeException(nameof(gait)),
        };
    }

    /// <summary>ARC-UI-039: the rate a walk or run ART plays at while stepping: this timing's Speed and body bonus (research L6), which
    /// the step durations use too. A dwarf or halfling body plays faster than its ART header says.</summary>
    public int ArtRate(MovementGait gait) => FramesPerSecond(gait, Speed, RateBonus);

    public static string Provenance(MovementGait gait) => gait switch { MovementGait.Run => RunProvenance, MovementGait.Sneak => SneakProvenance, _ => WalkProvenance };

    /// <summary>ARC-WORLD-5458 (0x42EE90, ledger WP1, WP3): the wait between two frames of a walk at <paramref name="fps"/>, doubled for a shrunk critter after the limits.</summary>
    [OriginalFunction(0x42EE90, OriginalFunctionScope.Partial)]
    public static int FramePause(int fps, bool shrunk) => FrameMilliseconds(fps) * (shrunk ? 2 : 1);

    /// <summary>Frames per second of a human (not dwarf or halfling) walking or running at a Speed: below 8 from the
    /// low value, 8 the middle value (the original, ledger LA1), above 8 Speed/30 of the upper
    /// span, 30 and more the high value (research L6; ARC-RENDER-2539: the stealth walk's values are 10, 4 and 16). ARC-UI-039: <paramref name="rateBonus"/> (4 for a dwarf or halfling
    /// body) is added to the low, middle and high values first.</summary>
    [OriginalFunction(0x437990, OriginalFunctionScope.Partial)]
    public static int FramesPerSecond(MovementGait gait, int speed, int rateBonus = 0)
    {
        var (middle, low, high) = gait switch
        {
            MovementGait.Run => (20 + rateBonus, 8 + rateBonus, 30 + rateBonus),
            MovementGait.Sneak => (10 + rateBonus, 4 + rateBonus, 16 + rateBonus),
            _ => (17 + rateBonus, 6 + rateBonus, 30 + rateBonus),
        };
        if (speed < 8) return low + speed * (middle - low) / 8;
        if (speed == 8) return middle;
        return speed < 30 ? middle + speed * (high - middle) / 30 : high;
    }

    /// <summary>Real milliseconds per frame: 1000 / fps, clamped to 30..800.</summary>
    public static int FrameMilliseconds(int fps) => fps <= 0 ? throw new ArgumentOutOfRangeException(nameof(fps)) : Math.Clamp(1000 / fps, 30, 800);

    private static (StepDuration Axis, StepDuration Diagonal) Durations(GaitStride stride, int frameMs)
    {
        // seconds = frames × ms × |step|² ÷ (1000 × cycle·step)
        var cycleMs = (long)stride.FramesPerCycle * frameMs;
        const long axisSquared = GaitStride.AxisAlong * GaitStride.AxisAlong + GaitStride.AxisAcross * GaitStride.AxisAcross;
        var axisDot = (long)stride.AxisDx * GaitStride.AxisAlong + (long)stride.AxisDy * GaitStride.AxisAcross;
        var axis = StepDuration.Of(cycleMs * axisSquared, 1000L * axisDot);
        var diagonal = StepDuration.Of(cycleMs * GaitStride.DiagonalStep, 1000L * stride.DiagonalPixels);
        return (axis, diagonal);
    }
}
