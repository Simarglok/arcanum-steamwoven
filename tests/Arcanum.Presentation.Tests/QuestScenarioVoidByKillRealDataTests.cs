using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenarios (<c>DAT_ROOT</c>, the game folder; ledger R6932-1): the hero who kills Kan Hua or his counterpart instead of talking goes to the Void. The dying scripts 1095 and 1252 set the quests and the story state 20 and ask for the
/// teleport of the player, whoever struck: the kill goes on to its end, and the next ping changes the map. The last blow is a real one (the hero's attack goal, his cast, a companion's attack); only the wounds before it are set up.
/// </summary>
[TestClass]
public sealed class QuestScenarioVoidByKillRealDataTests
{
    private const string Main = "Arcanum1-024-fixed", Temple = "caladon-panarrii temple";
    private const int NpcType = 16, KanHuaDeath = 1095, NasrudinDeath = 1252, Virgil = 1324, Harm = 55;
    private const int VoidMap = 5007, VoidStory = 20;
    private static readonly CellCoord VoidCell = new(1055, 1180);

    /// <summary>Who strikes the last blow, and how.</summary>
    public enum Killer { Blow, BlowInTurns, Spell, SpellInTurns, Companion, CompanionInTurns }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static bool InTurns(Killer killer) => killer is Killer.BlowInTurns or Killer.SpellInTurns or Killer.CompanionInTurns;
    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    private static AreaObjectRecord[] Dying(QuestWorld world, int script) =>
        [.. world.Area.Snapshot.Objects.Where(row => row.Type == NpcType && row.WorldX is not null && AreaUseScriptHost.LoadedSlot(row, ScrPoint.Dying)?.Script == script)];

    // A stage of the story before the Void, in which the victim is in play: its first heartbeat or heartbeat script reads these. KanHua, Nasrudin: whom the hero sided with, both come to the ring then.
    private static void Stage(QuestWorld world, params int[] flags)
    {
        foreach (var flag in flags) world.Session.Flags.Write(new(new(Guid.NewGuid()), world.Session.Flags.Version, new(flag), true));
        world.Session.RaiseStoryState(world.Session.Version, 17);
    }

    private const int AtTheRing = 2027, KanHua = 2088, Nasrudin = 2089, KanHuaBetrayed = 2093, KanHuaFell = 2035;

    private static bool Off(QuestWorld world, string npc) => world.Use.IsSwitchedOff(new(world.MapNumber, npc)) == true;

    private static bool Beside(QuestWorld world, CellCoord at) => new (int X, int Y)[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }
        .Any(d => world.Actions.Place(new(at.X + d.X, at.Y + d.Y)));

