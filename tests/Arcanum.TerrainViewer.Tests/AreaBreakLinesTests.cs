using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4548: the lines a container's break printed (its items' remove-item scripts) reach what the viewer shows after the hero's attack, a spell's or script's damage and an NPC's strike. An invented chest of one ring whose
/// remove-item script prints one line, no original data.
/// </summary>
[TestClass]
public sealed class AreaBreakLinesTests
{
    private const string Chest = "chest";
    private static readonly CellCoord ChestCell = new(61, 14);
    private static readonly SessionMapId ChestMap = new(1);

    private static AreaObjectRecord ChestRow() => new(new(new string('a', 64), 1, AreaSourceKind.Static, 1, 6, 600L, new string('e', 64), 100), 0, 1, 9999, "p", "p", "r", "s", AreaScope.Core, null,
        ChestCell.X, ChestCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static SessionObjectTarget Target() => new(ChestMap, Chest, new SessionObjectBaseline
    {
        Kind = DamageableObjectKind.Container, Points = 1, Material = ObjectMaterial.Cloth, Cell = ChestCell,
        Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
    });

    // The shown map's session with the chest and its ring, over a host that runs the ring's remove-item script (a break walks its items at their lines on the hero's map only).
    private static AreaAiHostRebindTests.Fixture Stocked(GameSessionLimits? limits = null)
    {
        var ring = new SessionItemFacts(new(SessionItemType.Generic, 15199, 5600, 100), 5, 0, 0, null, [SessionScriptPoint.RemoveItem]);
        var f = AreaAiHostRebindTests.Open(extra: (new SessionSeedHolder(Chest, SessionHolderKind.Container, false, false, [], ["ring"]), new SessionSeedItem("ring", ring, null), ChestRow(),
            ChestRow() with { Key = ChestRow().Key with { SourceIndex = 7, ObjectIdSha256 = new string('d', 64) } }), limits: limits);
        var scripts = new AreaWorldObjectScriptTests.RemoveLineHost();
        f.Session.AttachObjectBreakScripts(() => scripts);
        return f;
    }

    private static void AssertLine(IReadOnlyList<SessionScriptMessage> lines) =>
        CollectionAssert.AreEqual(new[] { "line" }, AreaScriptMessages.MessageEntries(lines).Select(entry => entry.Title).ToArray(), "the break's line is the window's entry");

    [TestMethod]
    public void The_heros_attack_that_breaks_a_container_gives_its_lines_to_the_window()
    {
        using var f = Stocked();
        var target = new AreaObjectAttackTarget(Chest, ChestRow(), DamageableObjectKind.Container, Target(), null, null, null);
        SessionObjectAttackResult? broke = null;
        for (var swing = 0; swing < 100 && broke is null; swing++)
        {
            var result = f.Session.AttackObject(f.Session.Version, target.Attack(1, null, null));
            if (result.Object?.Broken == true) broke = result;
        }
        Assert.IsNotNull(broke, "the chest broke");
        AssertLine(broke.BreakMessages);
    }

    [TestMethod]
    public void A_spell_or_script_damage_that_breaks_a_container_queues_its_lines_with_the_hit()
    {
        using var f = Stocked();
        var row = ChestRow();
        var map = new AreaSpellCastMap(f.Session, 1, AreaAiHostRebindTests.Sector(0, 0), [row], f.Combat, () => null, () => null,
            objects: _ => new AreaObjectAttackTarget(Chest, row, DamageableObjectKind.Container, Target(), null, null, null));

        Assert.IsTrue(map.DamageObject(map.Id(row), new AttackDamage(DamageRecipient.Target, DamageByType.Zero, DamageByType.Zero, 100, 0, 0, DamageMultiplier.None, false,
            CriticalHitEffects.None, CriticalMissEffects.None, false, DamagePrevention.None)));

        var hit = map.TakeObjectHits().Single();
        Assert.IsTrue(hit.Hit.Broken);
        AssertLine(hit.Messages);
    }

    // ARC-SCRIPT-4670: a chest with flag 0x200 whose never-run generation makes two items: the break's regeneration prints (the clear's remove-item run of the ring, then the made items' get runs) before its spill walk is checked.
    private sealed class RegeneratingWorld(ISessionItemScriptHost scripts) : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => new(RestockHolderKind.Container, 5, false, false, RestockRules.GeneratedOnceFlag, false);
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Read, new(0, 0, [new RestockLine(100, 1), new RestockLine(100, 1)]));
        public SessionRestockItem? RestockItem(int basicPrototype) => new(new(SessionItemType.Generic, 9101, 2301, 32301));
        public SessionItemKind RestockPileKind => SessionHeroGrid.GoldKind;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => _ => SessionInsertVerdict.Accepted;
        public SessionGeneratedOnceFacts? GeneratedOnceFacts(SessionMapId map, string container) => new(ChestCell.X, "chest"u8.ToArray());
        public bool RestockReady => true;
        public ISessionItemScriptHost? ItemScriptHost => scripts;
        public ISessionItemScriptHost? ItemScripts(SessionMapId map) => scripts;
    }

    [TestMethod]
    public void A_spell_or_script_damage_whose_break_is_refused_after_printing_queues_the_lines_alone()
    {
        // Only one created item fits the session and the break would lay two, so the spill walk refuses the break (BudgetExceeded) after the regeneration ran.
        using var f = Stocked(new GameSessionLimits(maxCreatedItems: 1));
        var scripts = new AreaWorldObjectScriptTests.RemoveLineHost { GetScript = 705 };
        f.Session.AttachObjectBreakScripts(() => scripts);
        f.Session.AttachItemScripts(prototype => prototype == 9101 ? [new SessionPrototypeScript(SessionScriptPoint.Get, 705, 0, 0)] : null);
        f.Session.GenerateOnceWorld = () => new RegeneratingWorld(scripts);
        var row = ChestRow();
        var map = new AreaSpellCastMap(f.Session, 1, AreaAiHostRebindTests.Sector(0, 0), [row], f.Combat, () => null, () => null,
            objects: _ => new AreaObjectAttackTarget(Chest, row, DamageableObjectKind.Container, Target(), null, null, null));

        Assert.IsFalse(map.DamageObject(map.Id(row), new AttackDamage(DamageRecipient.Target, DamageByType.Zero, DamageByType.Zero, 100, 0, 0, DamageMultiplier.None, false,
            CriticalHitEffects.None, CriticalMissEffects.None, false, DamagePrevention.None)));

        Assert.AreEqual(SessionObjectCondition.Whole, f.Session.QueryObjectCondition(ChestMap, Chest, DamageableObjectKind.Container), "the break was refused");
        var hit = map.TakeObjectHits().Single();
        Assert.IsTrue(hit.WitnessOnly);
        Assert.IsFalse(hit.Hit.Broken);
        CollectionAssert.AreEqual(new[] { "line of 704", "line of 705", "line of 705" }, AreaScriptMessages.MessageEntries(hit.Messages).Select(entry => entry.Title).ToArray(), "the clear's line, then the made items'");
    }

    [TestMethod]
    public void An_npcs_strike_that_breaks_a_container_hands_its_lines_to_the_object_struck_call()
    {
        using var f = Stocked();
        var row = ChestRow();
        var target = new AreaObjectAttackTarget(Chest, row, DamageableObjectKind.Container, Target(), null, null, null);
        var struck = new List<SessionObjectAttackResult>();
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, new(2, 2)), new(f.B, f.RowB, new(60, 14))])
            with
            {
                ObjectFacts = id => id == Chest ? new AreaAiObjectFacts(1, ChestCell) : null, ObjectAttackTarget = id => id == Chest ? target : null,
                ObjectStruck = (_, _, _, result) => struck.Add(result),
            };
        var host = f.Build(scene);
        host.SpellAttacked(Chest, f.B);
        host.UpdateDanger(f.B);
        host.Perform(f.B);
        for (var frame = 0; frame < 400 && !struck.Any(result => result.Object?.Broken == true); frame++) host.Frames().AdvanceHost(50);

        Assert.IsTrue(struck.Count > 0, host.TraceOf(f.B)?.Hit);
        AssertLine(struck.Single(result => result.BreakMessages.Count > 0).BreakMessages);
    }
}
