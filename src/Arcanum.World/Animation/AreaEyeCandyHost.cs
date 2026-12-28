using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>One eye candy a run shows now: its owner, the run's handle, the goal's entry and frames, and the parts the entry places.</summary>
public sealed record ShownOverlay(string Owner, GoalHandle Handle, GoalEyeCandy Eye, EyeCandyParts Parts, GoalType Goal, EyeCandyPlaces Places);

/// <summary>ARC-SCRIPT-1829: what <see cref="AreaEyeCandyHost.PlayScriptSounded"/> or <see cref="AreaEyeCandyHost.PlaySpellSounded"/> did: whether a run started (and its handle), the entry's sound (−1 none) and whether that sound loops until the run ends.</summary>
public readonly record struct ScriptEyeCandyPlay(bool Started, GoalHandle? Run, int Sound, bool Loops);

/// <summary>ARC-MAGIC-5457: a sound an eye candy asks for once, on its owner where it stands now: the owner, the entry (<see cref="EyeCandyEntryRef"/>) and the sound id.</summary>
public readonly record struct EyeCandySound(string Owner, int Entry, int Sound);

/// <summary>ARC-MAGIC-5457: the sound a begun looping (<c>anim_forever</c>) eye candy holds while its run shows it.</summary>
public readonly record struct EyeCandyLoopSound(GoalHandle Run, string Owner, int Entry, int Sound);

/// <summary>
/// ARC-DEV-143 (MIG13 S9b, docs/architecture/goal-table.md §3.5, the S9b read GT83–GT93): the host of the shown map's overlay runs: the eye candy of any object (goals 45–48, 58, 59, 75, 76) and the hover of the objects the floating spell raises (goal 44). An eye
/// candy is a run beside the owner's main run (priority 5, no interrupt, carried): the cast host's EyeCandy components start it through <see cref="Play"/> (the add 0x4CCF70: the goal is chosen by the play flags, the duplicate test, the places in the owner's
/// overlay lists, the queue under the previous run) and take it off through <see cref="Remove"/> (0x4243E0: a level-6 interrupt of the goal-45 runs of the same entry and tag). The run steps on the animation clock inside the frame step (<see cref="IGoalStepHost"/>),
/// so the parts stop with the Esc pause; the frame lives on the goal, and the viewer draws <see cref="Shown"/>. The host answers the overlay ports (<see cref="IAiOverlayWorld"/>) from the ART facts the viewer reads.
/// The live light of a lit entry (Illuminate, ARC-MAGIC-1229) is <see cref="Lights"/>. ARC-MAGIC-5457: the sounds of every list's eye candy are <see cref="TakeSounds"/> (once) and <see cref="LoopSounds"/> (held). <b>Not ready:</b> the tinting of an eye candy, the light's follow of the object's own offsets and its light art number other than the frames the viewer has loaded, the source's bonus and hostility (S9c burns the critters and, since ARC-COMBAT-025, the loose items of the tile, <see cref="AreaFireBurner"/>), the sites that are not an EyeCandy component (struck critters, weapons, scripts, traps) and the draw of the hover's raised body.
/// </summary>
public sealed class AreaEyeCandyHost : IAiOverlayWorld, IGoalStepHost
{
    /// <summary>The places of an owner's overlay lists (0x4CCF70): 7 foreground, 7 background, 4 underlay.</summary>
    public const int ForegroundPlaces = 7, BackgroundPlaces = 7, UnderlayPlaces = 4;

    private readonly GameSessionOwner _session;
    private readonly Func<int, SpellEyeCandyEntry?> _entry;
    private readonly Func<uint, EyeCandyParts, EyeCandyFacts?> _facts;
    private readonly Func<int, int, int> _random;
    private readonly AreaFireBurner? _fire;
    // ARC-MAGIC-1229: the overlay light slots of an owner that hold a saved light (bit i for slot i; ARC-MAGIC-1280: negative while the viewer does not know them yet, a loaded session before its cast host is built), and the slot each shown light run took.
    private readonly Func<string, int> _savedLightSlots;
    private readonly Dictionary<GoalHandle, (string Owner, int Slot)> _lightSlots = [];
    private readonly Dictionary<string, int> _hover = new(StringComparer.Ordinal);
    private readonly AreaEyeCandyPlaces _places;
    private readonly StartPorts _startPorts = new();
    // The handle of the last eye-candy run started, host-wide like the original's global 0x601700 (GT70): a stack flag queues under it whatever its owner.
    private GoalHandle? _last;
    // ARC-DEV-352: the run being stepped, and the overlay runs whose spell run was freed (their callbacks are not given to the run that takes the slot next).
    private GoalHandle? _stepping;
    private readonly HashSet<GoalHandle> _stale = [];

    /// <param name="entry">The eye-candy entry by <see cref="EyeCandyEntryRef"/> (the list and the index in it), or null.</param>
    /// <param name="facts">The ART facts of an entry's art and parts (the header reads), or null when the art does not read.</param>
    /// <param name="random">A number in the inclusive range (0x4CEF00).</param>
    /// <param name="fire">The burn of the fire-damage eye candy 75/76 (GT94), or null when nothing burns (the damage is counted only).</param>
    /// <param name="savedLightSlots">ARC-MAGIC-1229: the overlay light slots of an owner that already hold a light of its own record (bit i for slot i), or null for none.</param>
    public AreaEyeCandyHost(GameSessionOwner session, Func<int, SpellEyeCandyEntry?> entry, Func<uint, EyeCandyParts, EyeCandyFacts?> facts, Func<int, int, int>? random = null,
        AreaFireBurner? fire = null, Func<string, int>? savedLightSlots = null)
    {
        _fire = fire;
        _savedLightSlots = savedLightSlots ?? (_ => 0);
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _places = new(HoldsPlaces, handle => _session.QueryGoals().TryGet(handle, out var run) && !run.Done);
        _entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _facts = facts ?? throw new ArgumentNullException(nameof(facts));
        _random = random ?? ((low, high) => Random.Shared.Next(low, high + 1));
    }

