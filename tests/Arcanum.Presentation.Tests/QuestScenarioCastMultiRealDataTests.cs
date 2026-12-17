using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4421 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the retired windowed smoke stage <c>cast-multi</c> (ARC-DEV-250, B12), headless over the kit's world in the elven ruins. A
/// damage spell that hits every critter within its radius of the target is cast from a made item at one of three animals standing within that radius of it; the AI moves them, and the hits are read from the cast
/// host's log: every animal hit is hit once and gets an effect of its own, an animal not hit gets none, and at least two are hit. The cast takes the casting goal shared with the viewer.
/// </summary>
[TestClass]
public sealed class QuestScenarioCastMultiRealDataTests
{
    private const string Ruins = "elven ruins";
    // The unit's made item: the trap of the item-aim scenario, lent the spell (the hero cannot learn its college).
    private const int TrapPrototype = QuestScenarioAiReactRealDataTests.TrapPrototype;

    private sealed record Npc(string Entity, AreaObjectRecord Row, SessionCritterCombatBuild Build);

    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod, TestCategory("RealData")]
    public void A_radius_spell_with_a_missile_hits_every_animal_it_reaches_once()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Ruins, QuestWorld.MapStart(root, Ruins));
        world.UseSpells();
        world.StartAi();
        var session = world.Session;

        // The lowest-rank damage spell with a missile whose BEGIN area is an object with a radius of two or more.
        var spell = world.SpellRecords.Where(r => r is not null && r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled && r.Areas is { Length: > 0 }
                && (r.Areas[0].Targets & 0x14) == 0x14 && r.Areas[0].Radius >= 2 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && world.MissileArt(r.Data.Number) is not null
                && r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage && c.Damage!.Maximum > 0))
            .OrderBy(r => r.Data.Number % SpellRecord.Ranks).ThenBy(r => r.Data.Number).First();
        var radius = spell.Areas[0].Radius;

        var npcs = session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            // ARC-BUG-1502: an NPC the map data keeps off (slot 18 flag 0x2), or a script switched off or destroyed, is neither drawn nor picked, so it is no cast target.
            .Where(c => c.Held && !AreaUseScriptHost.NpcOff(session, world.MapNumber, c.Entity, c.Row.EffectiveFields.FirstOrDefault(f => f.Slot == 18) is { Presence: AreaPresence.Value, Number: { } flags } ? flags : 0)
                && !AreaUseScriptHost.Destroyed(session, world.MapNumber, c.Entity) && c.Row.Scope == AreaScope.Core && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => new Npc(c.Entity, c.Row, world.Combat.Build(session, world.MapNumber, c.Entity))).Where(c => c.Build.Combat is not null)
            .OrderBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        // The target and two animals within the radius of it.
        Npc[]? group = null;
        foreach (var target in npcs)
        {
            var near = npcs.Where(n => n != target && Distance(CellOf(n.Row), CellOf(target.Row)) <= radius)
                .OrderBy(n => Distance(CellOf(n.Row), CellOf(target.Row))).ThenBy(n => n.Entity, StringComparer.Ordinal).ToArray();
            if (near.Length >= 2) { group = [target, near[0], near[1]]; break; }
        }
        Assert.IsNotNull(group, $"three NPCs within {radius} cells of one of them among {npcs.Length}");

        // A cell three or four cells from the target the hero can stand on and shoot from.
        var at = CellOf(group[0].Row);
        var placed = false;
        foreach (var wanted in new[] { 4, 3 })
        {
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            {
                var start = new CellCoord(at.X + dx * wanted, at.Y + dy * wanted);
                if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                world.Frames(1);
                if (world.LineOfFireNow() is not { } lines) continue;
                var trace = LineOfFireRules.Trace(world.HeroCell, 0, 0, at, lines, session.Rules.Combat);
                if (trace.LineFailed || trace.Cost >= LineOfFireRules.ClearShotCover || trace.Blocker is { } blocker && blocker.Key != group[0].Row.Key) continue;
                placed = true;
                break;
            }
            if (placed) break;
        }
        Assert.IsTrue(placed, "a cell three or four cells from the target the hero can stand on and see it from");
        var host = world.Ai;
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        foreach (var member in group) session.Heal(session.Version, member.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        var item = world.Give(TrapPrototype);
        world.LentItemSpells[item] = new(item, SessionSpellCaster.Hero, 14, [spell.Data.Number, 10000, 10000, 10000, 10000], -1, 1, ItemSpellPaneRules.IdentifiedFlag);

        var lastTile = new Dictionary<string, CellCoord>();
        // An animal killed at the hit may lose its tile: the last known one stands.
        CellCoord TileOf(string entity) => host.Tile(entity) is { } tile ? lastTile[entity] = tile : lastTile[entity];
        var mine = group.Select(n => n.Entity).ToArray();
        var clicked = mine.Select(TileOf).ToArray();
        var caster = world.SpellCaster;
        var logStart = caster.Log.Count;
        // The click on the animal's body goes through the cursor's picker (0x4F28A0) with the cursor's mask, as the viewer's: from this range it may answer the tile, not the object.
        var mask = SpellUiRules.TargetingMask(spell.Areas[0].Targets, spell.Resist.Aggressive, altHeld: false);
        var pick = caster.PickTarget(SessionSpellCaster.Hero, spell.Data.Number, mask, mine[0], new SpellLocation((uint)clicked[0].X, (uint)clicked[0].Y));
        Assert.IsTrue(pick.Test.Passes, "the pick passes the area test");
        var cast = world.HeroCast(spell.Data.Number, pick.Object?.Id, pick.Tile, item);
        Assert.IsTrue(cast.Started, "the cast started: " + cast.Why);

        CellCoord[]? atHit = null;
        for (var frame = 0; frame < 1200 && atHit is null; frame++)
        {
            world.Frames(1);
            foreach (var entity in mine) TileOf(entity);
            if (caster.Log.Skip(logStart).Any(e => e.Kind is SpellCastEventKind.Damaged or SpellCastEventKind.Resisted && e.Object is { } o && mine.Contains(o))) atHit = mine.Select(TileOf).ToArray();
        }
        Assert.IsNotNull(atHit, "the spell's damage landed within 1200 frames: " + string.Join(",", caster.Log.Skip(logStart).Select(e => e.Kind)));
        world.Frames(40);
        var log = caster.Log.Skip(logStart).ToArray();
        int Hits(string entity) => log.Count(e => e.Kind is SpellCastEventKind.Damaged or SpellCastEventKind.Resisted && e.Object == entity);
        int Effects(string entity) => log.Count(e => e.Kind == SpellCastEventKind.EyeCandyAdded && e.Object == entity);
        // The area's centre is the cast's: the picked tile, or the picked object where it stands at the hit.
        var centre = pick.Object is null ? clicked[0] : atHit[0];
        var inReach = atHit.Count(t => Distance(centre, t) <= radius);
        var moved = Enumerable.Range(0, 3).Count(i => clicked[i] != atHit[i]);
        Console.WriteLine($"cast-multi tiles {string.Join(" ", Enumerable.Range(0, 3).Select(i => $"{clicked[i].X},{clicked[i].Y}->{atHit[i].X},{atHit[i].Y}"))}");
        Console.WriteLine($"cast-multi spell={spell.Data.Number} radius={radius} picked={(pick.Object is null ? "tile " + pick.Tile.X + "," + pick.Tile.Y : "object")} inReach={inReach} moved={moved} hits={string.Join("/", mine.Select(Hits))} effects={string.Join("/", mine.Select(Effects))}");
        Assert.IsTrue(inReach >= 2, $"two of the three animals stood within {radius} cells of the cast's centre at the hit: {inReach}");
        Assert.IsTrue(moved >= 1, "an animal had moved between the cast and the hit");
        foreach (var entity in mine)
        {
            Assert.IsTrue(Hits(entity) <= 1, $"{entity} was hit {Hits(entity)} times by one cast");
            if (Hits(entity) == 1) Assert.IsTrue(Effects(entity) >= 1, entity + " was hit but has no effect on it");
            else Assert.AreEqual(0, Effects(entity), entity + " was not hit but has an effect on it");
        }
        Assert.IsTrue(Hits(mine[0]) == 1 && Effects(mine[0]) >= 1, "the target was hit once with an effect on it");
        Assert.IsTrue(mine.Count(e => Hits(e) == 1) >= 2, "a multi-target spell hits at least two");
        Assert.IsFalse(world.HeroCasting, "the hero's casting goal ended");
        Assert.AreEqual(0, world.MissilesInFlight, "the missile landed");
    }
}
