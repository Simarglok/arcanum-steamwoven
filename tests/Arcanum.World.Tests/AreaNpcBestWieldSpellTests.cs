using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The item spells of what an NPC's best-items wield moves (0x465170 → 0x464AE0, as the hero's choice): the wear and unwear executors run with the NPC as the holder, before the wield scripts. Invented content and items, no original data.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    // Writes down what the executors are asked and what the NPC wields then; knows the items as the given holder's.
    private sealed class NpcExecutors(GameSessionOwner session, List<string> log, string? holds = null, Action? fired = null, Action? asked = null) : ISessionItemTriggers
    {
        private SessionItemTriggerResult Told(string line, string item, string holder)
        {
            log.Add($"{line} {(item == BestA ? "A" : item == BestB ? "B" : item)} by {(holder == BestNpc ? "npc" : holder)} wielding {(session.QueryNpcWorn(BestNpc) is null ? "data" : NpcWornIn(session, EquipmentSlot.Weapon) is not { } worn ? "-" : worn == BestA ? "A" : "B")}");
            fired?.Invoke();
            return SessionItemTriggerResult.None;
        }
        public bool Supports(string item) => false;
        public bool Supports(string item, string holder) { asked?.Invoke(); return holder == (holds ?? BestNpc); }
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null) =>
            Told(eventMask == ItemSpellTriggerRules.Wear ? "wear" : "?", item, holder);
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => Told(eventMask == ItemSpellTriggerRules.Unwear ? "unwear" : "?", item, holder);
        public SessionItemTriggerResult Remove(string item, string holder) => Told("remove", item, holder);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npc_s_chosen_blade_with_item_spells_is_wielded_through_the_standing_executors(bool regeneration)
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // The new blade's wield on (978) reads the flag its wear executor set (977's flag 2353).
            var (items, world, _) = NpcWithBlades(session, content, [], [(SessionScriptPoint.WieldOn, 978)], [], spelled: BestB);
            var log = new List<string>();
            session.StandingItemTriggers = () => new NpcExecutors(session, log, fired: () => session.Flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.FlagVersion, new FlagId(2353), true)));
            var steps = regeneration ? session.RegenerateInventory(session.Version, BestNpc, world).Regeneration!.Wield!.Steps : session.RewieldNpc(session.Version, BestNpc, allSlots: false, world).Steps;
            var step = steps.Single(made => made.Slot == EquipmentSlot.Weapon);
            Assert.AreEqual((BestA, BestB, null, GameSessionFailure.None), (step.TakenOff, step.Wielded, step.Unsupported, step.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            CollectionAssert.AreEqual(new[] { "wear B by npc wielding B" }, log);
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield on ran after the wear executor");
            // Chosen again it stays on and fires nothing.
            Assert.AreEqual(GameSessionDisposition.NoChange, session.RewieldNpc(session.Version, BestNpc, allSlots: false, world).Disposition);
            Assert.AreEqual(1, log.Count);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npc_s_worn_blade_with_item_spells_gives_way_to_a_better_one_after_its_unwear(bool failsTheWearCheck)
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (_, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOff, 977)], [], [], spelled: BestA, art: (_, facts) => !failsTheWearCheck || facts.Kind != NpcBladeA);
            var refused = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world).Steps.Single();
            Assert.AreEqual((BestA, GameSessionFailure.ItemEffectUnsupported), (refused.Unsupported, refused.Failure), "without the executors it stays");
            Assert.IsNull(session.QueryNpcWorn(BestNpc));
            var log = new List<string>();
            session.StandingItemTriggers = () => new NpcExecutors(session, log);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world);
            var step = result.Steps.Single();
            Assert.AreEqual((BestA, BestB, null), (step.TakenOff, step.Wielded, step.Unsupported));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            CollectionAssert.AreEqual(new[] { failsTheWearCheck ? "unwear A by npc wielding -" : "unwear A by npc wielding B" }, log);
            Assert.AreEqual(1, result.Scripts.Count, "its wield off ran too");
        });
    }

    [TestMethod]
    public void A_regeneration_s_new_list_has_its_own_revision_when_the_executors_are_asked_about_the_first_slot()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (_, world, _) = NpcWithBlades(session, content, [], [], [], spelled: BestHelm);
            var (before, asked) = (session.Version.Revision, 0L);
            session.StandingItemTriggers = () => new NpcExecutors(session, [], asked: () => asked = session.Version.Revision);
            session.RegenerateInventory(session.Version, BestNpc, world);
            Assert.AreEqual(BestHelm, NpcWornIn(session, EquipmentSlot.Helmet));
            Assert.IsTrue(asked > before, "a host that reads the lists once per revision sees what the regeneration made");
        });
    }

    [TestMethod]
    public void An_npc_s_blade_put_back_by_a_refused_insert_check_is_unworn_and_worn_again()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (_, world, _) = NpcWithBlades(session, content, [], [], [], insert: _ => SessionInsertVerdict.NoRoom, spelled: BestA);
            var log = new List<string>();
            session.StandingItemTriggers = () => new NpcExecutors(session, log);
            Assert.AreEqual(SessionInsertVerdict.NoRoom, session.RewieldNpc(session.Version, BestNpc, allSlots: false, world).Steps.Single().Verdict);
            Assert.IsNull(session.QueryNpcWorn(BestNpc), "nothing moved");
            CollectionAssert.AreEqual(new[] { "unwear A by npc wielding data", "wear A by npc wielding data" }, log);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npc_s_choice_with_item_spells_is_named_unsupported_without_executors_that_know_it_as_the_npc_s(bool given)
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (_, world, _) = NpcWithBlades(session, content, [], [], [], spelled: BestB);
            var log = new List<string>();
            if (given) session.StandingItemTriggers = () => new NpcExecutors(session, log, holds: SessionEventKinds.PlayerEntity);
            var step = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world).Steps.Single();
            Assert.AreEqual((BestB, null, GameSessionFailure.ItemEffectUnsupported), (step.Unsupported, step.Wielded, step.Failure));
            Assert.IsNull(session.QueryNpcWorn(BestNpc));
            Assert.AreEqual(0, log.Count);
        });
    }
}