    public GameSessionOwner Session => _session;

    /// <summary>The overlay runs this host stepped.</summary>
    public int Steps { get; private set; }

    /// <summary>The runs the table refused to start (a full table, or a start that found the table held by a pass in progress: the add is dropped).</summary>
    public int Refused { get; private set; }

    /// <summary>The adds the host refused before a run (a duplicate, a full list, no part to animate).</summary>
    public int Skipped { get; private set; }

    /// <summary>The fire damages of goals 75/76 reached (<see cref="AreaFireBurner"/> does the damage).</summary>
    public long FireDamages { get; private set; }

    /// <summary>The callbacks of goals 47/48 (phase 3) and 58/59 (phase 4) reached, as (tag, phase), in order; ARC-DEV-352: the viewer takes them and calls the spell run back (<see cref="SessionSpellCaster.EyeCandyCallback"/>).</summary>
    public List<(int Tag, int Phase)> Callbacks { get; } = [];

    /// <summary>The pixel offset y the hover has applied to an object (0 when none), as the original's stored object offset: a run ended from outside leaves it.</summary>
    public int HoverOffset(string owner) => _hover.GetValueOrDefault(owner);

    /// <summary>The eye candies that show their parts now (the run has begun), with the parts their entries place.</summary>
    public IEnumerable<ShownOverlay> Shown()
    {
        foreach (var run in _session.QueryGoals().Runs)
        {
            var top = run.Top;
            if (run.Done || !AiExecutorRules.IsEyeCandyGoal(top.Goal) || top.EyeCandy is not { } eye || (top.Flags & GoalFrameFlags.Begun) == 0) continue;
            if (PartsOf(eye.Entry) is not { } parts) continue;
            yield return new(run.Owner, run.Handle, eye, parts, top.Goal, PlacesOf(run, eye.Entry));
        }
        foreach (var cast in Casts()) yield return cast;
    }

    /// <summary>
    /// The cast eye candies the casting goals of the hero, NPCs, companions and created critters show on their casters now. The goal's own frame holds the entry from the play's start on, so it is shown
    /// exactly while the goal is in the table (its end, an interrupt, a death, the map's close) and again after a load; the frames follow from the goal's node and the wait left to its next step.
    /// </summary>
    private IEnumerable<ShownOverlay> Casts()
    {
        foreach (var run in _session.QueryGoals().Runs)
        {
            var top = run.Top;
            if (run.Done || !HoldsCast(top) || top.EyeCandy is not { } eye || PartsOf(eye.Entry) is not { } parts) continue;
            var missile = _entry(eye.Entry - SpellEyeCandyRules.Cast + SpellEyeCandyRules.Projectile) is { Art: not null };
            var left = (run.DueMs - _session.QueryFrameClocks().AnimationMs) / GameSessionOwner.GoalStepClockRate;
            var (frame, background) = _facts(eye.Art, parts) is { } facts ? CastEyeCandyAnimation.FramesAt(facts, missile, released: top.Node > 2, left) : default;
            yield return new(run.Owner, run.Handle, eye with { Frame = frame, BackgroundFrame = background }, parts, top.Goal, PlacesOf(run, eye.Entry));
        }
    }

    private EyeCandyPlaces PlacesOf(GoalRun run, int entry)
    {
        if (_places.Of(run.Handle, entry) is { } held) return held;
        PlaceShown();
        return _places.Of(run.Handle, entry)!.Value;
    }

    // Every shown eye candy without places takes them now, in the order of the goal table: a cast one that started since the last look, and all of them after a load.
    private void PlaceShown()
    {
        foreach (var run in _session.QueryGoals().Runs)
            if (HeldEntry(run) is { } entry && PartsOf(entry) is { } parts && _places.Of(run.Handle, entry) is null) _places.Take(run.Handle, run.Owner, entry, parts);
    }

    // The entry whose places a run holds: an eye candy goal's from its first begin on (between two rounds of a loop too), a casting goal's while it is shown.
    private static int? HeldEntry(GoalRun run) =>
        !run.Done && run.Top is { EyeCandy: { } eye } top && (HoldsCast(top) || AiExecutorRules.IsEyeCandyGoal(top.Goal) && (top.Flags & (GoalFrameFlags.Begun | GoalFrameFlags.OverlaysFound)) != 0) ? eye.Entry : null;

    private bool HoldsPlaces(GoalHandle handle, int entry) => _session.QueryGoals().TryGet(handle, out var run) && HeldEntry(run) == entry;

    private static bool HoldsCast(GoalFrame frame) => frame is { Goal: GoalType.AttemptSpell, EyeCandy: not null, Node: > 1 };

