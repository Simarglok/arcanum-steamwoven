using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4421 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the retired windowed smoke stage <c>spell-end</c> (ARC-DEV-301), headless over the kit's world on the Crash Site. An NPC
/// casts a spell with a timed eye candy on the hero (the entangle, spell 51, first); the NPC's death (0x45DA20 → 0x459740: the runs it is the parent of end by event) and, after it is raised and casts again, its
/// loss of consciousness (0x45D5A0 → 0x457450: the runs it is the source of) end the run at once and remove its eye candy from the hero.
/// </summary>
[TestClass]
public sealed class QuestScenarioSpellEndRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    public void An_NPCs_death_and_knock_out_end_its_spell_runs_and_take_their_eye_candy_off_the_hero()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var candidates = session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => (c.Entity, c.Row, Build: world.Combat.Build(session, world.MapNumber, c.Entity)))
            .Where(c => c.Build.Combat is not null && world.Combat.Fields(world.MapNumber, c.Entity)?.Critter?.SpellTech.Take(SpellBookRules.Colleges).Any(rank => rank > 0) == true)
            .OrderByDescending(c => c.Build.Combat!.Level).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(candidates.Length > 0, "the Crash Site window holds an NPC with magick levels");
        var (entity, npcRow, build) = candidates[0];
        var npcLife = build.Combat!.Target;
        var targetCell = new CellCoord(checked((int)npcRow.WorldX!.Value), checked((int)npcRow.WorldY!.Value));
        // A standable cell 3..5 cells from the NPC.
        Assert.IsTrue(new[] { (4, 0), (-4, 0), (0, 4), (0, -4), (3, 0), (-3, 0), (0, 3), (0, -3), (5, 0), (-5, 0), (0, 5), (0, -5) }
            .Any(o => world.Actions.Place(new(targetCell.X + o.Item1, targetCell.Y + o.Item2))), "a standable cell a few cells from the NPC");
        world.Frames(1);
        var caster = world.SpellCaster;
        var host = world.Ai;
        host.HeroAttacked(entity);
        Assert.AreEqual(DangerState.CombatFocus, session.QueryDanger(entity).State, "the NPC fights the hero");

        // The spells whose BEGIN adds an eye candy, the entangle first (an instant one ends by itself and is passed over); a resisted cast ends at once, so the entangle is tried three times.
        var spells = world.SpellRecords.Where(r => r is not null && r.Data.Number < SpellRecord.CollegeSpells && r.Data.Enabled
                && r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.EyeCandy && c.EyeCandy is { Add: true }))
            .Select(r => r.Data.Number).OrderBy(n => n == 51 ? 0 : 1).ThenBy(n => n).Take(48).ToList();
        Assert.IsTrue(spells.Count > 0, "the data holds a spell that adds an eye candy");
        spells.InsertRange(0, [51, 51]);
        var notes = new List<string>();

        // The NPC casts spells until one starts a run of its own that begins and puts an eye candy on the hero.
        (int Spell, int Run, int Entries)? Cast()
        {
            foreach (var candidate in spells)
            {
                session.Heal(session.Version, npcLife, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                // A raised or woken NPC first gets up (its goal 63) and stands idle before it can cast.
                for (var idle = 0; idle < 900 && host.RunOf(entity) is not null; idle++) world.Frames(1);
                host.HeroAttacked(entity);
                var logStart = caster.Log.Count;
                host.PerformChoice(entity, new AiPassChoice(AiPassAction.Cast, candidate, 0, null, AiSchedulerRules.Pc));
                if (host.RunOf(entity)?.Bottom.SpellRun is not { } run || session.QuerySpellRuns()[run]?.Spell != candidate) { notes.Add($"{candidate}: no run ({host.TraceOf(entity)?.Cast})"); continue; }
                for (var frame = 0; frame < 1500; frame++)
                {
                    world.Frames(1);
                    if (session.QuerySpellRuns()[run] is not { Parent.Id: { } parent } r || parent != entity) break;
                    if (r.Action != SpellRunAction.Begin && caster.Log.Skip(logStart).Any(e => e.Kind == SpellCastEventKind.EyeCandyAdded && e.Run == run && (e.Object == AiSchedulerRules.Pc || e.Object == SessionSpellCaster.Hero)))
                        return (candidate, run, caster.Log.Skip(logStart).Count(e => e.Kind == SpellCastEventKind.EyeCandyAdded && e.Run == run));
                }
                notes.Add($"{candidate}: run {run} {session.QuerySpellRuns()[run]?.Action.ToString() ?? "gone"}");
                if (session.QuerySpellRuns()[run] is not null) caster.Act(new(SessionSpellRunActionKind.ForceEnd, run));
            }
            return null;
        }
        bool Ended(int run, int spell) => session.QuerySpellRuns()[run] is not { Parent.Id: { } p } r || p != entity || r.Spell != spell;

        // The end comes with the event (within ten frames of 50 ms), far from the spell's own duration, and removes the run's eye candy from the hero.
        void EndsBy(string why, (int Spell, int Run, int Entries) cast, Action kill)
        {
            var (spell, run, entries) = cast;
            var logAt = caster.Log.Count;
            kill();
            var frames = 0;
            for (; frames < 600 && !Ended(run, spell); frames++) world.Frames(1);
            var removed = caster.Log.Skip(logAt).Count(e => e.Kind == SpellCastEventKind.EyeCandyRemoved && e.Run == run);
            Console.WriteLine($"spell-end {why}: spell {spell} run {run} ended={Ended(run, spell)} after {frames} frames, eye candy entries removed={removed} of {entries}");
            Assert.IsTrue(Ended(run, spell), $"the NPC's {why} ended the run");
            Assert.IsTrue(frames <= 10, $"the end came with the {why}, not by the run's own expiry: {frames} frames");
            Assert.IsTrue(removed >= entries, $"the ended run removed its {entries} eye candy entries from the hero: {removed}");
        }

        var first = Cast();
        Assert.IsNotNull(first, "the NPC cast a spell that put an eye candy on the hero: " + string.Join(" | ", notes));
        Assert.AreEqual(entity, session.QuerySpellRuns()[first.Value.Run]?.Parent?.Id, "before the kill the run lives and the NPC is its parent");
        EndsBy("death", first.Value, () =>
        {
            var kill = session.ApplyDamage(session.Version, npcLife, new LifeDamage { HitPoints = 1_000_000 });
            Assert.IsTrue(kill.Outcome is { } killed && killed.Events.HasFlag(LifeEvents.Died), $"the lethal packet killed the NPC: {kill.Disposition} {kill.Failure}");
        });

        var second = Cast();
        Assert.IsNotNull(second, "the raised NPC cast again: " + string.Join(" | ", notes));
        var alive = session.QuerySpellRuns()[second.Value.Run];
        Assert.AreEqual(entity, alive?.Parent?.Id, "before the packet the NPC is the run's parent");
        Assert.AreEqual(entity, alive?.Source?.Id, "and its source");
        EndsBy("knock-out", second.Value, () =>
        {
            var outcome = session.ApplyDamage(session.Version, npcLife, new LifeDamage { Fatigue = 1_000_000 });
            Assert.IsTrue(outcome.Outcome is { } o && !o.Events.HasFlag(LifeEvents.Died), $"the fatigue packet left the NPC alive: {outcome.Disposition} {outcome.Failure}");
            Assert.IsTrue(session.QueryLife(npcLife).View is { Status.IsUnconscious: true }, "the NPC is unconscious: " + session.QueryLife(npcLife).View?.Status);
        });
    }
}
