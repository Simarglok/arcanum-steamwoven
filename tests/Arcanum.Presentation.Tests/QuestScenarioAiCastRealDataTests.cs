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
/// Opt-in ARC-DEV-4765 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the retired windowed smoke stage <c>ai-cast</c> (ARC-WORLD-102), headless over the kit's world on the Crash Site.
/// The NPC with the highest magick level, told of the hero's attack, chooses one of its spells and plays its casting goal; it casts a spell with a missile; a script casts for it and with no caster;
/// a script's damage and heal reach it, an object and a ground item; it drinks a healing potion at its heal step; and its casting goal saved in its play launches the same missile after a quick load.
/// </summary>
[TestClass]
public sealed class QuestScenarioAiCastRealDataTests
{
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private sealed record Npc(string Entity, AreaObjectRecord Row, SessionCritterCombatBuild Build);

    [TestMethod, TestCategory("RealData")]
    public void An_npc_caster_casts_takes_script_damage_drinks_a_potion_and_keeps_its_cast_over_a_save()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var mapNumber = world.MapNumber;

        var candidates = session.QueryMapInventory(new(mapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => new Npc(c.Entity, c.Row, world.Combat.Build(session, mapNumber, c.Entity))).Where(c => c.Build.Combat is not null
                && world.Combat.Fields(mapNumber, c.Entity)?.Critter?.SpellTech.Take(SpellBookRules.Colleges).Any(rank => rank > 0) == true)
            .OrderByDescending(c => c.Build.Combat!.Level).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(candidates.Length > 0, "the Crash Site window holds an NPC with magick levels");
        var target = candidates[0];
        var entity = target.Entity;
        var npcLife = target.Build.Combat!.Target;
        var at = new CellCoord(checked((int)target.Row.WorldX!.Value), checked((int)target.Row.WorldY!.Value));
        // A standable cell 3..5 cells from the NPC.
        Assert.IsTrue(new[] { (4, 0), (-4, 0), (0, 4), (0, -4), (3, 0), (-3, 0), (0, 3), (0, -3), (5, 0), (-5, 0), (0, 5), (0, -5) }
            .Any(o => world.Actions.Place(new(at.X + o.Item1, at.Y + o.Item2))), "a standable cell a few cells from the NPC");
        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        world.Frames(1);
        var caster = world.SpellCaster;
        var known = Enumerable.Range(0, SpellBookRules.Spells).Where(spell => caster.AiKnows(entity, spell)).ToArray();
        var host = world.Ai;

        // The spell run of a casting goal waits for its BEGIN until it is processed.
        bool Waiting(int run) => world.Session.QuerySpellRuns()[run] is { Action: SpellRunAction.Begin } r && (r.Flags & SpellRunFlags.Processed) == 0;
        int Until(Func<bool> done, int limit)
        {
            var frames = 0;
            for (; frames < limit && !done(); frames++) world.Frames(1);
            return frames;
        }
        int Count(AreaAiNoticeKind kind) => world.CastNotices.Count(n => n.Kind == kind && n.Npc == entity);

        // ARC-WORLD-102: told of the hero's attack, the NPC's pass chooses a spell and its casting goal plays to its release or its missile's arrival.
        host.HeroAttacked(entity);
        var danger = session.QueryDanger(entity);
        Assert.IsTrue(danger.State == DangerState.CombatFocus && danger.Focus == SessionCombatant.Hero, $"the NPC fights the hero: {danger.State} {host.TraceOf(entity)?.Setter}");
        var choices = new HashSet<string>();
        int Arrived() => world.MissileEnds.Count(e => e.Missile.CasterObject == entity && e.Outcome == MissileOutcome.Arrived && e.Begun is not null);
        int Released() => world.CastNotices.Count(n => n.Kind == AreaAiNoticeKind.Release && n.Npc == entity && n.Released);
        var frames = Until(() =>
        {
            if (host.TraceOf(entity)?.Spell is { } chosen) choices.Add(chosen);
            return Released() > 0 || Arrived() > 0;
        }, 4000);
        Console.WriteLine($"ai-cast knows={string.Join(",", known)} choices={string.Join(" | ", choices)} frames={frames} cast={host.TraceOf(entity)?.Cast}");
        Assert.IsTrue(Count(AreaAiNoticeKind.Cast) > 0, $"a casting goal played after {frames} frames: {host.TraceOf(entity)?.Cast}");
        Assert.IsTrue(Released() > 0 || Arrived() > 0, $"its release (or its missile's arrival) began the run: {host.TraceOf(entity)?.Cast}");
        var settled = Until(() => host.RunOf(entity)?.Frames.Any(g => g.SpellRun is not null) != true && world.MissilesInFlight == 0, 200);
        Assert.IsTrue(settled < 200, "its casting goal ended and no missile flies");
        Assert.IsFalse(world.Session.QuerySpellRuns().Runs.Any(r => r.Parent?.Id == entity && Waiting(r.Id)), "no run of the NPC waits for its BEGIN after its goal");

        // ARC-WORLD-105: a spell with a missile, chosen as its danger update would: the action frame launches the missile from the NPC, its arrival begins the run.
        var missileSpells = Enumerable.Range(0, SpellBookRules.Spells).Where(s => world.MissileArt(s) is not null).ToArray();
        Assert.IsTrue(missileSpells.Length > 0, "the eye candy table lists spells with a missile");
        // ARC-MAGIC-1232 (DW2): Disarm, the first missile spell, takes the hero's wielded weapon; put away, Disarm finds none.
        if (session.QueryEquipment().Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon))
            Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        // The first missile spell whose run the NPC's choice starts.
        (int Spell, int Run) PerformMissile()
        {
            foreach (var candidate in missileSpells)
            {
                host.PerformChoice(entity, new AiPassChoice(AiPassAction.Cast, candidate, 0, null, AiSchedulerRules.Pc));
                if (host.RunOf(entity)?.Bottom.SpellRun is { } started && world.Session.QuerySpellRuns()[started]?.Spell == candidate) return (candidate, started);
            }
            Assert.Fail($"the NPC casts one of the missile spells {string.Join(",", missileSpells)}: {host.TraceOf(entity)?.Cast}");
            return default;
        }
        var (missileSpell, missileRun) = PerformMissile();
        var missileFrames = Until(() => world.MissileEnds.Any(e => e.Missile.Run == missileRun), 2000);
        var end = world.MissileEnds.LastOrDefault(e => e.Missile.Run == missileRun);
        Console.WriteLine($"ai-cast missile spell={missileSpell} run={missileRun} frames={missileFrames} end={end?.Outcome} {end?.Why}");
        Assert.IsTrue(world.MissileLaunches.Contains(missileRun), $"the play's action frame launched a missile: {host.TraceOf(entity)?.Cast}");
        // ARC-MAGIC-5457 (ES5): every launch asked for its projectile entry's sound at most once, where the missile left.
        Console.WriteLine($"missile sounds {string.Join(";", world.MissileSounds)}");
        Assert.IsTrue(world.MissileSounds.Count <= world.MissileLaunches.Count && world.MissileSounds.All(m => m.Sound >= 0), "one sound a launch");
        Assert.AreEqual(entity, end?.Missile.CasterObject, "the missile flew from the NPC");
        Assert.AreEqual(MissileOutcome.Arrived, end?.Outcome, "the missile arrived");
        Assert.IsNotNull(end?.Begun, "the arrival released the cast (the target was still valid)");
        Assert.IsFalse(Waiting(missileRun), "its arrival began the run");
        Until(() => host.RunOf(entity)?.Frames.Any(g => g.SpellRun is not null) != true && world.MissilesInFlight == 0, 200);

