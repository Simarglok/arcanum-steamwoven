using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>ARC-WORLD-041: the session's cue bridge from stored sound fields and attack results (docs/audio/sound-cues.md);
/// every field value is invented.</summary>
[TestClass]
public sealed class SoundCueTests
{
    private static ObjectSoundFields Object(int type, int sound = 0, int material = 4, uint art = 0, uint flags = 0) => new(type, 1000 + type, sound, material, art, flags);

    private static ObjectSoundFields Weapon(int sound, int weight) => Object(5, sound, 5) with { Item = new(weight, 0, null) };

    private static AttackResolution Resolution(AttackOutcome outcome) =>
        new(outcome == AttackOutcome.Refused ? AttackRefusal.TargetDead : AttackRefusal.None, outcome, AttackMissCause.None, default, false, false,
            null, null, null, default, false, null, []);

    [TestMethod]
    public void Only_the_original_setting_keeps_an_empty_hit_record_silent()
    {
        Assert.IsTrue(SoundRuleProfile.Original.EmptyHitRecordSilent, "SN23 in the Original setting");
        Assert.IsFalse(SoundRuleProfile.Steamwoven.EmptyHitRecordSilent);
    }

    [TestMethod]
    public void Fields_become_rule_facts_with_the_item_weight_and_the_local_pc_state()
    {
        var ammo = Object(6, 0, 5) with { Item = new(3, 0, 1000) };
        Assert.AreEqual(new SoundItem(0, 5, 750, 0), SessionSoundCues.Item(ammo), "ammunition weighs weight × quantity / 4");
        var gold = Object(8, 0, 5) with { Item = new(500, 9056, null) };
        Assert.AreEqual(5958, SoundCueRules.Item(ItemSoundAction.Pickup, SessionSoundCues.Item(gold))!.Id);
        Assert.IsNull(SessionSoundCues.Item(Object(16)));
        var stack = Object(6, 0, 5) with { Item = new(9, 0, 900) };
        Assert.AreEqual(5952, SoundCueRules.Item(ItemSoundAction.Pickup, SessionSoundCues.Item(stack))!.Id, "9 × 900 / 4 = 2025: heavy metal");
        var magic = Object(5, 0, 5) with { Item = new(1900, 0, null) { MagicWeightAdjustment = 200, MagickTechComplexity = 50 } };
        Assert.AreEqual(1900, SessionSoundCues.Item(magic)!.Weight, "nobody holds it: no adjustment");
        Assert.AreEqual(2000, SessionSoundCues.Item(magic, 0)!.Weight, "aptitude 0 draws power 25 of 50: 200 × 25 / 50 = 100");
        Assert.AreEqual(5951, SoundCueRules.Item(ItemSoundAction.Pickup, SessionSoundCues.Item(magic, 0))!.Id, "still light metal at 2000");
        Assert.AreEqual(5952, SoundCueRules.Item(ItemSoundAction.Pickup, SessionSoundCues.Item(magic with { Item = magic.Item! with { MagicWeightAdjustment = 202 } }, 0))!.Id, "2001 is heavy");
        Assert.IsNull(SessionSoundCues.Item(magic with { Item = magic.Item! with { MagickTechComplexity = 5000 } }, 50), "complexity past the equipment bound");
        Assert.AreEqual(new SoundCritter(16, 4500, 0x20300000, 3), SessionSoundCues.Critter(Object(16, 4500, art: 0x20300000), 3));
        Assert.AreEqual(SoundLocalPc.Absent, SessionSoundCues.LocalPc(null));
        Assert.AreEqual(SoundLocalPc.Off, SessionSoundCues.LocalPc(Object(15, flags: 0x3)));
        Assert.AreEqual(SoundLocalPc.Present, SessionSoundCues.LocalPc(Object(15, flags: 0x1)));
        Assert.AreEqual(5, SessionSoundCues.HitTarget(Object(16, material: 4), Object(7, material: 5)).Material, "a critter's armour is hit");
        Assert.AreEqual(4, SessionSoundCues.HitTarget(Object(16, material: 4)).Material);
        Assert.AreEqual(2, SessionSoundCues.HitTarget(Object(2, material: 2), Object(7, material: 5)).Material, "only a critter wears armour");
    }

