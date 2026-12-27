using Arcanum.Data.Audio;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Sound;

namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-041: the sound cues of session events (docs/audio/sound-cues.md). The session holds no object fields, so the host
/// passes the <see cref="ObjectSoundFields"/> it read for the objects involved; these turn them into the facts of
/// <see cref="SoundCueRules"/> and an attack's result into its cues. Pure; the host plays the cues and makes their variant
/// draws with the presentation's generator.
/// </summary>
public static class SessionSoundCues
{
    /// <summary>The object flag OFF: an object switched off (the local PC during world-map travel).</summary>
    public const uint OffFlag = 0x2;

    /// <summary>An item's sound facts with its weight by <see cref="SoundCueRules.ItemWeight"/>: with a holder, its magic
    /// weight adjustment scaled by the holder's magick/tech aptitude (<see cref="EquipmentRules.AdjustMagic"/>), as the original
    /// adds it only for a held item. Null for an object that is not an item, or a held one whose adjustment or complexity is
    /// beyond the bound the equipment rules admit.</summary>
    /// <param name="holderAptitude">The holder's magick/tech aptitude, null for an item nobody holds.</param>
    /// <param name="ammoUnits">ARC-WORLD-066: an ammunition stack's units in the session (<see cref="GameSessionOwner.QueryAmmo"/>), which
    /// a spend or a merge changed; null takes the data's quantity.</param>
    public static SoundItem? Item(ObjectSoundFields fields, int? holderAptitude = null, int? ammoUnits = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Item is not { } item) return null;
        var magic = 0;
        if (holderAptitude is { } aptitude)
        {
            if (Math.Abs((long)item.MagicWeightAdjustment) > EquipmentLimits.MaxMagnitude || Math.Abs((long)item.MagickTechComplexity) > EquipmentLimits.MaxMagnitude)
                return null;
            magic = EquipmentRules.AdjustMagic(item.MagicWeightAdjustment, item.MagickTechComplexity, aptitude);
        }
        return new(fields.SoundEffect, fields.Material, SoundCueRules.ItemWeight(fields.Type, item.Weight, ammoUnits ?? item.AmmoQuantity ?? 0, magic), item.UnknownDescription);
    }

    /// <summary>The hero's sound fields: its prototype's (<paramref name="prototype"/>, null when unread), with the sound base of its race and gender; without a hero, a bare PC.</summary>
    public static ObjectSoundFields Hero(SessionHeroState? hero, ObjectSoundFields? prototype)
    {
        var none = new ObjectSoundFields(SoundCueRules.PcType, -1, 0, 4, 0, 0);
        return hero is null ? none : (prototype ?? none) with { SoundEffect = SoundCueRules.PcSoundBase(hero.Race, hero.Gender) };
    }

    /// <summary>A critter's sound facts; <paramref name="tileSound"/> is the class of the ground tile under it
    /// (<see cref="TileSoundTable.SoundClass"/>), needed for footsteps only.</summary>
    public static SoundCritter Critter(ObjectSoundFields fields, int? tileSound = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new(fields.Type, fields.SoundEffect, fields.CurrentArt, tileSound);
    }

    /// <summary>What a hit lands on: the body armour (wear slot 1006) a critter target wears, else the target itself.</summary>
    public static SoundHitTarget HitTarget(ObjectSoundFields target, ObjectSoundFields? wornArmor = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        var critter = target.Type is SoundCueRules.PcType or SoundCueRules.NpcType;
        return new(critter && wornArmor is not null ? wornArmor.Material : target.Material);
    }

    /// <summary>The local PC's state for critter sounds: absent without one, off when its OFF flag is set.</summary>
    public static SoundLocalPc LocalPc(ObjectSoundFields? localPc) =>
        localPc is null ? SoundLocalPc.Absent : (localPc.Flags & OffFlag) != 0 ? SoundLocalPc.Off : SoundLocalPc.Present;

    /// <summary>
    /// The result cues of a resolved attack, in order (SN27, corrected by SN41; 0x4B3770, 0x4B2F60, 0x4B6410), the same for the hero, an NPC and a companion and for any target. A refused attack has none here (an ammunition
    /// refusal's sound is <see cref="AmmunitionRefusal"/>). An attack that <paramref name="flies"/> has none either, hit, miss or critical miss: a projectile sounds when it strikes. A critical miss is a hit on the attacker:
    /// its sounds are the hit's or the critical hit's, on the attacker's own armour, never the miss sound.
    /// </summary>
    /// <param name="weapon">The attacker's weapon, null unarmed.</param>
    /// <param name="target">What is struck (null: its fields do not read, so a hit has no sound).</param>
    /// <param name="targetArmor">The body armour (wear slot 1006) a critter target wears, if any.</param>
    /// <param name="attacker">The attacker, for a critical miss, with the body armour it wears.</param>
    public static IReadOnlyList<PlacedSoundCue> Result(AttackResolution? resolution, bool flies, ObjectSoundFields? weapon, ObjectSoundFields? target, ObjectSoundFields? targetArmor,
        ObjectSoundFields? attacker, ObjectSoundFields? attackerArmor, SoundLocalPc localPc)
    {
        if (resolution is null || flies) return [];
        AttackSoundOutcome? outcome = resolution.Outcome switch
        {
            AttackOutcome.Hit => AttackSoundOutcome.Hit,
            AttackOutcome.CriticalHit => AttackSoundOutcome.CriticalHit,
            AttackOutcome.Miss => AttackSoundOutcome.Miss,
            AttackOutcome.CriticalMiss => resolution.CriticalSelfHit ? AttackSoundOutcome.CriticalHit : AttackSoundOutcome.Hit,
            _ => null,
        };
        if (outcome is not { } result) return [];
        var self = resolution.Outcome == AttackOutcome.CriticalMiss;
        var (struck, armor) = self ? (attacker, attackerArmor) : (target, targetArmor);
        var critter = struck?.Type is SoundCueRules.PcType or SoundCueRules.NpcType ? Critter(struck) : null;
        var cues = SoundCueRules.AttackResult(result, weapon is null ? null : Item(weapon), critter, struck is null ? null : HitTarget(struck, armor), localPc);
        // The attacker is the one struck: every cue is on it.
        return self ? cues.Select(cue => cue with { Source = SoundCueSource.Attacker }).ToArray() : cues;
    }

    /// <summary>
    /// What a trap's shot strikes with: every installed one (script 30002) is an arrow, and every installed bow is of wood. Its sound base is left out: the bows' hit ids are empty records, silent in the Original setting
    /// (rule SN23), and the arrow is to be heard in both, so the cue is the material hit itself.
    /// </summary>
    private static readonly SoundItem TrapArrow = new(0, WoodMaterial, 0, 0);
    private const int WoodMaterial = 2;

    /// <summary>
    /// The sound of a trap's shot that struck (audio study SN42; 0x4BCDC0, 0x4B2870, 0x4B2F60), on its shooter object: the hit of a bow's arrow (<see cref="TrapArrow"/>) on what was struck, whatever the damage step did, and never
    /// a critical one or a miss. The shot itself has no use sound. The original clears the weapon of the attack and plays a bare-handed hit; the arrow is the owner's decision of 2026-12-27 for both rule modes.
    /// </summary>
    /// <param name="target">What is struck: a critter, an object or a wall (null: its fields do not read, no sound).</param>
    /// <param name="targetArmor">The body armour (wear slot 1006) a critter target wears, if any.</param>
    public static PlacedSoundCue? TrapShotHit(ObjectSoundFields? target, ObjectSoundFields? targetArmor) =>
        SoundCueRules.AttackResult(AttackSoundOutcome.Hit, TrapArrow, null, target is null ? null : HitTarget(target, targetArmor), SoundLocalPc.Absent).SingleOrDefault();

    /// <summary>
    /// ARC-COMBAT-2710 (the attack dispatcher's no-ammunition branch, ledger TW8): the sound an attack the ammunition check refused (<see cref="AttackRefusal.OutOfAmmunition"/>) plays on the attacker, the weapon's sound base + 7
    /// (<see cref="ItemSoundAction.OutOfAmmo"/>), nothing for a weapon without a sound base or for any other refusal or none; the use sound of the swing's start is not replaced.
    /// </summary>
    public static PlacedSoundCue? AmmunitionRefusal(AttackRefusal? refusal, ObjectSoundFields? weapon, int? attackerAptitude = null) =>
        refusal == AttackRefusal.OutOfAmmunition && weapon is not null ? SoundCueRules.AttackStart(true, Item(weapon, attackerAptitude)) : null;

    /// <summary>
    /// ARC-COMBAT-5011 (the attack dispatcher's use sound, action 2, ledger TW8): the use sound of a swing's start, the wielded weapon's sound base + 0 on the attacker, for the hero and for an NPC alike;
    /// nothing for an unarmed attacker or a weapon without a sound base. The attacking bark is a separate cue and stays.
    /// </summary>
    public static PlacedSoundCue? AttackStart(ObjectSoundFields? weapon, int? attackerAptitude = null) =>
        weapon is null ? null : SoundCueRules.AttackStart(false, Item(weapon, attackerAptitude));
}