    [TestMethod, TestCategory("RealData")]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.Blow)]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.BlowInTurns)]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.Spell)]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.SpellInTurns)]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.Companion)]
    [DataRow(Main, 111985, 96783, KanHuaDeath, Killer.CompanionInTurns)]
    [DataRow(Main, 111981, 96786, NasrudinDeath, Killer.Blow)]
    [DataRow(Main, 111981, 96786, NasrudinDeath, Killer.Spell)]
    [DataRow(Main, 111981, 96786, NasrudinDeath, Killer.Companion)]
    [DataRow(Main, 46190, 120878, NasrudinDeath, Killer.Blow)]
    public void The_hero_who_kills_instead_of_talking_goes_to_the_Void(string map, int x, int y, int script, Killer killer)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, map, new CellCoord(x + 2, y), premade: "human-male");
        // The one of the pair whom the hero did not side with stays away.
        Stage(world, AtTheRing, script == KanHuaDeath ? KanHua : Nasrudin);
        Kill(world, Dying(world, script).Single(row => CellOf(row) == new CellCoord(x, y)), killer);
    }

    private static void Kill(QuestWorld world, AreaObjectRecord row, Killer killer, bool alone = true)
    {
        var session = world.Session;
        var npc = AreaUseScriptHost.EntityId(row);
        world.UseSpells();
        var companion = killer is Killer.Companion or Killer.CompanionInTurns ? world.AddCompanion(Virgil) : null;
        var round = world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        if (Off(world, npc)) { world.Use.RunHeartbeat(row, ScrPoint.FirstHeartbeat, session.Rules.Scripts); world.Frames(1); }
        Assert.IsTrue(world.WaitUntil(() => !Off(world, npc), 600), "in play");
        world.Frames(5);
        Assert.IsNull(world.PendingTransfer);
        Assert.IsTrue(Beside(world, world.CellOf(npc)!.Value), "the hero stands beside the victim");
        world.Frames(2);
        SessionLifeTarget Life() => world.Combat.Critter(npc)!.Target;
        // Set-up: one hit point is left, and nobody else of the place dies or kills for the hero's scene.
        void Wound()
        {
            var left = session.QueryLife(Life()).View!.Status.HitPoints;
            if (left > 1) session.ApplyDamage(session.Version, Life(), new LifeDamage { HitPoints = left - 1 });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (companion is not null) session.Heal(session.Version, world.Combat.Critter(companion)!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        }
        if (InTurns(killer))
        {
            round.ToggleTurnBased();
            round.ToggleCombatMode();
            Assert.IsNotNull(session.QueryCombatRound(), world.TurnBasedNotice);
        }
        var opened = world.Log.Events.Count;
        for (var frame = 0; frame < 6000 && !session.QueryNpcDead(npc); frame++)
        {
            Wound();
            switch (killer)
            {
                case Killer.Blow or Killer.BlowInTurns when world.HeroAttack is null && (!InTurns(killer) || session.QueryCombatRound()?.Actor == SessionCombatant.Hero):
                    if (world.Combat.Target(session, npc) is { Dead: false } target) world.AttackCritter(target);
                    break;
                case Killer.Spell or Killer.SpellInTurns when !world.HeroCasting && (!InTurns(killer) || session.QueryCombatRound()?.Actor == SessionCombatant.Hero):
                    world.HeroCast(Harm, npc, SpellLocation.None, byScript: true, unresistable: true);
                    break;
                case Killer.CompanionInTurns when session.QueryCombatRound()?.Actor == SessionCombatant.Hero:
                    world.Ai.HeroAttacked(npc);
                    round.EndSubturn();
                    break;
                case Killer.Companion when world.Ai.RunOf(companion!) is null:
                    world.Ai.HeroAttacked(npc);
                    break;
            }
            world.Frames(1);
        }
        Assert.IsTrue(session.QueryNpcDead(npc), $"{killer}: the victim died. {world.HeroCastTrace.LastOrDefault()} {(companion is null ? "" : world.Ai.TraceOf(companion)?.ToString())}");
        var events = world.Log.Events.Skip(opened).Select(logged => logged.Event).ToArray();
        Console.WriteLine($"{killer}: " + string.Join(" | ", events.Where(e => e.Kind is "dying" or "danger-hook").Select(e => e.ToString())));

        // The kill went on to its end after the script: the body, its time of death and its killer.
        var focus = session.QueryDanger(npc).Focus;
        // In the temple a bystander may be quicker than the hero: the script sends the player, whoever struck.
        if (alone) Assert.AreEqual(companion is null ? SessionCombatant.Hero : SessionCombatant.Critter(companion), focus, "the killer");
        else Assert.IsNotNull(focus);
        Assert.IsNotNull(session.QueryLifeRecord(npc)!.Value.DeathTimeMs);
        Assert.AreEqual(VoidStory, session.QueryStoryState());

        var transfer = world.PendingTransfer;
        Assert.IsNotNull(transfer, "the teleport waits for the next ping");
        Assert.AreEqual((VoidMap, VoidCell), (transfer.To.Catalogue, new CellCoord((int)transfer.Arrival.X, (int)transfer.Arrival.Y)));
        // The fight waits while the teleport does (the viewer takes it in the next frame).
        var left = session.QueryCombatRound();
        using var there = world.ApplyTransfer();
        Assert.AreEqual((transfer.To.Runtime, VoidCell), (there.MapNumber, there.HeroCell));
        Assert.IsNull(there.PendingTransfer);
        Assert.IsNull(session.QueryCombatRound(), $"the fight stayed behind ({left?.Participants.Count} fought)");
        Assert.IsFalse(session.QueryCombatMode(SessionCombatant.Hero));
        if (companion is not null)
        {
            Assert.IsTrue(session.QueryCompanion(companion).LedByPc);
            Assert.IsFalse(session.QueryCombatMode(SessionCombatant.Critter(companion)));
            Assert.AreEqual(there.HeroCell, there.CellOf(companion), "the companion came along");
        }

        // The Void lives on, also over a save made at once.
        there.SaveAndLoad();
        Assert.AreEqual((VoidStory, VoidCell), (there.Session.QueryStoryState(), there.HeroCell));
        there.StartAi();
        there.Frames(20);
        Assert.IsTrue(there.Session.QueryNpcDead(npc));
    }

    /// <summary>The two who carry the dying script in the temple of Caladon: Kan Hua himself (dialog 1092), and the one who waits there for the hero who told on him (no dialog).</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(101, 145)]
    [DataRow(99, 97)]
    public void Kan_Hua_killed_in_the_temple_sends_the_hero_there_too(int x, int y)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Temple, new CellCoord(x + 2, y), premade: "human-male");
        Stage(world, KanHuaBetrayed);
        world.SetQuest(1026, SessionQuestState.Accepted);
        Kill(world, Dying(world, KanHuaDeath).Single(row => CellOf(row) == new CellCoord(x, y)), Killer.Blow, alone: false);
    }

    /// <summary>The hero sided with both: Kan Hua's own script (1174) takes his dying script away and then kills him, so that this death sends nobody anywhere.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Kan_Hua_who_falls_by_the_storys_own_hand_sends_nobody()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, new CellCoord(111987, 96783), premade: "human-male");
        Stage(world, AtTheRing, KanHua, Nasrudin);
        var row = Dying(world, KanHuaDeath).Single();
        var npc = AreaUseScriptHost.EntityId(row);
        world.StartAi();
        if (Off(world, npc)) world.Use.RunHeartbeat(row, ScrPoint.FirstHeartbeat, world.Session.Rules.Scripts);
        Assert.IsTrue(world.WaitUntil(() => world.Session.QueryNpcDead(npc), 2000), "the script's kill");
        Assert.IsTrue(world.Flag(KanHuaFell));
        Assert.IsNull(world.PendingTransfer);
        Assert.AreEqual(17, world.Session.QueryStoryState());
    }
}