    private static readonly ObjectSoundFields Sword = Weapon(7300, 3000), Archer = Object(16, 4600, 4), Plate = Object(7, 0, 2);

    private static (int Id, SoundCueSource Source)[] Cues(AttackResolution? resolution, ObjectSoundFields? weapon, ObjectSoundFields? target, ObjectSoundFields? armor = null, bool flies = false) =>
        SessionSoundCues.Result(resolution, flies, weapon, target, armor, Archer, null, SoundLocalPc.Present).Select(c => (c.Cue.Id, c.Source)).ToArray();

    // ARC-UI-5858 (SN41; 0x4B3770, 0x4B2F60): the same for the hero, an NPC and a companion, which the rule does not ask.
    [TestMethod]
    public void A_strike_on_a_critter_gives_its_outcomes_sounds()
    {
        var target = Object(16, 4500, 4);
        CollectionAssert.AreEqual(new[] { (4500, SoundCueSource.Target), (7306, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.CriticalHit), Sword, target, Plate));
        CollectionAssert.AreEqual(new[] { (7303, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.Miss), Sword, target, Plate));
        var hit = SessionSoundCues.Result(Resolution(AttackOutcome.Hit), false, Sword, target, Plate, Archer, null, SoundLocalPc.Present).Single();
        Assert.AreEqual((7304, 7000 + 20 * 2 + 3 * 4, SoundCueSource.Attacker), (hit.Cue.Id, hit.Cue.Unresolved!.Id, hit.Source), "heavy metal on the worn wooden armour");
        // Bare hands and a creature's natural attack are alike: flesh on the target, 4010 for a miss.
        CollectionAssert.AreEqual(new[] { (7000, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.Hit), null, target));
        CollectionAssert.AreEqual(new[] { (4010, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.Miss), null, target));
        Assert.AreEqual(0, Cues(Resolution(AttackOutcome.Refused), Sword, target).Length);
        Assert.AreEqual(0, Cues(null, Sword, target).Length);
    }

    [TestMethod]
    public void A_strike_on_an_object_or_a_wall_sounds_on_its_own_material_without_a_bark()
    {
        foreach (var type in new[] { 0, 1, 2, 3, 10 })
        {
            var struck = Object(type, 3100, 2);
            CollectionAssert.AreEqual(new[] { (7306, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.CriticalHit), Sword, struck, Object(7, 0, 5)), $"type {type}");
            CollectionAssert.AreEqual(new[] { (7304, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.Hit), Sword, struck), $"type {type}");
            CollectionAssert.AreEqual(new[] { (7000 + 3 * 4, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.Hit), null, struck), $"type {type}: fists on wood");
        }
    }

    // SN42: the original has no weapon there and plays a bare hand (7000..7013); the owner chose the arrow for both rule modes (2026-12-27).
    [TestMethod]
    public void A_traps_shot_sounds_as_an_arrow_on_what_it_struck_in_both_modes()
    {
        static (int, int, SoundCueSource) Heard(ObjectSoundFields target, ObjectSoundFields? armor = null) =>
            SessionSoundCues.TrapShotHit(target, armor) is { } cue ? (cue.Cue.Id, cue.Cue.Variants, cue.Source) : default;
        Assert.AreEqual((7080, 2, SoundCueSource.Attacker), Heard(Object(16, 4500, 4)), "flesh, and no bark");
        Assert.AreEqual((7086, 2, SoundCueSource.Attacker), Heard(Object(15, 10, 4), Object(7, 0, 5)), "the worn armour's metal");
        Assert.AreEqual((7092, 2, SoundCueSource.Attacker), Heard(Object(2, 3100, 2)), "a wooden chest");
        Assert.AreEqual((7089, 2, SoundCueSource.Attacker), Heard(Object(0, 0, 0), Object(7, 0, 5)), "a stone wall wears nothing");
        Assert.IsNull(SessionSoundCues.TrapShotHit(null, null), "unread fields");
        // The one part of the choice a rule mode changes is an empty record's fall back: nothing for it to change here, even were every record empty.
        var cue = SessionSoundCues.TrapShotHit(Object(16, 4500, 4), null)!.Cue;
        Assert.IsNull(cue.Unresolved);
        foreach (var mode in new[] { GameRules.Original, GameRules.Steamwoven })
            Assert.AreEqual(7081, SoundCueRules.Choose(cue, _ => SoundIdState.EmptyRecord, (_, last) => last, !mode.Sound.EmptyHitRecordSilent));
    }

