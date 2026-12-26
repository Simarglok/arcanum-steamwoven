using System.Runtime.CompilerServices;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The state of combat mode, the round and stealth as one: what a save of it holds, what a refused save says and what reading it costs.
// The hero is the half-elf fixture at (100, 200) on map 79; the NPCs and their facts are invented.
[TestClass]
public sealed class CombatStateTests
{
    // The save of Fighting() as the code before CombatDomain's own methods wrote it (save schema 115). A change of the save schema changes how this save is written (the old
    // text still loads through the upgrade): that change, and no other, writes it anew from Fighting(). When the text differs without one, correct the code, not the file.
    private const string SavedText = "CombatStateBeforeOwnMethods.json";
    private static readonly SessionCombatant Hero = SessionCombatant.Hero;
    private static readonly SessionCombatant Wolf = SessionCombatant.Critter("oid:wolf");
    private static readonly SessionCombatant Virgil = SessionCombatant.Critter("oid:virgil");

    private sealed class World : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) =>
            [new(Hero, new(0, 0)), new(Wolf, new(105, 200)), new(Virgil, new(101, 200))];

        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => new() { Speed = 7, Life = new LifeFacts() };
    }

    // In the second round: the wolf had its turn, the hero spent part of its points; the hero and two critters are in combat mode, the hero and its follower sneak.
    private static GameSessionOwner Fighting()
    {
        var world = new World();
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Virgil.Entity!).Disposition);
        var facts = new SessionCombatModeContext { Facts = world.CombatantFacts(Exterior, Wolf.Entity!) };
        foreach (var critter in new[] { Wolf, Virgil })
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, critter, true, facts).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, Hero, true, new() { TurnBased = true, World = world }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ToggleHeroConcealment(owner.Version).Disposition);
        do Assert.AreEqual(GameSessionDisposition.Changed, owner.EndCombatTurn(owner.Version, owner.QueryCombatRound()!.Actor, world).Disposition);
        while (owner.QueryCombatRound() is not { Turn: 2, Actor.IsHero: true });
        Assert.AreEqual(SessionActionPointUse.Paid, owner.ConsumeActionPoints(owner.Version, Hero, 3, world).Charge);
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        var text = File.ReadAllText(Saved());
        using (var owner = Fighting()) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(owner.Capture()), "the same fight ends in the same save");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void A_refused_state_names_its_first_faulty_part()
    {
        var round = new SessionCombatRound(1, [Hero], 0, 5, 1);
        var mode = new SessionCombatModeState(true, []);
        var concealment = new SessionConcealmentState(true, []);
        Assert.AreEqual(GameSessionFailure.InvalidCombatRound, CombatDomain.Restore(round, mode, concealment, false, out _), "each part needs the hero");
        Assert.AreEqual(GameSessionFailure.InvalidCombatMode, CombatDomain.Restore(null, mode, concealment, false, out _));
        Assert.AreEqual(GameSessionFailure.InvalidConcealment, CombatDomain.Restore(null, new(false, []), concealment, false, out _));
        Assert.AreEqual(GameSessionFailure.None, CombatDomain.Restore(round, mode, concealment, true, out var combat));
        Assert.IsTrue(combat is { LoadedRoundPending: true, SubturnStarts: 1, HeroCombatMode: true, HeroConcealed: true, Round: { Turn: 1, ActionPoints: 5 } });
    }

    [TestMethod]
    public void Reading_the_state_allocates_nothing()
    {
        using var owner = Fighting();
        var saved = owner.Capture();
        Assert.AreEqual(GameSessionFailure.None, CombatDomain.Restore(saved.Combat, saved.CombatMode, saved.Concealment, true, out var combat));
        var seen = 0;
        void Read()
        {
            for (var i = 0; i < 100; i++)
            {
                if (owner.QueryCombatMode(Wolf) && owner.QueryCombatMode(Hero)) seen++;
                if (owner.IsConcealed(Virgil) && owner.IsConcealed(Hero) && !owner.IsConcealed(Wolf)) seen++;
                if (owner.QueryActionPointCheck(Wolf, 3) && owner.QueryCombatSubturnStarts() == 4) seen++;
                if (combat.Critters.Contains("oid:wolf") && combat.Critters.Count == 2) seen++;
                if (!combat.Concealed.Contains("oid:wolf") && combat.HasRoomToConceal("oid:wolf")) seen++;
                if (combat.Round is { } round && round.Actor == Hero && round.Participants[0] == Wolf && round is { Turn: 2, Current: 1, ActionPoints: 6 }) seen++;
            }
        }
        Read();
        GC.Collect(); // as in AllocationProbe of the World tests: waits out a background collection that would falsify the reading
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(1200, seen, "every read saw the fight");
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
