using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-SCRIPT-6335 (ledger R6335; opt-in <c>DAT_ROOT</c>): damage and deaths nobody dealt, played on installed critters whose scripts read the attacker, without a window. Before, the missing attacker stopped the script,
/// which cancelled the damage or left the critter standing with no hit points, its death not processed.
/// </summary>
[TestClass]
public sealed class QuestScenarioNullAttackerRealDataTests
{
    // The prototype files whose taking-damage scripts read a stat (3014) and the type and leader (3087, Kerghan's second form) of the attacker.
    private const int ReadsStat = 28484, ReadsType = 27388;
    private const int Harm = 55, Wall = 21;

    private static QuestWorld World(string root, string map, RuleMode mode)
    {
        var world = QuestWorld.Open(root, map, QuestWorld.MapStart(root, map));
        world.UseRules(mode);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        return world;
    }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    /// <summary>Poison, a script's damage, a spell with no caster, a fire and a trap each hurt a critter whose taking-damage script asks who did it.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, ReadsStat), DataRow(RuleMode.Original, ReadsStat), DataRow(RuleMode.Steamwoven, ReadsType), DataRow(RuleMode.Original, ReadsType)]
    public void Every_damage_without_an_attacking_critter_hurts_a_critter_whose_script_asks_for_the_attacker(RuleMode mode, int prototype)
    {
        if (Root() is not { } root) return;
        using var world = World(root, "bates mansion lev 2", mode);
        var map = new SessionMapId(world.MapNumber);
        var beside = new CellCoord(world.HeroCell.X + 1, world.HeroCell.Y);
        var victim = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, prototype, map, beside).Object!.Entity;
        var fire = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Scenery, Wall, map, beside).Object!.Entity;
        world.SyncCreatedCritters();
        var placed = world.Area.Snapshot.Objects.First(row => row.Type == 3 && world.SpellCastMap.IdOf(row.Key) is not null);
        var scenery = world.SpellCastMap.IdOf(placed.Key)!;
        int HitPoints() => (world.ScriptWrites.Vitals(victim) ?? throw new AssertFailedException("the critter has hit points")).HitPoints;
        SessionLifeTarget Life() => world.Combat.Build(world.Session, victim).Combat!.Target;
        var burn = new DamageByType { Fire = 10 };

        void Hurts(string source, Action does, int frames = 0)
        {
            world.Session.Heal(world.Session.Version, Life(), new LifeHeal { Full = true });
            var before = HitPoints();
            does();
            for (var i = 0; i < frames && HitPoints() >= before; i++) world.Frames(1);
            Console.WriteLine($"{mode} {prototype} {source}: {before} -> {HitPoints()}");
            Assert.IsTrue(HitPoints() < before, $"{source} hurts it: {before} -> {HitPoints()}");
            Assert.IsTrue(HitPoints() > 0, $"{source} does not kill it");
        }

        Hurts("script damage", () => world.ScriptWrites.Damage(victim, 10, 0, unresistable: true));
        Hurts("a map's burning scenery", () => world.SpellCaster.ApplyBurn(victim, burn, scenery));
        Hurts("a created fire", () => world.SpellCaster.ApplyBurn(victim, burn, fire));
        Hurts("a trap", () => world.SpellCaster.ApplyTrapEffect(new(scenery, victim, TrapRules.NativeRun(30001, TrapRules.NonmagicalFlag)!.Value with { Radius = 0 }, 10 << 8 | 10, 0)));
        Hurts("a spell without a caster", () => StringAssert.StartsWith(world.Ai.ScriptCast(null, victim, Harm, free: true, unresistable: true), "cast"), 200);
        Hurts("poison", () => Assert.AreEqual(GameSessionFailure.None, world.Session.SetPoisonLevel(world.Session.Version, Life(), 600).Failure), 2000);
    }

    /// <summary>A script's kill, which has no killer, of installed people whose dying scripts ask the killer for an item and a quest (1037) and a name (1480).</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, "bates mansion lev 2", 1037), DataRow(RuleMode.Original, "bates mansion lev 2", 1037)]
    [DataRow(RuleMode.Steamwoven, "stonecutter clan", 1480), DataRow(RuleMode.Original, "stonecutter clan", 1480)]
    public void A_script_kills_a_critter_whose_dying_script_asks_for_the_killer(RuleMode mode, string map, int script)
    {
        if (Root() is not { } root) return;
        using var world = World(root, map, mode);
        var row = world.Area.Snapshot.Objects.First(o => AreaUseScriptHost.LoadedSlot(o, ScrPoint.Dying) is { } slot && slot.Script == script);
        var victim = AreaUseScriptHost.EntityId(row);
        Assert.IsFalse(world.Session.QueryNpcDead(victim), "it lives");
        // The kill notice comes only from a processed death; hit points of 0 alone are no death.
        var noticed = new List<string>();
        var notice = world.Session.KillNotice;
        world.Session.KillNotice = told => { noticed.Add(told.Victim); notice?.Invoke(told); };
        Assert.IsTrue(world.ScriptWrites.Kill(new ScrObjectRef(world.MapNumber, victim)), "the kill applies");
        Assert.IsTrue(world.Session.QueryNpcDead(victim), "it has no hit points");
        CollectionAssert.AreEqual(new[] { victim }, noticed, "its death is processed: the script did not stop it");
    }
}