    [TestMethod]
    public void An_attack_that_flies_is_silent_until_its_projectile_strikes()
    {
        foreach (var outcome in new[] { AttackOutcome.Hit, AttackOutcome.CriticalHit, AttackOutcome.Miss, AttackOutcome.CriticalMiss })
            Assert.AreEqual(0, Cues(Resolution(outcome), Sword, Object(16, 4500, 4), flies: true).Length, $"{outcome}");
    }

    [TestMethod]
    public void A_critical_miss_sounds_as_a_hit_on_the_attacker_never_as_a_miss()
    {
        // 0x4B6410: the attacker becomes the target; the critical is rolled again.
        var target = Object(2, 3100, 2);
        CollectionAssert.AreEqual(new[] { (7304, SoundCueSource.Attacker) }, Cues(Resolution(AttackOutcome.CriticalMiss), Sword, target));
        var barked = SessionSoundCues.Result(Resolution(AttackOutcome.CriticalMiss) with { CriticalSelfHit = true }, false, Sword, target, null, Archer, null, SoundLocalPc.Present);
        CollectionAssert.AreEqual(new[] { (4600, SoundCueSource.Attacker), (7306, SoundCueSource.Attacker) }, barked.Select(c => (c.Cue.Id, c.Source)).ToArray(), "its own bark, on itself");
        var fists = SessionSoundCues.Result(Resolution(AttackOutcome.CriticalMiss), false, null, target, null, Archer, Plate, SoundLocalPc.Present).Single();
        Assert.AreEqual(7000 + 3 * 4, fists.Cue.Id, "the attacker's own armour is hit");
    }

    [TestMethod]
    public void An_ammunition_refusal_plays_the_weapons_out_of_ammunition_sound_on_the_attacker()
    {
        // ARC-COMBAT-2710 (0x4B3170 → 0x4F0BF0 code 3): sound base + 7 on the attacker; the start sound of a served attack is unchanged.
        var bow = Weapon(7300, 3000);
        var cue = SessionSoundCues.AmmunitionRefusal(AttackRefusal.OutOfAmmunition, bow);
        Assert.AreEqual((7307, SoundCueSource.Attacker), (cue!.Cue.Id, cue.Source));
        Assert.IsNull(SessionSoundCues.AmmunitionRefusal(AttackRefusal.OutOfAmmunition, Weapon(0, 3000)), "no sound base, no sound");
        Assert.IsNull(SessionSoundCues.AmmunitionRefusal(AttackRefusal.OutOfAmmunition, null), "unarmed has no ammunition check");
        Assert.IsNull(SessionSoundCues.AmmunitionRefusal(AttackRefusal.TargetDead, bow));
        Assert.IsNull(SessionSoundCues.AmmunitionRefusal(AttackRefusal.None, bow));
        Assert.IsNull(SessionSoundCues.AmmunitionRefusal(null, bow));
        Assert.AreEqual(7300, SessionSoundCues.AttackStart(bow)!.Cue.Id, "the use sound of a served attack stays");
    }

    [TestMethod]
    public void An_attack_start_plays_the_wielded_weapons_use_sound_on_the_attacker()
    {
        // ARC-COMBAT-5011 (0x4B3170 → 0x4F0BF0 action 2): sound base + 0, hero or NPC alike; the bark is a separate cue.
        var cue = SessionSoundCues.AttackStart(Weapon(7300, 3000));
        Assert.AreEqual((7300, SoundCueSource.Attacker), (cue!.Cue.Id, cue.Source));
        Assert.IsNull(SessionSoundCues.AttackStart(Weapon(0, 3000)), "no sound base, no sound");
        Assert.IsNull(SessionSoundCues.AttackStart(null), "unarmed plays no weapon sound");
    }
}