        // ARC-DEV-241 (GT183/GT184): a script's free, unresistable cast by the NPC starts a run and its casting goal; a cast with no caster (61) starts a parentless run with no goal.
        int? scriptSpell = null; var scriptRun = -1; string? answer = null;
        foreach (var candidate in missileSpells)
        {
            answer = host.ScriptCast(entity, AiSchedulerRules.Pc, candidate, free: true, unresistable: true);
            if (host.RunOf(entity)?.Bottom.SpellRun is { } started && session.QuerySpellRuns()[started]?.Spell == candidate) { scriptSpell = candidate; scriptRun = started; break; }
        }
        Assert.IsNotNull(scriptSpell, $"a script cast by the NPC starts a run: {answer} {host.TraceOf(entity)?.Cast}");
        var flags = session.QuerySpellRuns()[scriptRun]!.Flags;
        Assert.IsTrue((flags & SpellRunFlags.Free) != 0 && (flags & SpellRunFlags.Unresistable) != 0, $"its run is free and unresistable: {flags}");
        var scriptFrames = Until(() => session.QuerySpellRuns()[scriptRun] is not { Action: SpellRunAction.Begin } && world.MissilesInFlight == 0, 2000);
        Assert.IsTrue(session.QuerySpellRuns()[scriptRun] is not { Action: SpellRunAction.Begin }, $"the scripted cast began its run after {scriptFrames} frames: {host.TraceOf(entity)?.Cast}");
        var bare = host.ScriptCast(null, AiSchedulerRules.Pc, scriptSpell.Value, free: false, unresistable: false);
        var bareRun = session.QuerySpellRuns().Runs.FirstOrDefault(r => r.Parent is null && r.Spell == scriptSpell && r.Target?.Id == AiSchedulerRules.Pc);
        Assert.IsNotNull(bareRun, $"a cast with no caster starts a parentless run: {bare}");
        Assert.AreNotEqual(true, host.RunOf(entity)?.Frames.Any(g => g.SpellRun == bareRun.Id), "the parentless run has no casting goal");
        var bareFrames = Until(() => session.QuerySpellRuns()[bareRun.Id] is not { Action: SpellRunAction.Begin }, 400);
        Assert.IsTrue(session.QuerySpellRuns()[bareRun.Id] is not { Action: SpellRunAction.Begin }, $"the parentless run began by its event after {bareFrames} frames");

