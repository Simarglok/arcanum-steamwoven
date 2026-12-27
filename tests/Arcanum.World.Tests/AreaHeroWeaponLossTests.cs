using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-COMBAT-1738 (ledger OH3 case c, damage step 0x4B4390 messages 0x13, 0x16, 0x17): which attacks that struck the hero took its weapon.</summary>
[TestClass]
public sealed class AreaHeroWeaponLossTests
{
    private static SessionCriticalStep Critical(SessionCriticalStepKind kind, SessionCriticalStepOutcome outcome, DamageRecipient whose = DamageRecipient.Target) =>
        new(kind, whose, EquipmentSlot.Weapon, "kit:1", outcome, null);

    private static SessionAttackWearResult Wear(SessionWearStepKind kind, ItemBreakStep step, DamageRecipient wearer = DamageRecipient.Target,
        SessionWearSkip skip = SessionWearSkip.None, EquipmentSlot slot = EquipmentSlot.Weapon) =>
        new(GameSessionDisposition.Changed, GameSessionFailure.None,
            [new SessionWearStep(kind, wearer, slot, "kit:1", 10, skip, new ItemDurabilityResult(GameSessionDisposition.Changed, GameSessionFailure.None, null, step, slot, default), null)],
            GameSessionFailure.None, default);