    /// <summary>Whether a casting goal of the session shows an eye candy: a loaded one does before anything asked for the overlay host.</summary>
    public static bool ShowsCast(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var run in session.QueryGoals().Runs) if (!run.Done && HoldsCast(run.Top)) return true;
        return false;
    }

    /// <summary>
    /// ARC-MAGIC-1229 (IW2–IW4): the live lights the shown eye candies keep on their owners: one per begun, not ended run whose entry has a light art, in the first free of the owner's four overlay
    /// slots (the slots of its own record and of the lights shown before it are taken); a run that has ended or was interrupted at level 6 has none (the end node writes the slot back as no light). The
    /// slot a run took stays while it runs. An owner out of free slots (a light a record lost its place to) shows none for that run.
    /// </summary>
    public IEnumerable<EyeCandyLight> Lights()
    {
        var shown = new List<EyeCandyLight>();
        foreach (var overlay in Shown())
        {
            if (_entry(overlay.Eye.Entry) is not { Light: { } number } entry) continue;
            // The slot was taken by the add (ReserveLight); a run that has none (its entry changed under a queue) takes the first free one now.
            if (!_lightSlots.ContainsKey(overlay.Handle) && !ReserveLight(overlay.Handle, overlay.Owner)) continue;
            shown.Add(new(overlay.Owner, overlay.Handle, _lightSlots[overlay.Handle].Slot, number, entry.LightColor));
        }
        return shown;
    }

    /// <summary>
    /// ARC-MAGIC-1280 (saved-runs.md, the overlay runs): adopts the overlay runs a load restored. The host of a loaded session starts with a table that already holds eye candy runs; each lit one takes its first free overlay slot of its owner
    /// again, in the table's slot order (the add did it in the live game: <see cref="Play"/>), so the four-slot rule of the add holds from the first frame after the load and a lit add on an owner whose four slots are taken refuses, instead of
    /// waiting for the first <see cref="Lights"/> to count them. A run that finds no free slot (the owner's record holds more lights than a save made with it) shows no light, as <see cref="Lights"/> says. Returns how many runs took a slot.
    /// </summary>
    public int AdoptRestored()
    {
        var adopted = 0;
        foreach (var run in _session.QueryGoals().Runs.Where(r => !r.Done && AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal)).OrderBy(r => r.Handle.Slot))
            if (run.Frames.Any(f => f.EyeCandy is { } eye && _entry(eye.Entry) is { Light: not null }) && !_lightSlots.ContainsKey(run.Handle) && ReserveLight(run.Handle, run.Owner)) adopted++;
        return adopted;
    }

    /// <summary>Whether the owner has a free overlay light slot for a lit entry: its record's lights and the slots the live lit runs hold (begun or still waiting) count (the add looks for the first slot whose art is −1, IW2).</summary>
    public bool LightSlotFree(string owner) => UsedSlots(owner) is not { } used || AreaEyeCandyLights.FirstFree(used) >= 0;

    // The add's slot (0x4CCF70): the first free of the owner's, held for the run from its add until it is gone (the stack flag's queued frame shares the run it was put under).
    private bool ReserveLight(GoalHandle handle, string owner)
    {
        if (_lightSlots.ContainsKey(handle)) return true;
        // ARC-MAGIC-1280: a run of a loaded session waits (no light yet) until the owner's own slots are known: claiming one earlier could share a slot with a light of the record.
        if (UsedSlots(owner) is not { } used) return false;
        var slot = AreaEyeCandyLights.FirstFree(used);
        if (slot < 0) return false;
        _lightSlots[handle] = (owner, slot);
        return true;
    }

    // The slots an owner's record and the live lit runs (begun or not) hold; the slots of runs that are gone are given back here.
    private int? UsedSlots(string owner)
    {
        foreach (var gone in _lightSlots.Keys.Where(h => !_session.QueryGoals().TryGet(h, out var run) || run.Done).ToArray()) _lightSlots.Remove(gone);
        var saved = _savedLightSlots(owner);
        if (saved < 0) return null;
        return saved | AreaEyeCandyLights.Mask(_lightSlots.Values.Where(v => v.Owner == owner).Select(v => v.Slot));
    }

    /// <summary>The overlay runs of an owner (eye candy and hover).</summary>
    public IEnumerable<GoalRun> RunsOf(string owner) => _session.QueryGoals().RunsOf(owner).Where(r => !r.Done && AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal));

    private EyeCandyParts? PartsOf(int index) =>
        _entry(index) is { } e ? new((e.Flags & SpellEyeCandyFlags.Foreground) != 0, (e.Flags & SpellEyeCandyFlags.Background) != 0, (e.Flags & SpellEyeCandyFlags.Underlay) != 0) : null;

    // ---- the add and the remove ----

    /// <summary>ARC-DEV-352 (EC9, EC11): whether the entry of <paramref name="entryIndex"/> plays as a goal of its own: it has art and animates with a foreground or underlay part (0x4CD49D). The cast host asks it to know
    /// whether a callback-flagged add waits for its animation or calls back at once; a play this answers true for that <see cref="Play"/> then refuses (no free place, a duplicate, a full table) is the viewer's to call back at once.</summary>
    public bool Plays(int entryIndex) =>
        _entry(entryIndex) is { Art: { } art } entry && PartsOf(entryIndex) is { } parts && SpellEyeCandyRules.Plays((entry.Flags & SpellEyeCandyFlags.Animates) != 0, parts)
        // An art whose header does not read gives the goal no frames: it ends at its begin and would never call back (a project guard: the viewer cannot show it either).
        && _facts(art, parts) is { Frames: > 0 };

    /// <summary>
    /// The add 0x4CCF70 for an entry that animates with a foreground or underlay part: refused when the owner has no free place in a list the parts go to, or (play flag 0x80) when a goal-45 run of the owner has the same art and tag; started through the
    /// no-interrupt starter, or (play flag 0x2) inserted under the previous eye candy run so that it plays after it. <paramref name="limit"/> is the request's limit (−1: none, the default of 0x4CCD20): see the foreground count below.
    /// Returns whether a run holds the eye candy now.
    /// </summary>
    public bool Play(string owner, int entryIndex, uint play, int tag, string? source = null, int limit = -1, int artModifier = 0)
    {
        if (_entry(entryIndex) is not { } entry || PartsOf(entryIndex) is not { } parts) return false;
        // ARC-MAGIC-5457 (ES2): an entry without art only sounds, at once and before the add's list tests.
        if (entry.Art is not { } art) { Sound(owner, entryIndex, entry.Sound); return false; }
        if (!PlacesFree(owner, parts)) { Skipped++; return false; }
        // ARC-RENDER-1794 (0x4CCF70, the request's limit word +0x20; the damage effect 0x433020 asks 3): with a limit above 0 an entry with a foreground part is refused once more than that many eye candies with the same art
        // number (0x502710) already stand in the owner's foreground list: the loop counts them and gives up at the first that goes past the limit, so a fourth one still plays and a fifth does not.
        if (limit > 0 && parts.Foreground && SameArtForeground(owner, art) > limit) { Skipped++; return false; }
        // ARC-MAGIC-1229 (IW2): a lit entry needs a free overlay light slot on the owner; with all four in use the add refuses like a full part list, so no run is built and nothing plays.
        if (entry.Light is not null && !LightSlotFree(owner)) { Skipped++; return false; }
        if ((play & AiExecutorRules.PlayCheckAlready) != 0
            && _session.QueryGoals().RunsOf(owner).Any(r => !r.Done && r.Bottom.Goal == GoalType.EyeCandy && r.Top.EyeCandy is { } e && e.Tag == tag && e.Art == EyeCandyArt.TurnTo(art, artModifier))) { Skipped++; return false; }
        // ARC-MAGIC-5457 (ES2): an entry that starts no run sounds at once after the add's tests; a run's sound waits for its begin (EyeCandyBegun).
        if (!SpellEyeCandyRules.Plays((entry.Flags & SpellEyeCandyFlags.Animates) != 0, parts)) { Sound(owner, entryIndex, entry.Sound); return false; }
        // ARC-SCRIPT-1829 (0x44C7A0): a script's play hands the add the object's art rotation (the art modifier 0x502880); the add turns the entry's art to it (0x502930) before it builds the frame.
        var frame = AiExecutorRules.EyeCandyFrame(play, EyeCandyArt.TurnTo(art, artModifier), entryIndex, tag, (entry.Flags & SpellEyeCandyFlags.Forever) != 0, source);
        // Play flag 0x2: the frame goes under the previous eye-candy run (0x44DBE0, the bottom insert), which then plays it after its own.
        if ((play & AiExecutorRules.PlayStack) != 0 && _last is { } previous && _session.QueryGoals().TryGet(previous, out var held) && !held.Done && AiExecutorRules.IsEyeCandyGoal(held.Bottom.Goal)
            && held.Frames.Length < GoalRun.MaxFrames && _session.ReplaceGoalFrames(previous, held.Frames.Insert(0, frame)) == SessionGoalFailure.None)
        {
            if (entry.Light is not null) ReserveLight(previous, owner);
            PlaceShown();
            _places.Queue(previous, owner, entryIndex, parts);
            return true;
        }
        var result = _session.StartGoal(new GoalStartRequest(owner, GoalStarters.NoInterrupt, frame), _startPorts);
        if (!result.Started) { Refused++; return false; }
        _last = result.Handle;
        // ARC-MAGIC-5821 (DZ2): play flag 0x4 queues goal 32 under the eye candy (0x44D9B0): it runs once the eye candy finished by itself, never when the run is interrupted or killed.
        if ((play & AiExecutorRules.PlayDestroy) != 0 && result.Handle is { } destroying)
            _session.ReplaceGoalFrames(destroying, [new GoalFrame(GoalType.DestroyObject), frame]);
        if (entry.Light is not null && result.Handle is { } started) ReserveLight(started, owner);
        return true;
    }

    /// <summary>
    /// ARC-SCRIPT-1592 (WE4, WE5): the script action's play (0x44C7A0): entry <paramref name="number"/> of the script eye-candy list on the owner, as the add 0x4CCF70 with the play flags 0 (no stack, no duplicate test, the tag −1, no limit) and an
    /// animating run (the +0x1C word 1). Refused (false) for a number past the list or outside the entry range, an entry that plays no run (a static entry installs nothing: with +0x1C set the add writes no overlay and no light, GT70), a part-less entry,
    /// one without art, no free place on the owner, or a full table. ARC-SCRIPT-1829: <paramref name="artModifier"/> is the object's art rotation the entry's art is turned to (the art modifier, ledger WE4).
    /// </summary>
    [OriginalFunction(0x44C7A0, OriginalFunctionScope.Partial)]
    public bool PlayScript(string owner, int number, int artModifier = 0) =>
        EyeCandyEntryRef.Make(EyeCandyList.Script, number) is { } entry && Play(owner, entry, 0, -1, artModifier: artModifier);

    /// <summary>
    /// ARC-SCRIPT-1829: a script's play as <see cref="PlayScript"/> and what the original's add does with the entry's sound (ledger WE4, WE14): an entry that starts a run sounds at the run's begin (looping, <see cref="ScriptEyeCandyPlay.Loops"/>,
    /// for an <c>anim_forever</c> entry, held until the run ends); an entry that starts none (a static or part-less entry) sounds once at once. A number past the list, an entry without art, or (ARC-SCRIPT-3901) any entry
    /// the owner has no free place or light slot for (the add returns before the sound) sounds nothing here.
    /// </summary>
    public ScriptEyeCandyPlay PlayScriptSounded(string owner, int number, int artModifier = 0) => PlaySounded(owner, EyeCandyEntryRef.Make(EyeCandyList.Script, number), artModifier);

    /// <summary>
    /// ARC-SCRIPT-3901 (ledger WE11, WE14): play spell eye candy (104, 0x456E60): the entry <see cref="SpellEntryOf"/> of the spell eye-candy table on the owner, as the release's add with no run (tag −1), play flags 0, no limit
    /// and, unlike the script list's play, no art modifier (the art is not turned to the object's facing). The sound is as <see cref="PlayScriptSounded"/>'s. A negative entry number is refused (the original compares the table
    /// bound signed and reads before its table: a technical bug).
    /// </summary>
    [OriginalFunction(0x456E60, OriginalFunctionScope.Partial)]
    public ScriptEyeCandyPlay PlaySpellSounded(string owner, int number) => PlaySounded(owner, EyeCandyEntryRef.Make(EyeCandyList.Spell, SpellEntryOf(number)), 0);

    /// <summary>
    /// ARC-RENDER-4881 (the spot mark, ledger TT4): the spotted eye candy of a trapped carrier: entry <paramref name="entry"/> of the trap list (<see cref="Arcanum.Simulation.Traps.TrapRules.SpottedEyeCandyEntry"/>) on the carrier, with the play
    /// flags 0, no duration and no art modifier (the art is not turned); the sound is as <see cref="PlayScriptSounded"/>'s. It stays until the trap is removed (the removal stops the same entry).
    /// </summary>
    public ScriptEyeCandyPlay PlayTrapSounded(string owner, int entry)
    {
        var reference = EyeCandyEntryRef.Make(EyeCandyList.Trap, entry);
        // ARC-RENDER-4885: the mark a save restored (or an earlier spot) still plays on the carrier: not played twice.
        if (reference is { } index && _session.QueryGoals().RunsOf(owner).Any(r => !r.Done && r.Bottom.Goal == GoalType.EyeCandy && r.Top.EyeCandy is { } e && e.Entry == index)) return new(false, null, -1, false);
        return PlaySounded(owner, reference, 0);
    }

    /// <summary>
    /// A native trap run fires (ledger TT8, 0x4BCB70): its entry of the trap list plays once on the triggerer, before the victims are handled: the picture with its sound, or the sound alone (a shot's, 30002, is the bow).
    /// Nothing without a triggerer. The spotted mark on the trapped object then stops, whether or not the trap is spent.
    /// </summary>
    public void PlayTrapFired(SessionTrapFiring firing)
    {
        ArgumentNullException.ThrowIfNull(firing);
        if (firing.Triggerer is { } triggerer) PlayTrapEntry(triggerer, firing.Run.TriggererEyeCandy);
        StopTrap(firing.Trap, firing.Run.SpottedEyeCandy);
    }

    /// <summary>A victim of a native trap run was handled (ledger TT8): the run's victim entry of the trap list plays on it, the triggerer's own beside the entry it plays already.</summary>
    public void PlayTrapVictim(SessionTrapFiring firing, string victim)
    {
        ArgumentNullException.ThrowIfNull(firing);
        ArgumentNullException.ThrowIfNull(victim);
        PlayTrapEntry(victim, firing.Run.VictimEyeCandy);
    }

    // The add 0x4CCF70 as the trap code calls it: play flags 0, no run id, no art modifier.
    private void PlayTrapEntry(string owner, int entry)
    {
        if (EyeCandyEntryRef.Make(EyeCandyList.Trap, entry) is { } index) Play(owner, index, 0, -1);
    }

    /// <summary>ARC-RENDER-4885 (the trap removal stops the spotted entry): the carrier's runs of trap-list entry <paramref name="entry"/> end. Returns how many.</summary>
    public int StopTrap(string owner, int entry) =>
        EyeCandyEntryRef.Make(EyeCandyList.Trap, entry) is { } index ? RemoveRuns(owner, index, -1, anyTag: true, firstOnly: false) : 0;

    /// <summary>The spell-table entry a play spell eye candy number names: number % 10 + number / 10 × 6, signed (a last digit of 6 to 9 runs into the next spell's entries).</summary>
    public static int SpellEntryOf(int number) => number % 10 + number / 10 * SpellEyeCandyTable.PerSpell;

    private ScriptEyeCandyPlay PlaySounded(string owner, int? reference, int artModifier)
    {
        if (reference is not { } index || _entry(index) is not { } entry) return new(false, null, -1, false);
        // The add's list and light checks come before it asks whether the entry animates, so they hold for every entry with art.
        var (skipped, refused) = (Skipped, Refused);
        var started = Play(owner, index, 0, -1, artModifier: artModifier);
        if (Skipped != skipped || Refused != refused) return new(false, null, -1, false);
        var run = started ? _last : null;
        return new(started, run, entry.Sound, started && (entry.Flags & SpellEyeCandyFlags.Forever) != 0);
    }

    /// <summary>The remove 0x4CD940 / 0x4243E0: the owner's runs whose bottom goal is exactly 45 and whose current frame has this entry's art and (unless <paramref name="anyTag"/>) this tag end at level 6. Returns how many. A looping entry played as 47, 58 or 75 (or queued under another run) cannot be removed this way (GT71, GT85).</summary>
    [OriginalFunction(0x4243E0, OriginalFunctionScope.Partial)]
    public int Remove(string owner, int entryIndex, int tag, bool anyTag) => RemoveRuns(owner, entryIndex, tag, anyTag, firstOnly: false);

    /// <summary>The walk over the owner's runs whose bottom goal is exactly 45 (0x44E5F0/0x44E650: no alias, GT6, GT71).</summary>
    [OriginalFunction(0x44E650, OriginalFunctionScope.Partial)]
    private int RemoveRuns(string owner, int entryIndex, int tag, bool anyTag, bool firstOnly)
    {
        var removed = 0;
        foreach (var run in _session.QueryGoals().RunsOf(owner).Where(r => !r.Done && r.Bottom.Goal == GoalType.EyeCandy && r.Top.EyeCandy is { } e && e.Entry == entryIndex && (anyTag || e.Tag == tag)).ToArray())
        {
            if (!_session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel).Succeeded) continue;
            removed++;
            if (firstOnly) break;
        }
        return removed;
    }

    /// <summary>
    /// ARC-SCRIPT-1828 (WE12): the script action's stop (0x44C800 → the remove 0x4CD940 on the script list with the run id −1): entry <paramref name="number"/> of the script eye-candy list off the owner. The walk 0x4243E0 makes ends the first
    /// matching goal-45 run only (the run whose current frame has the entry's art and the tag −1 the script's play gave it) and returns, so a number played twice on one object needs two stops. Returns how many ended (0 or 1); a number outside the list or
    /// the entry range, an entry that plays no run (a static one: the original's layer-list branch 0x4CD9C0 is not modelled, no installed entry is static) and an owner without such a run end nothing, as the original's warnings do.
    /// </summary>
    [OriginalFunction(0x44C800, OriginalFunctionScope.Partial)]
    public int StopScript(string owner, int number) =>
        EyeCandyEntryRef.Make(EyeCandyList.Script, number) is { } entry ? RemoveRuns(owner, entry, -1, anyTag: false, firstOnly: true) : 0;

    /// <summary>Every eye-candy run with this tag ends at level 6 (the cast host freed the spell run the eye candy belongs to). Returns how many.</summary>
    public int EndTagged(int tag)
    {
        var ended = 0;
        foreach (var run in _session.QueryGoals().Runs.Where(r => !r.Done && AiExecutorRules.IsEyeCandyGoal(r.Bottom.Goal) && r.Frames.Any(f => f.EyeCandy?.Tag == tag)).ToArray())
        {
            if (_session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel).Succeeded) ended++;
        }
        return ended;
    }

    /// <summary>The AGoal component for goal 44 (0x4514E0): the hover starts through the no-interrupt starter unless the owner hovers already (a second hover would stack the bob).</summary>
    public bool StartHover(string owner)
    {
        if (_session.QueryGoals().RunsOf(owner).Any(r => !r.Done && r.Bottom.Goal == GoalType.Floating)) return false;
        var result = _session.StartGoal(new GoalStartRequest(owner, GoalStarters.NoInterrupt, AiExecutorRules.HoverFrame()), _startPorts);
        if (!result.Started) Refused++;
        return result.Started;
    }

    /// <summary>The AGoalTerminate component for goal 44 (0x4516D0 → 0x44E4D0): the owner's hover runs end at level 6 and leave the object raised (no end node runs).</summary>
    public int EndHover(string owner)
    {
        var ended = 0;
        foreach (var run in _session.QueryGoals().RunsOf(owner).Where(r => !r.Done && r.Bottom.Goal == GoalType.Floating).ToArray())
        {
            if (_session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel).Succeeded) ended++;
        }
        return ended;
    }

    /// <summary>
    /// ARC-MAGIC-5467 (ledger ES10): the hero leaves the map under the same session. The session ends the runs of everything left behind and starts the travellers' again; here only what belongs to the map goes: the one-shot sounds nobody
    /// took (the map's close stops every voice) and the hovers' offsets (the move across maps sets both offsets of every traveller to 0).
    /// </summary>
    public void LeaveMap()
    {
        _sounds.Clear();
        _soundCycles.Clear();
        _hover.Clear();
        Destroys.Clear();
        _last = null;
    }

    /// <summary>The overlay runs are given up (a quick load, a replaced session): they end at level 6 and the hovering objects keep their offsets.</summary>
    public void LoseAll()
    {
        // ARC-MAGIC-5457: a one-shot nobody took yet belongs to the scene that ends (the map's close stops every voice, 0x41B060).
        _sounds.Clear();
        _soundCycles.Clear();
        Destroys.Clear();
        try
        {
            foreach (var run in _session.QueryGoals().Runs.Where(r => !r.Done && AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal)).ToArray())
                _session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);
        }
        catch (ObjectDisposedException) { /* a replaced session: nothing of it is left to end */ }
        _last = null;
    }

    /// <summary>Whether the owner has a free place in every list the parts go to: the shown eye candies of the owner count 7 foreground, 7 background and 4 underlay at most (0x4CCF70).</summary>
    public bool PlacesFree(string owner, EyeCandyParts parts) => PlacesFree(owner, parts, null);

    /// <summary>
    /// Whether the add takes the cast entry of <paramref name="spell"/> on its caster, as <see cref="Play"/> tests its own: a free place in every list its parts go to and, for a lit entry, a free light slot. The caster's own casting goal does not
    /// count: the original tests before it places, while the goal here may show the entry already (its sound's notice, a loaded play) or still show the one before it (a queued cast).
    /// </summary>
    public bool CastFits(string caster, int spell)
    {
        var index = SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.Cast);
        if (_entry(index) is not { } entry || PartsOf(index) is not { } parts) return true;
        GoalHandle? own = null;
        foreach (var run in _session.QueryGoals().RunsOf(caster)) if (!run.Done && HoldsCast(run.Top)) own = run.Handle;
        return PlacesFree(caster, parts, own?.Slot) && (entry.Light is null || own is { } casting && _lightSlots.ContainsKey(casting) || LightSlotFree(caster));
    }

    // The owner's shown runs in the foreground list whose art has the same number as the entry's (the limit's count).
    private int SameArtForeground(string owner, uint art) => Shown().Count(s => s.Owner == owner && s.Parts.Foreground && EyeCandyArt.Number(s.Eye.Art) == EyeCandyArt.Number(art));

    // The run being stepped is left out of the count when it asks for its own places: a queued eye candy begins in the step that popped the one before it, whose parts the table still shows (the finish 0x431A40 freed them first).
    private bool PlacesFree(string owner, EyeCandyParts parts, int? steppingSlot)
    {
        int Count(Func<EyeCandyParts, bool> part) => Shown().Count(s => s.Owner == owner && s.Handle.Slot != steppingSlot && part(s.Parts));
        return (!parts.Foreground || Count(p => p.Foreground) < ForegroundPlaces) && (!parts.Background || Count(p => p.Background) < BackgroundPlaces)
            && (!parts.Underlay || Count(p => p.Underlay) < UnderlayPlaces);
    }

    /// <inheritdoc />
    public SessionGoalStepAnswer StepGoal(GoalRun run, FrameClocks clocks)
    {
        ArgumentNullException.ThrowIfNull(run);
        Steps++;
        _stepping = run.Handle;
        GoalStepperResult stepped;
        try { stepped = GoalStepper.StepOverlay(run, this); }
        finally { _stepping = null; }
        return !_session.QueryGoals().TryGet(run.Handle, out var now) || now.Done ? SessionGoalStepAnswer.End : stepped.Answer;
    }

    // ---- the sounds (ARC-MAGIC-5457, ledger ES rows) ----

    // The one-shots nobody took yet are dropped past this many (a host nobody listens to).
    private const int MaxSounds = 256;
    private readonly List<EyeCandySound> _sounds = [];
    private readonly HashSet<GoalHandle> _soundCycles = [];

    /// <summary>Whether a sound table holds an id (0x41A940), for a reverse run's sound (<see cref="SpellEyeCandyRules.ReverseSound"/>); none does until the viewer sets it.</summary>
    public Func<int, bool> SoundKnown { get; set; } = _ => false;

    private void Sound(string owner, int entry, int sound)
    {
        if (sound < 0) return;
        if (_sounds.Count >= MaxSounds) _sounds.RemoveAt(0);
        _sounds.Add(new(owner, entry, sound));
    }

    // The sound the add gives a run (goal slot 9): a reverse run of the spell list takes the reverse sound, the other lists have none.
    private int RunSound(GoalFrame goal)
    {
        if (goal.EyeCandy is not { } eye || _entry(eye.Entry) is not { } entry) return -1;
        return AiExecutorRules.IsReverseEyeCandy(goal.Goal) && EyeCandyEntryRef.ListOf(eye.Entry) == EyeCandyList.Spell ? SpellEyeCandyRules.ReverseSound(entry.Sound, SoundKnown) : entry.Sound;
    }

    /// <inheritdoc />
    [OriginalFunction(0x431960, OriginalFunctionScope.Partial)]
    public void EyeCandyBegun(string owner, GoalFrame goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        if ((goal.Flags & GoalFrameFlags.NotCounted) == 0) Sound(owner, goal.EyeCandy!.Entry, RunSound(goal));
        else if (_stepping is { } run && RunSound(goal) >= 0) _soundCycles.Add(run);
    }

    /// <summary>The casting goal's own eye candy (goal 27, 0x429F00 → 0x456D20, ES1): the cast entry sounds once at the add on the caster, unless a list its parts go to or the lights are full; an entry without art sounds too. Ask before the animation is shown. Whether it sounded.</summary>
    [OriginalFunction(0x456D20, OriginalFunctionScope.Partial)]
    public bool CastSound(string caster, int spell)
    {
        var index = SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.Cast);
        if (_entry(index) is not { Sound: >= 0 } entry) return false;
        if (entry.Art is not null && !CastFits(caster, spell)) return false;
        Sound(caster, index, entry.Sound);
        return true;
    }

    /// <summary>The one-shot sounds asked for since the last call, in order. They are not tied to their runs: none is cut by a run's end.</summary>
    public IReadOnlyList<EyeCandySound> TakeSounds()
    {
        if (_sounds.Count == 0) return [];
        EyeCandySound[] taken = [.. _sounds];
        _sounds.Clear();
        return taken;
    }

    /// <summary>The sounds the looping eye candies hold now: each is started when it is first seen here (a loaded or carried run's too, 0x431550) and stopped once it is no longer (the end node 0x431B20).</summary>
    public IEnumerable<EyeCandyLoopSound> LoopSounds()
    {
        foreach (var run in _session.QueryGoals().Runs)
        {
            var top = run.Top;
            if (run.Done || !AiExecutorRules.IsEyeCandyGoal(top.Goal) || (top.Flags & (GoalFrameFlags.Begun | GoalFrameFlags.NotCounted)) != (GoalFrameFlags.Begun | GoalFrameFlags.NotCounted)) continue;
            if (RunSound(top) is >= 0 and var sound) yield return new(run.Handle, run.Owner, top.EyeCandy!.Entry, sound);
        }
    }

    /// <summary>The looping runs that began a new cycle since the last call: their sounds' sources move to their owners now (0x4319F0).</summary>
    public IReadOnlyCollection<GoalHandle> TakeSoundCycles()
    {
        if (_soundCycles.Count == 0) return [];
        GoalHandle[] taken = [.. _soundCycles];
        _soundCycles.Clear();
        return taken;
    }

    // ---- the overlay ports ----

    public EyeCandyFacts? EyeCandyFactsOf(string owner, GoalFrame goal) =>
        goal.EyeCandy is { } eye && PartsOf(eye.Entry) is { } parts ? _facts(eye.Art, parts) : null;

    // The first begin (0x4CDC50 → 0x4CD7A0): the first free place in each list, or what a queued eye candy got at its add; the run itself is not shown yet, so it does not count.
    public bool EyeCandyPlace(string owner, GoalFrame goal)
    {
        if (goal.EyeCandy is not { } eye || PartsOf(eye.Entry) is not { } parts || !PlacesFree(owner, parts, _session.QueryGoals().SteppingSlot)) return false;
        if (_stepping is not { } run) return true;
        // A cast that started before this begin has its places already in the original.
        PlaceShown();
        _places.Take(run, owner, eye.Entry, parts);
        return true;
    }

    public int EyeCandyRandom(int low, int high) => _random(low, high);

    // The burn of 75/76 (0x42A720): 1 normal damage to the critters on the owner's own tile, the owner itself included when it is one.
    public int? FireRound() => _fire?.Round;

    public int Burn(string owner, bool normal, bool doubled)
    {
        FireDamages++;
        return _fire is null ? 0 : _fire.Burn(_fire.TileOf(owner), normal, doubled, owner);
    }

    public void EyeCandyCallback(string owner, int tag, int phase)
    {
        if (tag < 0) return;
        // ARC-DEV-352: an overlay run of a freed spell run calls nobody back (its slot may hold another run now).
        if (_stepping is { } handle && _stale.Contains(handle)) { StaleCallbacks++; return; }
        Callbacks.Add((tag, phase));
    }

    /// <summary>ARC-DEV-352: the callbacks dropped because their spell run had been freed.</summary>
    public int StaleCallbacks { get; private set; }

    /// <summary>ARC-DEV-352: spell run <paramref name="tag"/> was freed: the overlay runs that carry its tag call nobody back any more (a run that takes the slot is not theirs).</summary>
    public void ForgetRun(int tag)
    {
        var runs = _session.QueryGoals().Runs;
        if (_stale.Count > 256) _stale.RemoveWhere(handle => !runs.Any(r => r.Handle == handle && !r.Done));
        foreach (var run in runs)
            if (!run.Done && run.Frames.Any(f => f.EyeCandy is { } eye && eye.Tag == tag)) _stale.Add(run.Handle);
    }

    /// <summary>ARC-DEV-352: whether a callback goal (47, 48, 58, 59) that will call spell run <paramref name="tag"/> back is in the table (not done, not of a freed run).</summary>
    public bool AwaitsCallback(int tag) =>
        _session.QueryGoals().Runs.Any(r => !r.Done && !_stale.Contains(r.Handle)
            && r.Frames.Any(f => f.EyeCandy is { } eye && eye.Tag == tag && f.Goal is GoalType.EyeCandyCallback or GoalType.EyeCandyReverseCallback or GoalType.EyeCandyEndCallback or GoalType.EyeCandyReverseEndCallback));

    /// <summary>ARC-MAGIC-5821: the owners whose goal 32 ran (cast ids, in order). A step holds the session, so the viewer takes them after the pass, once the callbacks are given, and destroys them (<see cref="AreaUseScriptHost.DestroyByGoal"/>).</summary>
    public List<string> Destroys { get; } = [];

    public void DestroyOwner(string owner) => Destroys.Add(owner);

    /// <summary>
    /// ARC-MAGIC-5821 (MG51, owner decision 2026-12-25): the hero is about to leave the map. In Steamwoven every eye candy still playing with goal 32 under it ends now and its owner joins <see cref="Destroys"/>, which the caller takes while the map is
    /// still shown; in the original's mode nothing happens here and the map change ends those runs with nothing destroyed. Returns how many owners joined.
    /// </summary>
    public int FinishDestroysBeforeLeaving()
    {
        if (_session.Rules.Magic.LeavingTheMapLosesTheDestroy) return 0;
        var finished = 0;
        foreach (var run in _session.QueryGoals().Runs.Where(r => !r.Done && r.Bottom.Goal == GoalType.DestroyObject).ToArray())
        {
            if (!_session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel).Succeeded) continue;
            Destroys.Add(run.Owner);
            finished++;
        }
        return finished;
    }

    public void HoverShift(string owner, int deltaY) => _hover[owner] = _hover.GetValueOrDefault(owner) + deltaY;

    // The table's start ports: the add passes no gate (it starts beside the main run, no interrupt), nothing loads, and an eye candy is placed on objects that are not destroyed.
    private sealed class StartPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }
}
