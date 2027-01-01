// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>What the AI host tells the viewer: an NPC's attack swing (its pose), the hit's result, a step, a sound, (ARC-WORLD-099)
/// the fidget an NPC starts after a done run (0x4B4320; its animation is not drawn: NPC ART is not read yet), (ARC-WORLD-102) a
/// cast's play, its release and its goal's end, (ARC-WORLD-105) a missile launched at the play's action frame, (ARC-WORLD-109) a
/// skill attempt at its action frame, (ARC-WORLD-113) a throw at its action frame, (ARC-WORLD-108) an item use's magic branch and (ARC-DEV-206, GR12)
/// the cell an NPC the host moved was placed on (<see cref="AreaAiNotice.Cell"/>), for the tile's script, (ARC-MAGIC-5760) the cast eye candy that plays beside a casting animation.</summary>
public enum AreaAiNoticeKind { Swing, Hit, Step, Sound, Fidget, FidgetSound, Cast, Release, CastEnd, Missile, Skill, Throw, ItemUse, Entered, PickUp, Rewield, PickUpDeclined, HeroAttacksBack, AmmunitionRefused, CastOverlay }

/// <summary>ARC-WORLD-092: one notice for the viewer (the attack pose, the hit's sounds and status line, the redraw).</summary>
public sealed record AreaAiNotice(AreaAiNoticeKind Kind, string Npc, string? Target)
{
    /// <summary>ARC-DEV-206 (GR12, <see cref="AreaAiNoticeKind.Entered"/>): the world cell the NPC was placed on.</summary>
    public CellCoord? Cell { get; init; }
    /// <summary>ARC-INPUT-2563 (<see cref="AreaAiNoticeKind.Entered"/>): the Alt pull moved the NPC's dead body, or a push moved the NPC; its tile script runs although it is dead (0x444270 tests the type only).</summary>
    public bool Body { get; init; }
    /// <summary>ARC-AI-1655 (<see cref="AreaAiNoticeKind.PickUp"/>, <see cref="AreaAiNoticeKind.PickUpDeclined"/>; ARC-MAGIC-1684, <see cref="AreaAiNoticeKind.Rewield"/>): the lines the item's get or insert-item script (or the scripts of the items a re-wield moved) printed, for the message window.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
    /// <summary>ARC-MAGIC-1830 (<see cref="AreaAiNoticeKind.Rewield"/>): the eye candy requests of the scripts of the items a re-wield moved, in order, for the viewer to play.</summary>
    public IReadOnlyList<Arcanum.Scripting.Scr.ScrEyeCandy> EyeCandies { get; init; } = [];
    public SessionAttackResult? Result { get; init; }
    /// <summary>ARC-UI-5858 (<see cref="AreaAiNoticeKind.Hit"/>, audio study SN41): the weapon the hit was made with, read before the strike (a critical may drop or break it), for its result sound; null for bare hands or a natural attack.</summary>
    public AreaStrikeWeapon? StrikeWeapon { get; init; }
    public int Sound { get; init; }
    public AiAttackSwing Swing { get; init; }
    /// <summary>ARC-RENDER-1126 (0x432700): the attacker's roll of 1..4 for its attacking bark came up 1 (<see cref="AreaAiNoticeKind.Swing"/>); the roll is the original's, made at the swing's start whatever plays it.</summary>
    public bool AttackBark { get; init; }
    /// <summary>ARC-RENDER-038: the attack animation the swing started (<see cref="AreaAiNoticeKind.Swing"/>).</summary>
    public AreaAiAttackPlay? Play { get; init; }
    /// <summary>ARC-WORLD-102: the cast's spell and magic run, its play's timing (<see cref="AreaAiNoticeKind.Cast"/>; none plays: the
    /// release came at once), whether the release began the run (<see cref="AreaAiNoticeKind.Release"/>) and the goal end's free
    /// (<see cref="AreaAiNoticeKind.CastEnd"/>); ARC-WORLD-105: the launched missile's spell and run, its target object in
    /// <see cref="Target"/> (<see cref="AreaAiNoticeKind.Missile"/>).</summary>
    public int Spell { get; init; } = -1;
    public int Run { get; init; } = -1;
    public AiCastSwing CastSwing { get; init; }
    /// <summary>ARC-MAGIC-5457 (<see cref="AreaAiNoticeKind.Cast"/>, ledger ES1): the target re-check passed, so the cast eye candy was added and its sound plays, whether or not it times the goal.</summary>
    public bool CastSounds { get; init; }
    public bool Released { get; init; }
    public SessionSpellRunResult? SpellRun { get; init; }
    /// <summary>ARC-WORLD-105: the cast host that launched the missile (its arrival and loss go through it).</summary>
    public SessionSpellCaster? Caster { get; init; }
    /// <summary>ARC-WORLD-109: the attempted skill (<see cref="AreaAiNoticeKind.Skill"/>) and, for a heal that reached the session, its
    /// result.</summary>
    public int Skill { get; init; } = -1;
    public SessionHealResult? Heal { get; init; }
    /// <summary>ARC-DEV-246: what an NPC's pick pocket did (<see cref="AreaAiNoticeKind.Skill"/> with the pick pocket skill).</summary>
    public SessionNpcPickPocketResult? PickPocket { get; init; }
    /// <summary>ARC-AI-1854: the session's plain roll of a skill with no handler of its own (the goal-33 attempt's remaining cases).</summary>
    public SessionNpcSkillRoll? PlainRoll { get; init; }
    /// <summary>ARC-AI-2622: the session's answer of an NPC's repair of an item (<see cref="GameSessionOwner.RepairByNpc"/>); null when the host did not ask it (no sheet or no repairable item).</summary>
    public SessionNpcRepairResult? Repair { get; init; }
    /// <summary>ARC-COMBAT-1776 (<see cref="AreaAiNoticeKind.Skill"/> with the pick-locks skill): the session's answer of an NPC's pick of a lock (<see cref="GameSessionOwner.PickLockByNpc"/>); null when the host did not ask it (no sheet or no lock target).</summary>
    public SessionPickLockResult? PickLock { get; init; }
    /// <summary>ARC-WORLD-113: the thrown item and the session's throw (<see cref="AreaAiNoticeKind.Throw"/>; the struck critter in
    /// <see cref="Target"/>, its attack in <see cref="Result"/>); ARC-WORLD-108: the used item (<see cref="AreaAiNoticeKind.ItemUse"/>).</summary>
    public string? Item { get; init; }
    public SessionNpcThrowResult? Throw { get; init; }
    /// <summary>ARC-COMBAT-5012: the thrown item's prototype read before the throw (<see cref="AreaAiNoticeKind.Throw"/>): a made item that left the NPC's list is no longer found by its holder, so the refusal's sound fields come from it.</summary>
    public int? ThrownPrototype { get; init; }
    /// <summary>ARC-WORLD-108: what the item use's magic branch did (<see cref="AreaAiNoticeKind.ItemUse"/>).</summary>
    public SessionItemUseResult? ItemUse { get; init; }
}
