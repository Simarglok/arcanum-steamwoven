using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4420 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the retired windowed smoke stage <c>ai-react</c> (ARC-DEV-264, B08, smoke plan SM06), headless over the kit's
/// world on the town sector. The hero casts an aggressive single-target damage spell with a missile at a calm animal from the longest distance the spell's Range and a clear line of fire allow. The pass
/// rule is the executable's (docs/research/npc-ai-hostility.md section 7.7): the spell's notice (0x453EE0) runs the attack event on the target before the damage, so the animal takes COMBAT_FOCUS on
/// the hero at the hit, acts at once (0x4B52FC) or at its next tick, and the bystanders the witness rule (0x4A9F10) sends fleeing from the hero reach the setter with FLEE. The weapon pane, cursor and
/// click of the retired stage stay with the stage <c>cast</c>.
/// </summary>
[TestClass]
public sealed class QuestScenarioAiReactRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);
    internal const int TrapPrototype = 15100;

    private sealed record Npc(string Entity, AreaObjectRecord Row, SessionCritterCombatBuild Build);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    [TestMethod, TestCategory("RealData")]
    public void An_aggressive_spell_from_range_focuses_the_animal_on_the_hero_and_sends_the_witnesses_fleeing()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.UseSpells();
        world.StartAi();
        var session = world.Session;

        // The weakest aggressive single-target damage spell with a missile (so that a wolf survives the hit).
        var spell = world.SpellRecords.Where(r => r is not null && r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled && ((int)r.Data.Info & (int)SpellInfo.Aggressive) != 0
                && r.Areas is { Length: > 0 } && (r.Areas[0].Targets & 0x4) != 0 && (r.Areas[0].Targets & 0x10) == 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && world.MissileArt(r.Data.Number) is not null
                && r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage && c.Damage!.Maximum > 0))
            .OrderBy(r => r.Of(SpellRunAction.Begin).Where(c => c.Type == SpellComponentType.Damage).Max(c => c.Damage!.Maximum)).ThenBy(r => r.Data.Number).First();

        var all = session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.Scope == AreaScope.Core && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => new Npc(c.Entity, c.Row, world.Combat.Build(session, world.MapNumber, c.Entity))).ToArray();
        var noise = AwarenessRules.NoiseRadius(Loudness.Normal);
        // ARC-DEV-1577: the animals with the most NPCs within the noise radius that are not animals first (a human does not protect an animal victim), then the most hit points (the hit must leave one standing).
        int NotAnimalNear(Npc victim) => all.Count(b => b.Entity != victim.Entity && b.Build.Combat is not { Monstrous: true } && Distance(CellOf(b.Row), CellOf(victim.Row)) <= noise);
        var animals = all.Where(c => c.Build.Combat is { Monstrous: true } && session.QueryCompanion(c.Entity).Standing == CompanionStanding.Free)
            .OrderByDescending(NotAnimalNear).ThenByDescending(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(animals.Length > 0, "the town sector has an animal");

        // A made item (the trap of the item-aim scenario) is lent the spell (the hero cannot learn its college), as the retired stage lent the wielded kit weapon.
        var wielded = world.Give(TrapPrototype);
        world.LentItemSpells[wielded] = new(wielded, SessionSpellCaster.Hero, 14, [spell.Data.Number, 10000, 10000, 10000, 10000], -1, 1, ItemSpellPaneRules.IdentifiedFlag);

        Npc? chosen = null; var distance = 0;
        foreach (var wanted in new[] { 16, 14, 12, 10, 8, 6, 4 }.Where(d => d <= Math.Max(spell.Data.Range, 4)))
        {
            foreach (var animal in animals)
            {
                var at = CellOf(animal.Row);
                foreach (var start in new CellCoord[] { new(at.X + wanted, at.Y), new(at.X - wanted, at.Y), new(at.X, at.Y + wanted), new(at.X, at.Y - wanted), new(at.X + wanted, at.Y + wanted), new(at.X - wanted, at.Y - wanted), new(at.X + wanted, at.Y - wanted), new(at.X - wanted, at.Y + wanted) })
                {
                    if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                    world.Frames(1);
                    // ARC-DEV-1660: the cast refuses without a line of fire (spell.mes 604, 0x456BC0).
                    if (world.LineOfFireNow() is not { } lines) continue;
                    var trace = LineOfFireRules.Trace(world.HeroCell, 0, 0, at, lines, session.Rules.Combat);
                    if (trace.LineFailed || trace.Cost >= LineOfFireRules.ClearShotCover || trace.Blocker is { } blocker && blocker.Key != animal.Row.Key) continue;
                    // The place is one where the witness rule has somebody to send away (the rule is read, as the retired stage read it before the hit).
                    if (!all.Any(b => b.Entity != animal.Entity && world.Ai.Tile(b.Entity) is { } there && (Distance(there, at) <= noise || Distance(there, world.HeroCell) <= noise)
                            && session.QueryDanger(b.Entity).State == DangerState.None
                            && HostilityRules.Witness(world.Ai, b.Entity, AiSchedulerRules.Pc, animal.Entity, Loudness.Normal).Response == WitnessResponse.FleeFromAttacker)) continue;
                    chosen = animal; distance = wanted;
                    break;
                }
                if (chosen is not null) break;
            }
            if (chosen is not null) break;
        }
        Assert.IsNotNull(chosen, "an animal the hero can stand four or more cells from and shoot at with a clear line of fire");
        var entity = chosen.Entity;
        var host = world.Ai;
        Assert.IsNotNull(session.QueryAiTick(entity), "the animal has its AI tick");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        session.Heal(session.Version, chosen.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        Assert.AreEqual(DangerState.None, session.QueryDanger(entity).State, "the animal starts calm");

        var caster = world.SpellCaster;
        var logStart = caster.Log.Count;
        var castDistance = Distance(host.Tile(entity)!.Value, world.HeroCell);
        var cast = world.HeroCast(spell.Data.Number, entity, SpellLocation.None, wielded);
        Assert.IsTrue(cast.Started, "the cast started: " + cast.Why);

        // Until the damage lands. ARC-AI-1514 (VBG3, 0x4A9F10): the NPCs the witness rule sends fleeing from the hero are read on each frame before the hit, as the noise is raised at the hit itself.
        var fleeing = new Dictionary<string, string?>(StringComparer.Ordinal);
        var hit = false;
        for (var frame = 0; frame < 1200 && !hit; frame++)
        {
            fleeing.Clear();
            if (host.Tile(entity) is { } victimTile)
                foreach (var other in all.Select(b => b.Entity).Where(e => e != entity))
                    if (host.Tile(other) is { } there && (Distance(there, victimTile) <= noise || Distance(there, world.HeroCell) <= noise) && session.QueryDanger(other).State == DangerState.None
                        && HostilityRules.Witness(host, other, AiSchedulerRules.Pc, entity, Loudness.Normal).Response == WitnessResponse.FleeFromAttacker)
                        fleeing[other] = host.TraceOf(other)?.Setter;
            world.Frames(1);
            hit = caster.Log.Skip(logStart).Any(e => e.Kind is SpellCastEventKind.Damaged or SpellCastEventKind.Resisted && e.Object == entity);
        }
        Assert.IsTrue(hit, "the spell's damage landed within 1200 frames: " + string.Join(",", caster.Log.Skip(logStart).Select(e => e.Kind)));
        Assert.IsFalse(caster.Log.Skip(logStart).Any(e => e.Object == entity && e.Kind == SpellCastEventKind.Resisted), "the animal did not resist (a resisted spell tells the AI nothing, 0x4510F0)");
        Assert.IsTrue(session.QueryLife(chosen.Build.Combat!.Target).View is { Status.IsActive: true }, "the spell left the animal standing");

        var danger = session.QueryDanger(entity);
        var atHit = host.Tile(entity)!.Value; var heroCell = world.HeroCell;
        var struck = host.TraceOf(entity)?.Struck;
        var notice = fleeing.Keys.ToDictionary(k => k, k => host.TraceOf(k)?.Setter, StringComparer.Ordinal);
        var gameStart = session.QueryClockSnapshot().GameTimestampMs;
        var reacted = false;
        // ARC-WORLD-5468: the animal is a chicken, which runs a tile in about a second of its own (short) stride; the game clock runs eight times the real one, so two tiles take some 18 game seconds.
        for (var frame = 0; frame < 6000 && session.QueryClockSnapshot().GameTimestampMs - gameStart < 40_000 && !reacted; frame++)
        {
            world.Frames(1);
            reacted = host.RunOf(entity)?.Top.Goal == GoalType.AttemptAttack || host.TraceOf(entity)?.Hit is not null
                || host.Tile(entity) is { } now && Distance(now, heroCell) + 2 <= Distance(atHit, heroCell);
        }
        Console.WriteLine($"ai-react spell={spell.Data.Number} range={spell.Data.Range} distance={castDistance} (asked {distance}) danger={danger.State}/{danger.Focus} struck={struck} witnesses={fleeing.Count} reacted={reacted}");
        Assert.IsTrue(fleeing.Count > 0, $"a bystander within {noise} tiles is sent fleeing by the witness rule");
        Assert.IsTrue(fleeing.All(w => notice[w.Key] is { } now && now != w.Value && now.StartsWith($"{DangerState.Flee} {AiSchedulerRules.Pc} ", StringComparison.Ordinal)),
            "every bystander of the witness rule's flight reached the setter with FLEE: " + string.Join(",", notice.Select(n => n.Value)));
        Assert.IsTrue(danger.State == DangerState.CombatFocus && danger.Focus == SessionCombatant.Hero, $"the animal took COMBAT_FOCUS on the hero at the hit from {castDistance} cells: {danger.State} on {danger.Focus}");
        Assert.IsNotNull(struck, "the damage step ran the animal's AI pass at once (0x4B52FC)");
        Assert.IsTrue(reacted, "the animal came two or more cells toward the hero or attacked within forty seconds of game time");
    }
}
