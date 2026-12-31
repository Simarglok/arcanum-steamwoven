using Arcanum.Data.Objects;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The Explosive Decoy on the installed data (opt-in <c>DAT_ROOT</c>): thrown it draws those near it, and its death sets off the Explosive Grenade that went into it, once, whoever killed it.</summary>
[TestClass]
public sealed class QuestScenarioExplosiveDecoyRealDataTests
{
    private const string Map = "crash site cave";
    private const int Grenade = 15152, Clockwork = 27411;

    private static QuestWorld? World(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, QuestWorld.MapStart(root, Map));
        world.UseRules(mode);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        return world;
    }

    private static SessionLifeTarget Life(QuestWorld world, string npc) => world.Combat.Build(world.Session, npc).Combat!.Target;

    private static int HitPoints(QuestWorld world, string npc) => world.Session.QueryLife(Life(world, npc)).View!.Status.HitPoints;

    private static string Make(QuestWorld world, int prototype, CellCoord at)
    {
        var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, prototype, new SessionMapId(world.MapNumber), at).Object!.Entity;
        world.SyncCreatedCritters();
        return made;
    }

    private static void Kill(QuestWorld world, string npc, string? killer = SessionSpellCaster.Hero)
    {
        var hit = world.Session.ApplyDamage(world.Session.Version, Life(world, npc), new LifeDamage { HitPoints = 10_000 }, new SessionDamageParties(killer, killer));
        Assert.AreEqual(GameSessionDisposition.Changed, hit.Disposition, $"{hit.Failure}");
        world.SpellCaster.FireItemEvents(hit.ItemEvents);
    }

    // The grenades that lie on the ground.
    private static int Grenades(QuestWorld world) => world.Session.QueryPlacedItems().Count(item => item.Kind.Prototype == Grenade);

    private static string[] Hurt(QuestWorld world, int from) =>
        [.. world.SpellCaster.Log.Skip(from).Where(e => e.Kind == SpellCastEventKind.Damaged && e.Object is not null).Select(e => e.Object!).Distinct()];

    private static CellCoord Beside(QuestWorld world, int dx) => new(world.HeroCell.X + dx, world.HeroCell.Y);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Thrown_it_becomes_a_decoy_with_its_own_name_that_draws_those_near_it_and_a_save_keeps_it(RuleMode mode)
    {
        if (World(mode) is not { } world) return;
        using var _ = world;
        var items = new AreaPrototypeItems(world.Stack);
        var session = world.Session;
        var item = session.CreateGroundItem(session.Version, items.Item(OwnPrototypes.ExplosiveDecoyItem)!.Kind, new SessionMapId(world.MapNumber), session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide).Item!;
        Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.PickUp(session, item)), "picked up");
        var watcher = Make(world, Clockwork, Beside(world, 2));
        var tile = Beside(world, 1);
        Assert.IsTrue(world.ThrowItem(item, tile, 727), "the throw started");
        for (var frames = 0; frames < 1500 && world.ThrownItemRuns.Count == 0; frames++) world.Frames(1);
        var run = world.ThrownItemRuns.Single();
        Assert.AreEqual(AreaThrownItemOutcome.Applied, run.Outcome, run.Detail);
        var decoy = run.Critter!;
        Assert.AreEqual(OwnPrototypes.ExplosiveDecoy, session.QueryCreatedObject(decoy)!.Prototype);
        Assert.IsTrue(run.Attacks.Any(a => a.Victim == watcher), "it draws the creature beside it");
        Assert.IsTrue(!session.QueryPlacedItems().Any(p => p.Entity == item) && !session.QueryPcInventory().Any(i => i.Entity == item), "the item is gone");
        var clockwork = world.Session.QueryLife(Life(world, watcher)).View!.Status.MaxHitPoints;
        Assert.AreEqual(clockwork, session.QueryLife(Life(world, decoy)).View!.Status.MaxHitPoints, "the life of the Clockwork Decoy");

        world.SaveAndLoad();
        world.StartAi();
        world.Frames(5);
        Assert.AreEqual(OwnPrototypes.ExplosiveDecoy, world.Session.QueryCreatedObject(decoy)!.Prototype, "the load keeps it");
        var from = world.SpellCaster.Log.Count;
        Kill(world, decoy);
        world.Frames(100);
        CollectionAssert.Contains(Hurt(world, from), watcher, "and its charge");
        Assert.AreEqual((OwnPrototypes.ExplosiveDecoySpent, 0), (world.Session.QueryCreatedObject(decoy)!.Prototype, Grenades(world)));
    }

    /// <summary>The hero, an enemy and nobody at all: the charge goes off once, hurts those around but not the hero and his follower (the grenade's area leaves the thrower's party out, ledger TA7), and the grenade is not left behind; raised and killed again it is an ordinary body.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, SessionSpellCaster.Hero), DataRow(RuleMode.Original, SessionSpellCaster.Hero), DataRow(RuleMode.Steamwoven, "beside"), DataRow(RuleMode.Original, "beside"), DataRow(RuleMode.Steamwoven, null)]
    public void Destroyed_it_explodes_once_whoever_killed_it(RuleMode mode, string? killer)
    {
        if (World(mode) is not { } world) return;
        using var _ = world;
        var beside = Make(world, Clockwork, Beside(world, 3));
        var decoy = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        var follower = Make(world, Clockwork, Beside(world, 1));
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.ForceJoinLeader(world.Session.Version, follower, SessionSpellCaster.Hero).Disposition);
        var full = HitPoints(world, beside);
        var from = world.SpellCaster.Log.Count;
        Kill(world, decoy, killer == "beside" ? beside : killer);
        world.Frames(100);
        var hurt = Hurt(world, from);
        Console.WriteLine($"{mode} killer={killer ?? "none"} hurt={string.Join(",", hurt)} beside {full} -> {HitPoints(world, beside)}");
        Assert.IsTrue(HitPoints(world, beside) < full, "the blast hurts what stands beside it");
        CollectionAssert.DoesNotContain(hurt, SessionSpellCaster.Hero, "not the hero two tiles away");
        CollectionAssert.DoesNotContain(hurt, follower, "nor his follower beside it");
        Assert.AreEqual((OwnPrototypes.ExplosiveDecoySpent, 0), (world.Session.QueryCreatedObject(decoy)!.Prototype, Grenades(world)));

        world.Session.Heal(world.Session.Version, Life(world, decoy), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        Assert.IsFalse(world.Session.QueryNpcDeadByLife(decoy), "raised");
        from = world.SpellCaster.Log.Count;
        Kill(world, decoy);
        world.Frames(100);
        Assert.AreEqual(0, Hurt(world, from).Length, "no second blast");
    }

    /// <summary>A decoy moved from the tile it was made on (a push) goes off where it stands: what is beside its new place is hurt, what is beside the old one is not.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Moved_it_explodes_where_it_stands()
    {
        if (World(RuleMode.Steamwoven) is not { } world) return;
        using var _ = world;
        var old = Make(world, Clockwork, Beside(world, 1));
        var decoy = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        var near = Make(world, Clockwork, Beside(world, 7));
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.RecordNpcPlace(world.Session.Version, new SessionMapId(world.MapNumber), decoy, Beside(world, 6), NeighborDirection.XPlus).Disposition);
        var from = world.SpellCaster.Log.Count;
        Kill(world, decoy);
        world.Frames(100);
        var hurt = Hurt(world, from);
        CollectionAssert.Contains(hurt, near);
        CollectionAssert.DoesNotContain(hurt, old);
    }

    /// <summary>Disintegrate kills before it takes the body away, so the charge goes off; a creature a script takes away without a death holds its charge to the end.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Disintegrated_it_explodes_and_taken_away_without_a_death_it_does_not(RuleMode mode)
    {
        const int Disintegrate = 34;
        if (World(mode) is not { } world) return;
        using var _ = world;
        var beside = Make(world, Clockwork, Beside(world, 3));
        var decoy = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        var from = world.SpellCaster.Log.Count;
        StringAssert.StartsWith(world.Ai.ScriptCast(null, decoy, Disintegrate, free: true, unresistable: true), "cast");
        world.Frames(300);
        CollectionAssert.Contains(Hurt(world, from), beside, $"dead={world.Session.QueryNpcDead(decoy)} casting={world.HeroCasting} " + string.Join(" ", world.SpellCaster.Log.Skip(from).Select(e => $"{e.Kind}:{e.Object}:{e.Value}")));
        Assert.AreEqual(0, Grenades(world));

        var second = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        from = world.SpellCaster.Log.Count;
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, second).Disposition);
        world.Frames(100);
        Assert.AreEqual((0, 0), (Hurt(world, from).Length, Grenades(world)));
    }

    /// <summary>A chain: the first blast kills the second decoy, whose own follows; it ends, with nothing left on the ground.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_blast_of_one_decoy_sets_off_the_next_and_the_chain_ends()
    {
        if (World(RuleMode.Steamwoven) is not { } world) return;
        using var _ = world;
        var decoys = Enumerable.Range(2, 3).Select(dx => Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, dx))).ToArray();
        foreach (var decoy in decoys.Skip(1))
            world.Session.ApplyDamage(world.Session.Version, Life(world, decoy), new LifeDamage { HitPoints = HitPoints(world, decoy) - 1 }, new SessionDamageParties(null, null));
        Kill(world, decoys[0]);
        world.Frames(100);
        CollectionAssert.AreEqual(decoys.Select(_ => OwnPrototypes.ExplosiveDecoySpent).ToArray(), decoys.Select(d => world.Session.QueryCreatedObject(d)!.Prototype).ToArray(), "all three went off");
        Assert.AreEqual(0, Grenades(world));
    }

    /// <summary>A save between the death and the blast: the dead creature still holds its charge, and it goes off after the load.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_save_between_the_death_and_the_blast_keeps_the_blast()
    {
        if (World(RuleMode.Steamwoven) is not { } world) return;
        using var _ = world;
        var beside = Make(world, Clockwork, Beside(world, 3));
        var decoy = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        world.SpellCaster.DeathCharges = null;
        Kill(world, decoy);
        Assert.AreEqual((OwnPrototypes.ExplosiveDecoy, 0), (world.Session.QueryCreatedObject(decoy)!.Prototype, Grenades(world)), "dead, not gone off, and no grenade lies there");
        world.SaveAndLoad();
        world.StartAi();
        var full = HitPoints(world, beside);
        world.Frames(100);
        Assert.IsTrue(HitPoints(world, beside) < full, "it goes off after the load");
        Assert.AreEqual((OwnPrototypes.ExplosiveDecoySpent, 0), (world.Session.QueryCreatedObject(decoy)!.Prototype, Grenades(world)));
    }

    /// <summary>A refused spell run (no spell record answers) leaves no grenade to pick up, and a dead hero owns no blast.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Nothing_is_left_behind_without_a_spell_run_and_a_dead_hero_owns_no_blast()
    {
        if (World(RuleMode.Steamwoven) is not { } world) return;
        using var _ = world;
        var spells = new List<(string Item, string Holder)>();
        var inner = world.SpellCaster.ItemTriggers;
        world.SpellCaster.ItemTriggers = new NoTriggers(spells);
        var decoy = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 2));
        Kill(world, decoy);
        Assert.AreEqual((1, SessionSpellCaster.Hero, 0), (spells.Count, spells[0].Holder, Grenades(world)), "asked once for the hero, refused, and the grenade is gone");
        world.Session.ApplyDamage(world.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 10_000 }, new SessionDamageParties(null, null));
        var second = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 3));
        Kill(world, second, null);
        Assert.AreEqual((2, second, 0), (spells.Count, spells[1].Holder, Grenades(world)), "the creature answers for itself");
        world.SpellCaster.ItemTriggers = inner;
        var third = Make(world, OwnPrototypes.ExplosiveDecoy, Beside(world, 4));
        Kill(world, third, null);
        Assert.AreEqual((OwnPrototypes.ExplosiveDecoySpent, 0), (world.Session.QueryCreatedObject(third)!.Prototype, Grenades(world)), "and the real run of it does not fail");
    }

    // An executor that starts nothing and notes what it was asked.
    private sealed class NoTriggers(List<(string Item, string Holder)> asked) : ISessionItemTriggers
    {
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, Arcanum.Simulation.Magic.SpellLocation tile = default, string? runOther = null)
        {
            asked.Add((item, holder));
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }
}
