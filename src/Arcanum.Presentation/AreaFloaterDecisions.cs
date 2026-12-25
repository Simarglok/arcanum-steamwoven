using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>One attack's or damage step's floaters before their lines are made: the hit (null: none), who the two ends are and whether the step killed the struck one (the kill 0x45DA20 ran, also when a dying script then stopped it).</summary>
public readonly record struct AreaFloat(CombatFloaterHit? Hit, string Attacker, string Struck, bool Killed = false);

/// <summary>What one frame's drain of the cast host's damage reads and does (ARC-DEV-4749).</summary>
public interface IAreaCasterDamageLive
{
    /// <summary>A cast host exists and belongs to the running session (one left over from another session, a quick load, is not drained against the new one).</summary>
    bool CasterCurrent { get; }
    IReadOnlyList<SessionSpellDamageStep> TakeDamageSteps();
    IReadOnlyList<SessionExperienceAward> TakeExperienceAwards();
    FloaterSide SideOf(string entity);
    void Float(AreaFloat line);
    void LevelFollowers(SessionExperienceAward award);
}

/// <summary>What one frame's script float lines read and do (ARC-DEV-4749).</summary>
public interface IAreaScriptFloatLive
{
    /// <summary>How many script runs faded the screen since the last frame.</summary>
    int TakeFadeClears();
    void ClearBubbles(int fades);
    bool TryTakeTileLine(out AreaBubbleLine line);
    /// <summary>The float lines of the dialog scripts, taken once.</summary>
    IReadOnlyList<AreaBubbleLine> TakeDialogLines();
    /// <summary>Makes the bubble; false when none was made.</summary>
    bool Bubble(AreaBubbleLine line);
    void PlayVoice(AreaBubbleLine line);
}

/// <summary>A float line: the owner's and the listener's entity, the text and the DLG line's voice (−1: none); <paramref name="FromTile"/> for a tile script's.</summary>
public readonly record struct AreaBubbleLine(string Owner, string Text, string? Listener, int Voice, bool FromTile);

/// <summary>ARC-UI-021, ARC-UI-1997: who a floater or a bubble is over, which side colours it and in which order a frame makes them.</summary>
public static class AreaFloaterDecisions
{
    public const string Hero = AiSchedulerRules.Pc;

    /// <summary>A critter's side for its floater colour: the PC, a companion the PC leads, anyone else (asked only for another than the hero).</summary>
    public static FloaterSide SideOf(string entity, Func<string, bool> ledByPc)
    {
        ArgumentNullException.ThrowIfNull(ledByPc);
        return entity == Hero ? FloaterSide.Pc : ledByPc(entity) ? FloaterSide.PcFollower : FloaterSide.Other;
    }

