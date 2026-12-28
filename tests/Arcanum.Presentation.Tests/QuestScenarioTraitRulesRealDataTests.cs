using System.Collections.Immutable;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4766 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the rule part of the windowed smoke stage <c>trait-body</c> (ARC-MAGIC-046, ARC-COMBAT-1943, ARC-MAGIC-1219), headless over the
/// kit's world on the Crash Site: the Polymorph flag on the click facts, the Body of Air refusal of an attack, and Body of Air and the four elemental bodies taking every worn item off and choosing the best items again at
/// their END, in the data's order and with the Trait restore first. The drawn bodies stay the windowed stage's.
/// </summary>
[TestClass]
public sealed class QuestScenarioTraitRulesRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    public void The_hero_body_spells_take_the_items_off_and_their_end_chooses_them_again()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        const string hero = SessionSpellCaster.Hero;

        int Cast(int spell)
        {
            var attempt = world.SpellCaster.CastByScript(null, spell, hero, free: true, unresistable: true);
            Assert.IsTrue(attempt.Outcome == SpellCastAttemptOutcome.Started && attempt.RunId is not null, $"the script cast of spell {spell} started: {attempt.Outcome} {attempt.Run?.Creation?.Status}");
            return attempt.RunId!.Value;
        }
        void Until(Func<bool> done, string why)
        {
            for (var i = 0; i < 200 && !done(); i++) world.Frames(1);
            Assert.IsTrue(done(), why);
        }
        void End(int run) => world.SpellCaster.Act(new(SessionSpellRunActionKind.ForceEnd, run));
        HeroClickDecision Attack()
        {
            // The spell flags as the hero's own click facts carry them (the kit's producer; the viewer's is asserted by the trait-body stage).
            var produced = world.Actions.ClickFacts("atk:scenario", false, false);
            return HeroClickRules.Decide(AreaHeroClickFacts.Attack(true, null, false, false) with { HeroBodyOfAir = produced.HeroBodyOfAir, HeroPolymorphed = produced.HeroPolymorphed });
        }

        // ARC-COMBAT-1943 (0x54ED30): the polymorph flag reaches the click facts and refuses the cursor item's throw; an attack click is not refused by it.
        var poly = Cast(49);
        Until(() => session.QueryTraitArt(hero) is not null, "the BEGIN of Polymorph put a monster body on the hero");
        Assert.AreEqual((false, true), AreaSpellHolds.HeroForms(session), "the Polymorph spell flag 0x20000");
        Assert.IsTrue(HeroClickRules.ThrowRefused(AreaSpellHolds.HeroForms(session).Polymorphed), "a polymorphed hero's cursor throw press is refused");
        Assert.AreEqual(HeroClickGoal.Attack, Attack().Goal, "a polymorphed hero's attack click is not refused");
        Assert.IsTrue(world.Actions.ClickFacts("atk:scenario", false, false).HeroPolymorphed, "the hero's click facts carry the polymorph flag");
        // Ledger ST1, R6478-3 (0x45EE90): the shape and an animal of the map have no crouch ART: under the Original rules neither sneaks, under Steamwoven both do.
        var host = world.Ai;
        var animal = host.Scene.Npcs.First(n => n.Row.EffectiveFields.FirstOrDefault(f => f.Slot == 0)?.Number is { } own && unchecked((uint)own) >> 28 == 12 && !session.QueryNpcDead(n.Entity)
            && host.Scene.AttackArt(n, new(AiExecutorRules.ConcealedAnimation, 0, 0)) is { Missing: true }).Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, animal).Disposition);
        void Sneaks(RuleMode mode, bool shaped, bool follower)
        {
            session.SelectRules(mode);
            session.ToggleHeroConcealment(session.Version);
            Assert.AreEqual((shaped, follower), (session.IsConcealed(SessionCombatant.Hero), session.IsConcealed(SessionCombatant.Critter(animal))), $"{mode}: the hero, the animal {animal}");
            if (shaped) session.ToggleHeroConcealment(session.Version);
        }
        Sneaks(RuleMode.Original, false, false);
        Sneaks(RuleMode.Steamwoven, true, true);
        End(poly);
        Until(() => session.QueryTraitArt(hero) is null, "the END of Polymorph took the body off");
        Sneaks(RuleMode.Original, true, false);
        Assert.IsTrue(host.EnterCombatMode(animal) is { InCombatMode: true } && host.ShownWeapon(animal).Weapon == 1, "setup: the animal shows bare hands in combat mode");
        Sneaks(RuleMode.Original, true, false);
        host.LeaveCombatMode(animal);
        session.SelectRules(RuleMode.Steamwoven);
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, animal, new PartyLeave(Force: true)).Disposition);

        // Body of Air (spell flag 0x4): no attack goal is built, line 25 is asked for, and the flag ends with the spell.
        var air = Cast(13);
        Until(() => AreaSpellHolds.HeroForms(session).BodyOfAir, "the BEGIN of Body of Air wrote spell flag 0x4 on the hero");
        var refused = Attack();
        Assert.AreEqual(HeroClickGoal.None, refused.Goal, "a hero in Body of Air builds no attack goal");
        Assert.IsTrue(refused.BodyOfAirMessage, "the refused attack asks for line 25");
        End(air);
        Until(() => !AreaSpellHolds.HeroForms(session).BodyOfAir && session.QueryTraitArt(hero) is null, "the END of Body of Air cleared spell flag 0x4");
        Assert.AreEqual(HeroClickGoal.Attack, Attack().Goal, "the attack click is built again after the END");

        // ARC-MAGIC-046, ARC-MAGIC-1219: Body of Air and the other elemental bodies take every worn item off at the BEGIN, and the END chooses the best items again, in the data's order (the flag before the Trait)
        // and with the Trait restore first (GrandFix's order).
        var records = world.SpellRecords;
        var seen = new HashSet<int>();
        if (session.QueryEquipment().Worn.Count == 0) session.EquipBest(session.Version, entity => world.Inventory.Wearable(session, entity, null), (_, _, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(session));
        if (session.QueryEquipment().Worn.Count == 0) Assert.Fail($"the hero wears nothing of {session.QueryPcInventory().Count} items: the item steps would not be tested");
        string Worn() => string.Join(",", session.QueryEquipment().Worn.Select(item => $"{item.Slot}:{item.Entity}").Order(StringComparer.Ordinal));
        foreach (var spell in new[] { 49, 13, 18, 23, 28 })
        foreach (var traitFirst in new[] { false, true })
        {
            var original = records[spell];
            if (traitFirst) records[spell] = original with { Components = TraitFirstEndOrder(original.Components) };
            try
            {
                Assert.AreEqual(traitFirst, records[spell].Components.Where(c => c.Action == SpellRunAction.End).OrderBy(c => c.Index).First().Trait is not null, $"spell {spell}: the END order under test");
                var worn = session.QueryEquipment().Worn;
                var before = Worn();
                Assert.IsTrue(worn.Count > 0, $"spell {spell}: the hero wears items before the cast");
                var run = Cast(spell);
                Until(() => session.QueryTraitArt(hero) is not null, $"the BEGIN of spell {spell} put a body on the hero");
                var species = session.QueryTraitArt(hero)!.Value.Species;
                Assert.IsTrue(spell == 49 ? species == 20 : species is 3 or 26 or 27 or 28, $"spell {spell} is its installed body (species {species})");
                seen.Add(species);
                Until(() => session.QueryEquipment().Worn.Count == 0, $"spell {spell}: every worn item was taken off ({world.TraitEquipmentResult})");
                // ARC-MAGIC-5530 (EQ1): the form wears nothing, by the player's wear and by the best items alike.
                foreach (var item in worn)
                {
                    var facts = world.Inventory.Wearable(session, item.Entity, null)!;
                    var wear = session.Equip(session.Version, item.Entity, item.Slot, facts, (_, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(session), session.StandingItemTriggers?.Invoke());
                    Assert.AreEqual((GameSessionFailure.WearRefused, EquipmentRefusal.NotWieldable), (wear.Failure, wear.Refusal), $"spell {spell}: {item.Slot} {item.Entity}");
                }
                session.EquipBest(session.Version, entity => world.Inventory.Wearable(session, entity, null), (_, _, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(session));
                Assert.AreEqual("", Worn(), $"spell {spell}: the best items wear nothing in the form");
                // A save and a load in the middle of the form keep the form and its refusal.
                if (!traitFirst && spell is (49 or 13))
                {
                    world.SaveAndLoad();
                    session = world.Session;
                    world.StartAi();
                    world.Frames(5);
                    Assert.IsNotNull(session.QueryTraitArt(hero), $"spell {spell}: the body is in the save");
                    Assert.AreEqual(EquipmentRefusal.NotWieldable, session.QueryWearRefusal(world.Inventory.Wearable(session, worn[0].Entity, null)!, worn[0].Slot), $"spell {spell}: the loaded form refuses");
                }
                End(run);
                Until(() => session.QueryTraitArt(hero) is null, $"spell {spell}: the END gave the hero its own body back");
                Until(() => session.QueryEquipment().Worn.Count > 0, $"spell {spell}: the best items were chosen again ({world.TraitEquipmentResult})");
                Assert.AreEqual(before, Worn(), $"spell {spell}, the body first {traitFirst}: the END dresses the hero as before");
            }
            finally { records[spell] = original; }
        }
        CollectionAssert.AreEquivalent(new[] { 3, 20, 26, 27, 28 }, seen.ToArray(), "Polymorph and the four body spells made their bodies");
    }

    // ARC-MAGIC-1219: an END that runs the Trait restore first and the other components after it in their own order (GrandFix restores the art before it clears the body-of flag; the data clears the flag first).
    private static ImmutableArray<SessionSpellComponent> TraitFirstEndOrder(ImmutableArray<SessionSpellComponent> components)
    {
        var end = components.Where(c => c.Action == SpellRunAction.End).OrderBy(c => c.Index).ToArray();
        var order = end.Where(c => c.Trait is not null).Concat(end.Where(c => c.Trait is null)).Select((c, index) => (c.Index, New: index)).ToDictionary(x => x.Index, x => x.New);
        return [.. components.Select(c => c.Action == SpellRunAction.End ? c with { Index = order[c.Index] } : c)];
    }
}