        // ARC-DEV-243 (GT194–GT196): a script's damage and unresistable damage take hit points off the NPC, a script's heal gives them back.
        var writes = world.ScriptWrites;
        int Hp() => session.QueryLife(npcLife).View!.Status.HitPoints;
        var hpStart = Hp();
        var damaged = writes.Damage(entity, 3, 0, false);
        var hpHurt = Hp();
        Assert.IsTrue(hpHurt < hpStart && hpStart - hpHurt <= 3, $"a script's damage took hit points off the NPC: {hpStart}->{hpHurt} {damaged}");
        var unresisted = writes.Damage(entity, 2, 3, true);
        var hpBurnt = Hp();
        Assert.AreEqual(hpHurt - 2, hpBurnt, $"a script's unresistable fire damage took 2: {unresisted}");
        var healed = writes.HealHitPoints(entity, 5);
        Assert.AreEqual(Math.Min(hpBurnt + 5, session.QueryLife(npcLife).View!.Status.MaxHitPoints), Hp(), $"a script's heal gave hit points back: {healed}");

        // ARC-DEV-255 (GT195): the same script damage breaks a portal, container or scenery of the map.
        var objects = world.ObjectTargetsNow();
        var damageable = objects?.Keys.Select(k => objects.Target(session, k, row => world.Use.IsTrap(row) == true))
            .FirstOrDefault(t => t?.Object is { Baseline: { JunkPile: false, Invulnerable: false, Points: > 0 } b }
                && b.Kind is DamageableObjectKind.Portal or DamageableObjectKind.Container or DamageableObjectKind.Scenery);
        Assert.IsNotNull(damageable?.Object, "the map has a breakable object");
        var doomed = damageable!.Object!;
        var before = session.QueryObject(doomed);
        var amount = before.HitPoints + 11;
        var objectAnswer = writes.Damage(doomed.Entity, amount, 0, true);
        var after = session.QueryObject(doomed);
        Assert.IsTrue((after.Damage > before.Damage || after.Condition != SessionObjectCondition.Whole) && (after.HitPoints <= 0 || after.Condition != SessionObjectCondition.Whole),
            $"a script's damage of {amount} broke the {doomed.Baseline.Kind} {doomed.Entity}: {before} -> {after} {objectAnswer}");

        // ARC-COMBAT-025 (OD1–OD4, OD12): the same script damage reaches a ground item, which breaks and is deleted by the next break.
        var map = world.SpellCastMap;
        var ground = (session.QueryMapInventory(new SessionMapId(mapNumber))?.Ground ?? []).FirstOrDefault(g =>
            map.GroundItemsAt(g.Cell).Contains(g.Item.Entity) && map.ObjectCombat(g.Item.Entity) is { } combat && !combat.Combatant.Conditions.HasFlag(CombatantConditions.Invulnerable))?.Item.Entity;
        Assert.IsNotNull(ground, "the map has a ground item that damage reaches");
        var hits = new List<string>();
        for (var hit = 0; hit < 4 && !session.IsItemDestroyed(ground); hit++)
        {
            var itemAnswer = writes.Damage(ground, 1_000, 0, true);
            hits.Add(itemAnswer);
            Assert.IsTrue(itemAnswer.StartsWith("damaged", StringComparison.Ordinal), $"a script's damage reached the ground item {ground} (hit {hit}): {itemAnswer}");
        }
        Assert.IsTrue(session.IsItemDestroyed(ground), $"two breaks deleted the ground item {ground}: {string.Join(", ", hits)}");