    /// <summary>An attack on a critter: the lines are over whoever took the damage.</summary>
    public static AreaFloat Critter(SessionAttackResult result, string attacker, string target, Func<string, FloaterSide> sideOf)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(sideOf);
        var hit = AreaCombatFloaters.Of(result, sideOf(attacker), sideOf(target));
        return new(hit, attacker, result.Recipient == DamageRecipient.Attacker ? attacker : target, Died(result.Life));
    }

    /// <summary>An attack on an object. ARC-COMBAT-1140: an NPC's arrow on an object is that NPC's attack (its side colours the lines); the hero's otherwise
    /// (<paramref name="attacker"/> null). A critical self-hit's lines are over the attacker.</summary>
    public static AreaFloat Object(SessionObjectAttackResult result, string target, string? attacker, Func<string, FloaterSide> sideOf)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(sideOf);
        var hit = AreaCombatFloaters.Of(result, attacker is null ? FloaterSide.Pc : sideOf(attacker));
        return new(hit, attacker ?? Hero, result.Life is null ? target : attacker ?? Hero, Died(result.Life));
    }

    /// <summary>ARC-COMBAT-1138: damage without an attacker (a spell, a trap, a burn, a script) on an object or a ground item.</summary>
    public static AreaFloat ObjectDamage(string target, CombatFloaterHit hit) => new(hit, Hero, target);

    /// <summary>ARC-DEV-296: a damage step that is no weapon swing or shot, over the victim.</summary>
    public static AreaFloat CasterStep(SessionSpellDamageStep step, Func<string, FloaterSide> sideOf)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(sideOf);
        var victim = step.Victim == SessionSpellCaster.Hero ? Hero : step.Victim;
        var attacker = step.Attacker is null ? victim : step.Attacker == SessionSpellCaster.Hero ? Hero : step.Attacker;
        return new(AreaCombatFloaters.Of(step, sideOf(victim)), attacker, victim, Died(step.Life));
    }

    private static bool Died(LifeOutcome? life) => life?.Events.HasFlag(LifeEvents.Died) == true;

    /// <summary>
    /// Adds one hit's lines to the field in the original's order. ARC-UI-5728 (ledger TB34): the damage step 0x4B4390 makes the struck critter's lines, then the kill drops those still queued below the box, the killing hit's own
    /// too, then the attacker's wear lines are made. False when a line was refused (the field is full).
    /// </summary>
    public static bool AddLines(FloaterField<string> field, AreaFloat line, IReadOnlyList<(string Owner, CombatFloater Floater)> floaters)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(floaters);
        var added = true;
        foreach (var (owner, floater) in floaters)
            if (floater.Over == FloaterOver.Struck) added &= field.Add(owner, floater.Text, floater.Color);
        if (line.Killed) field.DropQueued(line.Struck);
        foreach (var (owner, floater) in floaters)
            if (floater.Over == FloaterOver.Attacker) added &= field.Add(owner, floater.Text, floater.Color);
        return added;
    }

    /// <summary>
    /// ARC-UI-5728 (ledger TB34): whether the object a damage line floats over is destroyed or switched off, so its lines go: a created object the session no longer holds, an item deleted or switched off (<paramref name="itemGone"/>), or one whose map row is gone
    /// (<paramref name="rowGone"/>). Never the hero. Unlike a bubble's (<see cref="OwnerGone"/> with its watch) it asks no change: a hit's lines are made here after the break the hit made, where the original makes them before it.
    /// </summary>
    public static bool LinesGone(string owner, Func<string, bool> createdHeld, Func<string, bool> itemGone, Func<string, bool> rowGone)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(createdHeld);
        ArgumentNullException.ThrowIfNull(itemGone);
        ArgumentNullException.ThrowIfNull(rowGone);
        if (owner == Hero) return false;
        return SessionCreatedObject.KindOf(owner) is not null && !createdHeld(owner) || itemGone(owner) || rowGone(owner);
    }

    /// <summary>The floater lines of one hit at the "text floaters" level, each with its owner.</summary>
    public static IReadOnlyList<(string Owner, CombatFloater Floater)> Lines(AreaFloat line, int level, Func<int, string> text) =>
        line.Hit is null ? [] : [.. CombatFloaters.Of(line.Hit, level, text).Select(f => (f.Over == FloaterOver.Attacker ? line.Attacker : line.Struck, f))];

    /// <summary>ARC-DEV-296 (B42, B39): the steps float first, then the experience awards a spell or a PC-placed trap earned level the followers like a weapon's.</summary>
    public static void DrainCasterDamage(IAreaCasterDamageLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (!live.CasterCurrent) return;
        FloatCasterSteps(live);
        foreach (var award in live.TakeExperienceAwards()) live.LevelFollowers(award);
    }

    /// <summary>ARC-UI-5728 (ledger TB34): floats the damage steps still waiting for the frame's drain and leaves the awards, so that a kill inside the frame drops the queued lines of the steps before it.</summary>
    public static void FloatCasterSteps(IAreaCasterDamageLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (!live.CasterCurrent) return;
        foreach (var step in live.TakeDamageSteps()) live.Float(CasterStep(step, live.SideOf));
    }

    /// <summary>ARC-AI-1638: whether a landed step asks the victim's near-death line. A script's step asked it already in its answer; the hero has none.</summary>
    public static bool AsksNearDeath(SessionSpellDamageStep step, bool casterCurrent)
    {
        ArgumentNullException.ThrowIfNull(step);
        return !step.FromScript && step.Victim != SessionSpellCaster.Hero && casterCurrent;
    }

    /// <summary>The bubble owner a script's object names: the hero's, or the object's entity code; null when the line has none.</summary>
    public static string? OwnerOf(ScrObjectRef? named) => named is not { } object_ ? null : object_.Code == AreaScriptHost.PcCode ? Hero : object_.Code;

    /// <summary>White for anyone, green for a PC.</summary>
    public static BubbleColor ColourOf(string owner) => owner == Hero ? BubbleColor.Green : BubbleColor.White;

    /// <summary>ARC-UI-2034 (TB16): whether the object a bubble floats over has been destroyed or switched off: a created critter the session no longer holds, or a removed
    /// map object. The hero never is; an owner that is no object of the scene is not.</summary>
    public static bool OwnerGone(string owner, Func<string, bool> createdHeld, Func<string, bool> mapRowRemoved)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(createdHeld);
        ArgumentNullException.ThrowIfNull(mapRowRemoved);
        if (owner == Hero) return false;
        return owner.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal) ? !createdHeld(owner) : mapRowRemoved(owner);
    }

    /// <summary>ARC-SCRIPT-050, ARC-UI-1997: a fade empties the bubbles first; then the tile scripts' lines and the dialog scripts' lines become bubbles in that order.
    /// ARC-SCRIPT-3124: a line's voice starts only with its bubble.</summary>
    public static void ScriptFloats(IAreaScriptFloatLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        // ARC-UI-2034 (TB16): the original's fade case clears all before its operands are read; the run's own float lines show after it.
        if (live.TakeFadeClears() is var fades and > 0) live.ClearBubbles(fades);
        while (live.TryTakeTileLine(out var tile))
            if (live.Bubble(tile)) live.PlayVoice(tile);
        foreach (var line in live.TakeDialogLines())
            if (live.Bubble(line)) live.PlayVoice(line);
    }
}