    [TestMethod]
    public void A_dropped_destroyed_or_broken_weapon_of_the_struck_side_counts()
    {
        Assert.IsTrue(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Dropped)], null), "message 0x13");
        Assert.IsTrue(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.ArmHitWeapon, SessionCriticalStepOutcome.Dropped)], null), "message 0x13 of a crippled arm");
        Assert.IsTrue(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.WeaponDestroy, ItemBreakStep.Deleted)), "message 0x16");
        Assert.IsTrue(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.WeaponDamage, ItemBreakStep.Broken)), "message 0x17");
    }

    [TestMethod]
    public void Other_steps_and_other_sides_do_not_count()
    {
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], null));
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.ArmHitShield, SessionCriticalStepOutcome.Dropped)], null), "the shield's drop asks nothing");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.ArmHitWeapon, SessionCriticalStepOutcome.Kept)], null), "the arm still holds it");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Kept)], null), "no drop happened");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Dropped, DamageRecipient.Attacker)], null), "the attacker's own");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Attacker, [Critical(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Dropped)], null), "the struck side is the target of this hit");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.WeaponDamage, ItemBreakStep.None)), "damaged, not broken");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.WeaponDestroy, ItemBreakStep.Deleted, skip: SessionWearSkip.Invulnerable)), "an invulnerable weapon is skipped");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.AttackerWeapon, ItemBreakStep.Broken, DamageRecipient.Attacker)), "the attacker's wear is case b");
        Assert.IsFalse(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [], Wear(SessionWearStepKind.Armor, ItemBreakStep.Broken, slot: EquipmentSlot.Armor)), "armour is no weapon");
    }

    [TestMethod]
    [DataRow(SessionCriticalStepKind.DropWeapon)]
    [DataRow(SessionCriticalStepKind.ArmHitWeapon)]
    public void A_refused_drop_counts_as_the_original_reads_no_answer(SessionCriticalStepKind kind) =>
        Assert.IsTrue(AreaHeroWeaponLoss.TookStruckWeapon(DamageRecipient.Target, [Critical(kind, SessionCriticalStepOutcome.Refused)], null));

    private static AttackResolution Resolved(DamageRecipient? recipient) => AttackResolver.ForcedHit(false) with
    {
        Damage = recipient is { } side ? new(side, DamageByType.Zero, DamageByType.Zero, 0, 0, 0, DamageMultiplier.None, false, CriticalHitEffects.None, CriticalMissEffects.None, false, DamagePrevention.None) : null,
    };

    [TestMethod]
    public void The_heros_own_critical_miss_counts_by_the_same_steps_of_its_own_side()
    {
        static SessionCriticalStep Own(SessionCriticalStepKind kind, SessionCriticalStepOutcome outcome) => Critical(kind, outcome, DamageRecipient.Attacker);
        static bool Lost(IReadOnlyList<SessionCriticalStep> criticals, SessionAttackWearResult? wear = null, bool enabled = true, DamageRecipient? recipient = DamageRecipient.Attacker) =>
            AreaHeroAutoSwitch.LostToOwnMiss(enabled, Resolved(recipient), criticals, wear);
        SessionCriticalStep[] dropped = [Own(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Dropped)];
        Assert.IsTrue(Lost(dropped));
        Assert.IsTrue(Lost([Own(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Refused)]), "a refused drop asks it too");
        Assert.IsTrue(Lost([Own(SessionCriticalStepKind.ArmHitWeapon, SessionCriticalStepOutcome.Dropped)]), "a crippled arm");
        Assert.IsTrue(Lost([], Wear(SessionWearStepKind.WeaponDestroy, ItemBreakStep.Deleted, DamageRecipient.Attacker)));
        Assert.IsTrue(Lost([], Wear(SessionWearStepKind.WeaponDamage, ItemBreakStep.Broken, DamageRecipient.Attacker)));

        Assert.IsFalse(Lost(dropped, enabled: false), "the setting is off");
        Assert.IsFalse(Lost(dropped, recipient: DamageRecipient.Target), "the damage step was the struck side's");
        Assert.IsFalse(Lost(dropped, recipient: null), "a projectile's critical miss has no damage step");
        Assert.IsFalse(AreaHeroAutoSwitch.LostToOwnMiss(true, null, dropped, null), "a refused attack");
        Assert.IsFalse(Lost([Critical(SessionCriticalStepKind.DropWeapon, SessionCriticalStepOutcome.Dropped)]), "the other side's weapon");
        Assert.IsFalse(Lost([Own(SessionCriticalStepKind.ArmHitShield, SessionCriticalStepOutcome.Dropped)]), "the shield's drop asks nothing");
        Assert.IsFalse(Lost([], Wear(SessionWearStepKind.WeaponDamage, ItemBreakStep.None, DamageRecipient.Attacker)), "damaged, not broken");
        Assert.IsFalse(Lost([], Wear(SessionWearStepKind.AttackerWeapon, ItemBreakStep.Broken, DamageRecipient.Attacker)), "the ordinary wear has its own call");
    }

    [TestMethod]
    public void The_hint_after_the_heros_own_critical_miss_is_the_hero()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(new SessionWieldTarget(0, false), AreaHeroAutoSwitch.OwnHint(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.MagneticInversionSpellFlag, true).Disposition);
        Assert.AreEqual(new SessionWieldTarget(0, true), AreaHeroAutoSwitch.OwnHint(session), "its own magnetic inversion");
    }

    [TestMethod]
    public void A_spells_step_counts_for_the_hero_with_the_setting_on()
    {
        static SessionSpellDamageStep Step(string victim, SessionCriticalStepOutcome? outcome) => new(victim, null!, null!, "oid:mage")
            { Criticals = outcome is { } ended ? [Critical(SessionCriticalStepKind.DropWeapon, ended)] : [] };
        Assert.IsTrue(AreaHeroAutoSwitch.LostToSpell(true, Step(SessionSpellCaster.Hero, SessionCriticalStepOutcome.Dropped)));
        Assert.IsTrue(AreaHeroAutoSwitch.LostToSpell(true, Step(SessionSpellCaster.Hero, SessionCriticalStepOutcome.Refused)));
        Assert.IsFalse(AreaHeroAutoSwitch.LostToSpell(false, Step(SessionSpellCaster.Hero, SessionCriticalStepOutcome.Dropped)), "the setting is off");
        Assert.IsFalse(AreaHeroAutoSwitch.LostToSpell(true, Step("oid:guard", SessionCriticalStepOutcome.Dropped)), "an NPC's weapon is its AI's");
        Assert.IsFalse(AreaHeroAutoSwitch.LostToSpell(true, Step(SessionSpellCaster.Hero, SessionCriticalStepOutcome.NoItem)), "nothing was wielded");
        Assert.IsFalse(AreaHeroAutoSwitch.LostToSpell(true, Step(SessionSpellCaster.Hero, null)), "a spell that takes no weapon");
    }
}