        // ARC-WORLD-108: hurt and tired, the NPC given a healing potion lists it at its heal step (0x4A8940) and drinks it (goal 39).
        var light = caster.AiLists[AiActionList.HealingLight];
        var potionNumber = Enumerable.Range(6049, 15213 - 6029).FirstOrDefault(n => world.Barter.Prototype(n) is
            { Object.Type: SessionItemSpells.FoodType, Item: { SpellManaStore: not 0 } item } && light.Contains(item.Spells[0]));
        Assert.AreNotEqual(0, potionNumber, "an installed healing potion");
        var fields = world.Barter.Prototype(potionNumber)!;
        var given = session.AddItemToNpc(session.Version, entity,
            new SessionItemKind(SessionItemType.Food, potionNumber, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted);
        Assert.IsTrue(given.Failure == GameSessionFailure.None && given.Item is not null, $"the NPC took the potion: {given.Failure}");
        var potion = given.Item!;
        var max = session.QueryLife(npcLife).View!.Status.MaxHitPoints;
        if (Hp() > max / 4) session.ApplyDamage(session.Version, npcLife, new LifeDamage { HitPoints = Hp() - max / 4 });
        // ARC-DEV-089: at or below half its fatigue in combat mode the items come first, so the NPC is tired down to 40 %.
        if (session.QueryLife(npcLife).View?.Status is { MaxFatigue: > 0 } rested && 100L * rested.Fatigue / rested.MaxFatigue > AiActionLists.ItemsFirstFatigue)
            session.ApplyDamage(session.Version, npcLife, new LifeDamage { Fatigue = rested.Fatigue - rested.MaxFatigue * 40 / 100 });
        var hurt = Hp();
        Assert.IsTrue(host.Inventory(entity).Contains(potion) && host.List(entity, AiActionList.HealingLight).Any(e => e.Item == potion),
            "the potion is on the NPC's light-healing list: " + string.Join(",", host.List(entity, AiActionList.HealingLight).Select(e => $"{e.Spell}:{e.Item is not null}")));
        var uses = Count(AreaAiNoticeKind.ItemUse);
        Assert.IsTrue(host.Heal(entity), $"the heal step chose: {host.TraceOf(entity)?.Item}");
        host.Perform(entity);
        var itemFrames = Until(() => session.IsItemDestroyed(potion), 2000);
        Console.WriteLine($"ai-item potion={potionNumber} frames={itemFrames} hp={hurt}->{Hp()}/{max} trace={host.TraceOf(entity)?.Item}");
        Assert.IsTrue(session.IsItemDestroyed(potion), $"the NPC drank the potion: {host.TraceOf(entity)?.Item}");
        world.Frames(1);
        Assert.IsTrue(Count(AreaAiNoticeKind.ItemUse) > uses, "the item use reached the host's notices");
        Assert.IsTrue(Hp() > hurt, "the potion healed the NPC");

        // ARC-DEV-289 (MIG14 S8): the NPC's casting goal saved before its action frame, with its spell run; the restored goal launches and lands its missile as the live one did.
        session.Heal(session.Version, npcLife, new LifeHeal { Full = true, Fatigue = 1000 });
        var (_, savedRun) = PerformMissile();
        bool Playing(GoalRun? run) => run?.Top is { Goal: GoalType.AttemptSpell or GoalType.AttemptSpellWithAnimation, Node: 2 };
        Until(() => Playing(world.Ai.RunOf(entity)), 400);
        Assert.IsTrue(Playing(host.RunOf(entity)), $"the casting goal plays before its action frame: {host.RunOf(entity)?.Top.Goal} node {host.RunOf(entity)?.Top.Node}");
        var saves = Directory.CreateTempSubdirectory("arc-dev-4765-").FullName;
        try
        {
            var castAtSave = host.RunOf(entity)!;
            var slot = world.QuickSave(saves);
            castAtSave = world.Ai.RunOf(entity)!;
            var captured = world.Session.Capture();
            Assert.IsTrue(captured.Goals.Runs.Any(r => r.Handle == castAtSave.Handle) && captured.Spells.Runs.Any(r => r.Id == savedRun),
                "the snapshot holds the NPC's casting goal and the spell run it plays");
            var spellAtSave = world.Session.QuerySpellRuns()[savedRun];
            (MissileOutcome, string, int, long) PlayOut()
            {
                var from = world.MissileEnds.Count;
                bool Ended() => !Waiting(savedRun) && world.MissileEnds.Skip(from).Any(e => e.Missile.Run == savedRun);
                Until(Ended, 2000);
                Assert.IsTrue(Ended(), "the cast launched its missile, which ended");
                var ended = world.MissileEnds.Skip(from).First(e => e.Missile.Run == savedRun);
                return (ended.Outcome, ended.Why, ended.Missile.Legs, ended.Missile.Steps);
            }
            var live = PlayOut();
            world.Load(slot);
            world.StartAi();
            var restored = world.Session.QueryGoals().RunsOf(entity).FirstOrDefault(r => r.Handle == castAtSave.Handle);
            Assert.IsTrue(restored is not null && restored.Top.Goal == castAtSave.Top.Goal && restored.Top.Node == castAtSave.Top.Node && restored.Top.SpellRun == savedRun,
                "after the load the NPC's casting goal is the saved one");
            Assert.AreEqual(spellAtSave, world.Session.QuerySpellRuns()[savedRun], "after the load the spell run is the saved one, field for field");
            var again = PlayOut();
            Assert.AreEqual(live, again, "the restored cast's missile ends as the live one");
        }
        finally { Directory.Delete(saves, recursive: true); }
    }
}
