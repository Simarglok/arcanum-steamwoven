using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-SCRIPT-2323 (ledger KV1-KV6) opt-in (DAT_ROOT): the installed detonator (prototype 15195, use script 29019) and plastique (15194, name 5699) on the installed technology record 176: its use casts the
// explosion at each plastique lying in the vicinity and destroys it. Numbers only.
[TestClass]
public sealed class AreaDetonatorOriginalTests
{
    private const int Detonator = 15195, Plastique = 15194, Explosion = 176, UseScript = 29019;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(false, 0, true)]
    [DataRow(false, 200, false)]
    [DataRow(true, 0, true)]
    [DataRow(true, 200, false)]
    public void The_installed_detonator_sets_off_the_plastique_around_its_centre(bool original, int walked, bool goesOff)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in detonator check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaMadeItemMovesOriginalTests.LoadAt(root, 90336, 84124);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var data = AreaSpellsPage.LoadData(Path.Combine(root, "modules", "Arcanum.dat"), Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Data ?? throw new AssertFailedException("spell data");
        var records = Enumerable.Range(0, SpellRecord.Count).Select(n => SessionSpellRecords.Translate(data.Records[n])!).ToArray();
        var dropped = session.QueryActor().Cell;
        var hero = dropped;
        var spellMap = new AreaSpellCastMap(session, snapshot.RuntimeMap, result.AreaStepSnapshot!, snapshot.Objects, combat, () => hero,
            () => new AreaLineOfFire(result.AreaStepSnapshot!, snapshot.Objects, new HashSet<Arcanum.Data.Area.AreaObjectKey>(), new Dictionary<CellCoord, Arcanum.Data.Area.AreaObjectRecord>(), _ => false, _ => false, _ => null),
            placed: () => new Dictionary<Arcanum.Data.Area.AreaObjectKey, (long X, long Y)?>());
        var events = new AreaEventWorld(() => combat, () => null);
        var caster = new SessionSpellCaster(session, n => n is >= 0 and < SpellRecord.Count ? records[n] : null, spellMap, events);
        var casts = new List<(string? Caster, string Target, int Spell, SpellCastAttemptOutcome Outcome, int? Run)>();
        var shown = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [build.Map!], content,
            AreaScriptEmptyWorld.World with { PcCell = () => hero, Item = prototypes.Item,
                ScriptCast = (by, target, spell, free, unresistable) =>
                {
                    var cast = caster.CastByScript(by, spell, target, free, unresistable);
                    casts.Add((by, target, spell, cast.Outcome, cast.RunId));
                    return cast.Outcome.ToString();
                } });
        inventory.ShownScripts = () => shown;
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);

        string Make(int prototype)
        {
            var made = session.CreateItemForHero(session.Version, prototypes.Item(prototype)!.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
            shown.ApplyItemScriptHandUps();
            return made.Item!;
        }
        void Drop(string item, int prototype)
        {
            Assert.AreEqual(GameSessionFailure.None, session.DropHeroItem(session.Version, item, new(prototypes.Item(prototype)!.Kind, false, []), inventory.ItemScripts(session)).Failure, "drop");
            shown.ApplyItemScriptHandUps();
        }

        // Line 0 of 29019 assigns the user to the attachee, so the scan is centred on the hero, wherever the detonator was last dropped.
        var detonator = Make(Detonator);
        Drop(detonator, Detonator);
        Assert.AreEqual(GameSessionFailure.None, session.PickUpItem(session.Version, detonator, inventory.InsertCheck, inventory.ItemScripts(session)).Failure, "pickup");
        // One charge: two items dropped on one tile become a junk pile, whose items are in an inventory and are not listed.
        var charge = Make(Plastique);
        Drop(charge, Plastique);
        hero = new CellCoord(dropped.X + walked, dropped.Y);

        var used = shown.RunItemUse(snapshot.RuntimeMap, detonator, original ? ScrRuleProfile.Original : ScrRuleProfile.Steamwoven);

        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, (int?)UseScript), (used.Outcome, used.Run?.Script), used.Detail);
        Assert.AreEqual(goesOff, session.IsItemDestroyed(charge), "the plastique is gone");
        Assert.IsFalse(session.IsItemDestroyed(detonator), "the detonator stays");
        CollectionAssert.AreEqual(goesOff ? new[] { ((string?)null, charge, Explosion, SpellCastAttemptOutcome.Started) } : [],
            casts.Select(cast => (cast.Caster, cast.Target, cast.Spell, cast.Outcome)).ToArray(), "the explosion at the plastique");
        if (!goesOff) return;
        // The run's BEGIN comes as an event: the explosion at the plastique's tile damages the hero standing there.
        var health = session.QueryHeroLife()!.Status;
        var pump = new FrameStep(session, events, spells: () => caster);
        for (var frame = 0; frame < 200; frame++) pump.AdvanceGame(8 * 50);
        if (walked == 0) Assert.AreNotEqual(health, session.QueryHeroLife()!.Status, "the hero beside the plastique is hurt");
    }
}
