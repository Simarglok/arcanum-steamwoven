using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Data.Traversal;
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
/// Opt-in ARC-DEV-4420 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the retired windowed smoke stage <c>ai-cast-pass</c> (ARC-MAGIC-1835), headless over the kit's world on the Crash
/// Site. One pass of the NPC cast over every spell with an AI list entry, at the target the chooser would give it: the NPC performs the cast as a pass choice (<c>PerformChoice</c>, 0x4AC250) and the run is
/// watched to its end; then the hero casts the same spell at the same kind of target through the cast host's script entry and the two casts' events are compared (a difference is printed as a DIFF row,
/// which is a ledger row or an issue). It fails on a stuck cast, a run left behind, an unexplained refusal of the BEGIN-area test or a maintained spell that lost its run or slot, not on a difference.
/// The hero's cast takes the casting goal shared with the viewer (ARC-DEV-4421), which must end.
/// </summary>
[TestClass]
public sealed class QuestScenarioAiCastPassRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static void Require(bool value, string why) => Assert.IsTrue(value, why);

    private sealed record Npc(string Entity, AreaObjectRecord Row, SessionCritterCombatBuild Build);
    private sealed record Side(bool Started, string? Why, int Frames, bool Stuck, SortedDictionary<string, int> Kinds, int Paid, bool Alive, bool Maintained);

    [TestMethod, TestCategory("RealData")]
    public void Every_AI_list_spell_cast_by_an_NPC_settles_and_leaves_no_run_behind()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var mapNumber = world.MapNumber;
        var npcs = session.QueryMapInventory(new(mapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => new Npc(c.Entity, c.Row, world.Combat.Build(session, mapNumber, c.Entity))).Where(c => c.Build.Combat is not null).ToArray();
        var candidates = npcs.Where(c => world.Combat.Fields(mapNumber, c.Entity)?.Critter?.SpellTech.Take(SpellBookRules.Colleges).Any(rank => rank > 0) == true)
            .OrderByDescending(c => c.Build.Combat!.Level).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(candidates.Length > 0, "the Crash Site window holds an NPC with magick levels");
        var target = candidates[0];
        var entity = target.Entity;
        var npcLife = target.Build.Combat!.Target;
        var targetCell = new CellCoord(checked((int)target.Row.WorldX!.Value), checked((int)target.Row.WorldY!.Value));
        // A standable cell 3..5 cells from the NPC.
        Assert.IsTrue(new[] { (4, 0), (-4, 0), (0, 4), (0, -4), (3, 0), (-3, 0), (0, 3), (0, -3), (5, 0), (-5, 0), (0, 5), (0, -5) }
            .Any(o => world.Actions.Place(new(targetCell.X + o.Item1, targetCell.Y + o.Item2))), "a standable cell a few cells from the NPC");
        world.Frames(1);
        var heroCell = world.HeroCell;
        var npcAway = world.Ai.Tile(entity)!.Value;
        // ARC-WORLD-5416: the caster stands beside the hero for every cast (Reset), within the shortest spell range of the lists.
        var npcCell = new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.Select(o => new CellCoord(heroCell.X + o.Item1, heroCell.Y + o.Item2))
            .First(cell => { world.Ai.PlaceTeleported(entity, cell); return world.Ai.Tile(entity) == cell; });
        var caster = world.SpellCaster;
        caster.RefusalDiagnostics = true;
        var host = world.Ai;
        var baseline = session.QuerySpellRuns().Runs.Select(r => r.Id).ToHashSet();
        var madeBefore = session.QueryCreatedObjects(new(mapNumber)).Select(m => m.Entity).ToHashSet(StringComparer.Ordinal);
        // The flags the session holds on the critters now: a spell's own writes outlive a run that is freed, so each pair starts from these.
        var flagsOf = new Dictionary<string, SessionObjectFlags>();

        // The dead ally of the Resurrect list: the nearest other NPC within eight cells of the caster; the foe of the offensive legs: the nearest other NPC of the map.
        (string Entity, SessionLifeTarget Life)? ally = null, foe = null;
        Npc? standIn = null; var standing = false;
        {
            var best = int.MaxValue; var nearestFoe = int.MaxValue;
            foreach (var other in npcs.Where(c => c.Entity != entity))
            {
                var distance = (int)Math.Max(Math.Abs(other.Row.WorldX!.Value - targetCell.X), Math.Abs(other.Row.WorldY!.Value - targetCell.Y));
                if (distance <= 8 && distance < best) { best = distance; ally = (other.Entity, other.Build.Combat!.Target); }
                if (distance < nearestFoe) { nearestFoe = distance; foe = (other.Entity, other.Build.Combat!.Target); }
            }
            // ARC-MAGIC-2657: the Crash Site window holds no other NPC within eight cells of the caster; the nearest other NPC is the dead ally and is stood two cells from the caster when the first Resurrect pair comes (below); the Resurrect list is the last of the lists, so every other pair has run before and keeps the crowd it always had.
            if (ally is null)
                standIn = npcs.Where(c => c.Entity != entity).OrderBy(c => Math.Max(Math.Abs(c.Row.WorldX!.Value - targetCell.X), Math.Abs(c.Row.WorldY!.Value - targetCell.Y))).FirstOrDefault();
        }

        // The pairs: every spell of an AI list with the kind of target the chooser gives it ("self", "foe", "ally": a dead ally); a spell in two lists with the same kind is run once.
        var pairs = new List<(int Spell, string Kind, string Lists)>();
        foreach (var list in Enum.GetValues<AiActionList>())
            foreach (var spell in caster.AiLists[list])
            {
                var kind = list switch
                {
                    AiActionList.Offensive => "foe",
                    AiActionList.Defensive => caster.AiLists.DefensiveSecond(spell) != 0 ? "foe" : "self",
                    AiActionList.Resurrect => "ally",
                    _ => "self",
                };
                var index = pairs.FindIndex(p => p.Spell == spell && p.Kind == kind);
                if (index >= 0) pairs[index] = pairs[index] with { Lists = pairs[index].Lists + "+" + list };
                else pairs.Add((spell, kind, list.ToString()));
            }
        Require(pairs.Count > 0, "the AI lists name spells");


        void RestoreFlags(string id)
        {
            if (!flagsOf.TryGetValue(id, out var was)) { flagsOf[id] = session.QueryObjectFlags(id); return; }
            var now = session.QueryObjectFlags(id);
            // An extra set bit is off again (the data lacks it unless the baseline had it cleared, which the write then keeps); an extra cleared bit is on again (the data has it unless the baseline had it set): with the data's
            // value given, the write drops the change instead of leaving a record of the opposite write, so the critter's written flags end as they began.
            void Field(SessionObjectFlagField field, int nowSet, int nowCleared, int wasSet, int wasCleared)
            {
                if ((nowSet & ~wasSet & ~wasCleared) is not 0 and var setOff) session.WriteObjectFlag(session.Version, id, field, setOff, false, false);
                if ((nowSet & ~wasSet & wasCleared) is not 0 and var setOffKept) session.WriteObjectFlag(session.Version, id, field, setOffKept, false);
                if ((nowCleared & ~wasCleared & ~wasSet) is not 0 and var clearedOn) session.WriteObjectFlag(session.Version, id, field, clearedOn, true, true);
                if ((nowCleared & ~wasCleared & wasSet) is not 0 and var clearedOnKept) session.WriteObjectFlag(session.Version, id, field, clearedOnKept, true);
            }
            Field(SessionObjectFlagField.Spell, now.SpellSet, now.SpellCleared, was.SpellSet, was.SpellCleared);
            Field(SessionObjectFlagField.Critter, now.CritterSet, now.CritterCleared, was.CritterSet, was.CritterCleared);
            Field(SessionObjectFlagField.Object, now.ObjectSet, now.ObjectCleared, was.ObjectSet, was.ObjectCleared);
            Field(SessionObjectFlagField.Critter2, now.Critter2Set, now.Critter2Cleared, was.Critter2Set, was.Critter2Cleared);
            Field(SessionObjectFlagField.Blit, now.BlitSet, now.BlitCleared, was.BlitSet, was.BlitCleared);
            Field(SessionObjectFlagField.Npc, now.NpcSet, now.NpcCleared, was.NpcSet, was.NpcCleared);
        }
        var inRangeFoeStarts = new SortedSet<int>();
        var touched = new List<string> { entity, SessionSpellCaster.Hero };
        if (ally is { } first) touched.Add(first.Entity);
        if (foe is { } far && !touched.Contains(far.Entity)) touched.Add(far.Entity);
        foreach (var id in touched) RestoreFlags(id);
        void CalmWithoutDemaintain(IEnumerable<string> ids)
        {
            foreach (var id in ids)
                if (session.QueryDanger(id).State != DangerState.None)
                {
                    session.SetDangerState(session.Version, new SessionDangerRequest { Entity = id, State = DangerState.Flee });
                    session.SetDangerState(session.Version, new SessionDangerRequest { Entity = id, State = DangerState.None });
                    Require(!session.QueryDanger(id).Flags.HasFlag(DangerFlags.Fighting) && !session.QueryDanger(id).Flags.HasFlag(DangerFlags.DemaintainSpells), $"the calm of {id} left FIGHTING or DEMAINTAIN_SPELLS set ({session.QueryDanger(id).Flags}; a flee request may have turned into combat focus)");
                }
        }
        // The runs end as the original ends a caster's maintained spells (0x457450: by event), then what is left is forced to end.
        void EndRuns()
        {
            foreach (var source in new[] { entity, SessionSpellCaster.Hero }) caster.Act(new(SessionSpellRunActionKind.Demaintain, Object: source));
            for (var wait = 0; wait < 80 && session.QuerySpellRuns().Runs.Any(r => !baseline.Contains(r.Id)); wait++) world.Frames(1);
            foreach (var left in session.QuerySpellRuns().Runs.Select(r => r.Id).Where(id => !baseline.Contains(id)).ToArray()) caster.Act(new(SessionSpellRunActionKind.ForceEnd, left));
        }
        // ARC-MAGIC-2655: a Summon's creature outlives its freed run and crowds the NPC's tiles, so every object the pass made is destroyed again between two casts.
        void DestroyMade()
        {
            foreach (var made in session.QueryCreatedObjects(new(mapNumber)).Where(m => !madeBefore.Contains(m.Entity)).ToArray())
                if (session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
        }
        // Between two casts: every run ends, the NPC goes calm and idle, then the critters are whole, alive and free of what the spells wrote on them.
        void Reset()
        {
            var named = touched.Where(id => id != SessionSpellCaster.Hero).ToArray();
            EndRuns(); DestroyMade(); CalmWithoutDemaintain(named);
            // ARC-COMBAT-4061: a held fidget run is idle (it never ends by itself).
            for (var idle = 0; idle < 900 && (host.RunOf(entity) is { Bottom.Goal: not GoalType.Fidget } || world.MissilesInFlight > 0); idle++) world.Frames(1);
            EndRuns();
            world.Actions.Runs.LoseAll("TEST_STUN_CUT"); // ARC-WORLD-5416: a critical blow of the NPC stuns the hero, and a stunned hero's cast is freed at its BEGIN (this world has no knock-down host, which clears the bit in the game)
            session.ClearStun(session.Version, SessionLifeTarget.Hero);
            foreach (var id in named.Append(SessionSpellCaster.Hero)) RestoreFlags(id);
            session.Heal(session.Version, npcLife, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (ally is { } friend) session.Heal(session.Version, friend.Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (foe is { } hurtFoe) session.Heal(session.Version, hurtFoe.Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            CalmWithoutDemaintain(named);
            // ARC-WORLD-5416: the two casts compared start from the same two cells: the NPC walks up to the hero or away between them, which changes the range and the tiles a spell's area finds.
            if (host.Tile(entity) != npcCell) host.PlaceTeleported(entity, npcCell);
            if (world.HeroCell != heroCell) world.Actions.Place(heroCell);
            SendBystandersHome();
        }
        // The hero's summoned creatures are its companions and fight, which draws other NPCs beside the hero, where an area spell of one of the two casts strikes them too: the pass compares casts that differ by the caster only.
        void SendBystandersHome()
        {
            foreach (var other in npcs.Where(c => !touched.Contains(c.Entity) && host.Tile(c.Entity) is { } at && Math.Max(Math.Abs(at.X - heroCell.X), Math.Abs(at.Y - heroCell.Y)) <= 8))
            {
                var home = new CellCoord(checked((int)other.Row.WorldX!.Value), checked((int)other.Row.WorldY!.Value));
                if (Math.Max(Math.Abs(home.X - heroCell.X), Math.Abs(home.Y - heroCell.Y)) <= 8) continue;
                if (session.QueryDanger(other.Entity).State != DangerState.None) session.SetDangerState(session.Version, new SessionDangerRequest { Entity = other.Entity, State = DangerState.None });
                host.PlaceTeleported(other.Entity, home);
            }
        }
        Side Observe(string parent, int spell, Action cast, Func<bool> goalPlaying, Func<string?> why)
        {
            var before = session.QuerySpellRuns().Runs.Select(r => r.Id).ToHashSet();
            var logAt = caster.Log.Count;
            cast();
            // A run that begins and is freed at once (a resisted cast) is no longer in the table, but its events name it.
            var run = session.QuerySpellRuns().Runs.Where(r => !before.Contains(r.Id) && r.Parent?.Id == parent && r.Spell == spell).Select(r => (int?)r.Id).FirstOrDefault()
                ?? caster.Log.Skip(logAt).Where(e => e.Run >= 0 && !before.Contains(e.Run)).Select(e => (int?)e.Run).FirstOrDefault();
            if (run is not { } id) return new(false, why(), 0, false, [], 0, false, false);
            var frames = 0;
            for (; frames < 1500; frames++)
            {
                if (session.QuerySpellRuns()[id] is not { Action: SpellRunAction.Begin } && !goalPlaying() && world.MissilesInFlight == 0) break;
                world.Frames(1);
            }
            var stuck = frames >= 1500;
            // ARC-WORLD-5416: the components are counted to here: in the frames after it the NPC's own blow at a shielded hero adds an eye candy to the shield's run (spell 30), which is no part of the cast.
            var settledAt = caster.Log.Count;
            world.Frames(20);
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var paid = 0;
            var freed = false;
            // Run numbers are reused once a run is freed, so the run's events end with its first Freed.
            foreach (var (e, at) in caster.Log.Select((e, at) => (e, at)).Skip(logAt).Where(x => x.e.Run == id))
            {
                if (at < settledAt || e.Kind == SpellCastEventKind.Freed) kinds[e.Kind.ToString()] = kinds.GetValueOrDefault(e.Kind.ToString()) + 1;
                if (e.Kind == SpellCastEventKind.FatiguePaid) paid += e.Value;
                if (e.Kind == SpellCastEventKind.Freed) { freed = true; break; }
            }
            // The hero's maintained run sits on its maintain bar; an NPC's holds one of the maintenance slots its intelligence gives (0x450B40, counted by 0x450AC0: an active, processed run of a magic record with a period).
            // ARC-WORLD-5416: the run itself is asked: a count of the NPC's free slots also falls when its own next pass casts another maintained spell while this one settles.
            // ARC-MAGIC-2656: a run number is reused once its run is freed, so the run is alive only when no Freed event named it and the slot still holds this caster's run of this spell (a later run with the same number is no survivor).
            var alive = !freed && session.QuerySpellRuns()[id] is { } still && still.Spell == spell && still.Parent?.Id == parent;
            var held = alive && (parent == SessionSpellCaster.Hero ? session.QueryMaintainBar().SlotOf(id) is not null : session.QuerySpellRuns()[id]!.Flags.HasFlag(SpellRunFlags.Active | SpellRunFlags.Processed) && caster.Record(spell) is { Technology: false, MaintainPeriod: > 0 });
            return new(true, null, frames, stuck, kinds, paid, alive, held);
        }
        string? heroCastWhy = null;
        // The kinds a difference of caster or target explains by themselves (the payment, the messages for the local player, the hero-only effect and identify events, experience) are set aside; damage and heal are compared by presence.
        var aside = new HashSet<string> { "FatiguePaid", "Message", "Freed", "ExperienceGiven", "ExperienceNotSaved", "EffectAdded", "EffectRemoved", "EffectNotSaved", "IdentifyCritter", "IdentifyContainer", "IdentifyItem", "ItemIdentified", "ItemIdentifyNotSaved" };
        var byPresence = new HashSet<string> { "Damaged", "Resisted", "Healed", "DamageVetoed" };
        static string Show(Side s) => s.Started
            ? $"started frames={s.Frames}{(s.Stuck ? " STUCK" : "")} alive={s.Alive} maintained={s.Maintained} paid={s.Paid} [{string.Join(",", s.Kinds.Select(k => $"{k.Key}:{k.Value}"))}]"
            : "no run (" + s.Why + ")";

        // ARC-MAGIC-2675: the premade hero's willpower is below the minimum of the dear Summon spells (the stage's check, 0x452F20: "you lose your concentration", spell.mes 602), which an NPC of the pass meets, so a made-up
        // effect (the last effect number the session admits, none of the spells uses it) lifts it for the hero's casts; without it those casts are freed at BEGIN with nothing done and are not comparable.
        var willpower = session.AddHeroEffect(session.Version, new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 30)]), EffectCause.Item);
        Require(willpower.Failure == GameSessionFailure.None, "the willpower effect is added for the hero's casts");
        var maintainedSelf = new HashSet<int> { 10, 15, 20, 25, 30, 40, 45 };
        int ran = 0, differs = 0, notRun = 0, refused = 0, notComparable = 0, resistedApart = 0, payFailedApart = 0, reaimApart = 0, foeLegs = 0, ledLegs = 0;
        var differing = new List<int>();
        var unexplained = new List<int>();
        foreach (var (spell, kind, lists) in pairs)
        {
            // ARC-MAGIC-2657: the stand-in ally is placed two cells from the caster (the AI host's placement of a script teleport) at the first ally pair and stays there to the end of the pass.
            if (standIn is not null)
            {
                if (kind == "ally" && !standing && new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (2, 2), (-2, -2) }.Any(o => host.PlaceTeleported(standIn.Entity, new(npcCell.X + o.Item1, npcCell.Y + o.Item2)).Contains("->")))
                { standing = true; ally = (standIn.Entity, standIn.Build.Combat!.Target); touched.Add(standIn.Entity); world.Frames(1); }
            }
            // Resurrect needs a dead ally; without one nearby the pair is not run.
            if (kind == "ally" && ally is null) { notRun++; Console.WriteLine($"ai-cast-pass spell={spell} lists={lists} target={kind} NOT-RUN (no other NPC within eight cells to be the dead ally)"); continue; }
            string HeroTarget() => kind == "ally" ? ally!.Value.Entity : SessionSpellCaster.Hero;
            void Kill() { if (kind == "ally") session.ApplyDamage(session.Version, ally!.Value.Life, new LifeDamage { HitPoints = 1_000_000 }); }
            // A follower of the hero is not set against it (a hero's attack on a follower is the follow check's business, not this cast's), so the led leg casts with no attack notice.
            Side NpcCast(string at, bool attacked = true)
            {
                if (attacked) host.HeroAttacked(entity);
                return Observe(entity, spell, () => host.PerformChoice(entity, new AiPassChoice(AiPassAction.Cast, spell, 0, null, at)),
                    () => host.RunOf(entity)?.Frames.Any(g => g.SpellRun is not null) == true, () => host.TraceOf(entity)?.Cast is { } trace && trace.StartsWith($"cast {spell} ", StringComparison.Ordinal) ? trace : "no cast of this spell in the trace (the perform did not reach the cast)");
            }

            // The NPC's own cast, at the target the chooser would give it (its run must settle and leave nothing); the comparison with the hero's cast is between the same target (the hero: a cast at self for a self spell), so
            // that only the caster differs (a PC target and an NPC target are written differently, SO and XR5): an NPC cast at the hero too when its own target is another.
            // ARC-MAGIC-2655: a healing or cure spell's area asks for a damaged or poisoned target (0x100000, 0x400000: the invocation check refuses a whole one), as the chooser's own pick would be, so its target is hurt first.
            void Hurt(SessionLifeTarget life)
            {
                if (lists.Contains("Healing", StringComparison.Ordinal)) session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 10 });
                if (lists.Contains("CurePoison", StringComparison.Ordinal)) session.ApplyDamage(session.Version, life, new LifeDamage { Poison = 5 });
            }
            Reset(); Kill(); if (kind == "self") Hurt(npcLife);
            bool? deadBefore = kind == "ally" ? session.QueryLife(ally!.Value.Life).View?.Status.IsDead : null;
            var npc = NpcCast(kind == "self" ? entity : kind == "foe" ? AiSchedulerRules.Pc : ally!.Value.Entity);
            bool? deadAfterNpc = kind == "ally" ? session.QueryLife(ally!.Value.Life).View?.Status.IsDead : null;
            Side npcAtHero = npc;
            if (kind == "self") { Reset(); Hurt(SessionLifeTarget.Hero); npcAtHero = NpcCast(AiSchedulerRules.Pc); }
            Reset(); Kill(); if (kind == "self") Hurt(SessionLifeTarget.Hero);
            var heroCast = Observe(SessionSpellCaster.Hero, spell, () =>
                {
                    // ARC-WORLD-5416: the NPC's own area spell does not strike its caster, so the hero's at itself is cast with the NPC out of the area: each strikes the hero alone.
                    host.PlaceTeleported(entity, npcAway);
                    // ARC-MAGIC-2675: a Summon's BEGIN area asks for an empty tile (Tgt_Tile_Empty, high 0x40000), so its release re-check refuses the hero's own object as a target; the NPC's cast finds the empty tile by
                    // the invocation check's radius-2 fallback, so the hero casts at an empty tile beside itself, the first of a few that the invocation accepts.
                    if (kind == "self" && lists.Contains("Summon", StringComparison.Ordinal))
                        foreach (var (dx, dy) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (1, 0), (-1, 0), (0, 1), (0, -1), (3, 0), (-3, 0), (0, 3), (0, -3) }
                            .OrderByDescending(o => Math.Abs(world.HeroCell.X + o.Item1 - targetCell.X) + Math.Abs(world.HeroCell.Y + o.Item2 - targetCell.Y)))
                        {
                            var here = world.HeroCell;
                            if (world.Steps.Terrain(new(here.X + dx, here.Y + dy))?.Disposition == CardinalTraversalDisposition.Blocked) continue;
                            heroCastWhy = world.HeroCast(spell, null, new SpellLocation(checked((uint)(here.X + dx)), checked((uint)(here.Y + dy))), byScript: true).Why;
                            if (heroCastWhy is null) return;
                        }
                    else heroCastWhy = world.HeroCast(spell, HeroTarget(), SpellLocation.None, byScript: true).Why;
                },
                () => world.HeroCasting, () => heroCastWhy + " | hero " + session.QueryHeroLife()?.Status);
            Reset();

            // ARC-AI-2678 (ledger AP3, exe 0x4ABF10 / 0x4AAF50 / 0x4ABC70): the chooser's target for a spell whose area the stage's first target fails. Offensive is cast at the pass target, a foe that is never the NPC itself (a PC or another NPC);
            // Flee at the NPC itself, which passes a party-only area only when the leader chain (0x45DDA0) ends in a PC. So a spell whose area excludes PCs is cast at an NPC foe, a self-only Offensive spell is refused at every foe (the original
            // never casts it from the Offensive list), and a party-only Flee spell is cast by an NPC that follows the hero.
            var extra = "";
            var firstRefusal = (kind == "self" ? npc : npcAtHero) is { Started: false, Why: { } firstWhy } && firstWhy.Contains("check NoValidTarget", StringComparison.Ordinal) ? ExplainBeginRefusal(firstWhy) : null;
            if (kind == "foe" && firstRefusal is not null)
            {
                Require(foe is not null, $"spell {spell} is refused at the hero for its area, so an NPC foe must be cast at, but the map has no other NPC");
                var foeNpc = foe!.Value;
                Reset();
                var atFoe = NpcCast(foeNpc.Entity); foeLegs++;
                Reset();
                var atFoeRefusal = !atFoe.Started && atFoe.Why?.Contains("check NoValidTarget", StringComparison.Ordinal) == true ? ExplainBeginRefusal(atFoe.Why) : null;
                extra = " | npc at an NPC foe: " + Show(atFoe) + (atFoeRefusal is not null ? " | NPC-REFUSED (" + atFoeRefusal + ")" : "");
                Require(!atFoe.Stuck, $"the NPC's cast of spell {spell} at an NPC foe never settled: {Show(atFoe)}");
                if (firstRefusal.Contains("self-only", StringComparison.Ordinal)) Require(!atFoe.Started && atFoeRefusal?.Contains("self-only", StringComparison.Ordinal) == true, $"spell {spell} has a self-only area, so the original refuses it at an NPC foe too (it never casts it from the Offensive list): {Show(atFoe)}");
                else
                {
                    // The nearest other NPC of the map is the foe, whatever it is and wherever it stands, so it may still fail the range or an animal bit (the area test's other bits); what the pass pins is that the PC-excluding bit no longer refuses it.
                    Require(atFoeRefusal?.Contains("excludes PCs", StringComparison.Ordinal) != true, $"spell {spell} excludes PCs, which an NPC foe is not: {Show(atFoe)}");
                    // ARC-MAGIC-2706: the nearest NPC may be out of range or an animal; an NPC foe in range and not an animal must start the cast. Each other NPC is stood beside the caster in turn (the AI host's
                    // placement of a script teleport), the cast is made, and the NPC goes back to its own cell; the first one the cast starts at is the proof, and a refusal by an area bit the foe fails (animal) goes on to the next.
                    if (firstRefusal.Contains("excludes PCs", StringComparison.Ordinal) && !atFoe.Started)
                    {
                        var tried = new List<string>(); var proven = false;
                        foreach (var other in npcs.Where(c => c.Entity != entity && c.Entity != foeNpc.Entity && c.Entity != standIn?.Entity).OrderBy(c => Math.Max(Math.Abs(c.Row.WorldX!.Value - targetCell.X), Math.Abs(c.Row.WorldY!.Value - targetCell.Y))))
                        {
                            var home = new CellCoord(checked((int)other.Row.WorldX!.Value), checked((int)other.Row.WorldY!.Value));
                            if (!new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.Select(o => new CellCoord(npcCell.X + o.Item1, npcCell.Y + o.Item2)).Where(c => c != heroCell)
                                .Any(c => host.PlaceTeleported(other.Entity, c).Contains("->"))) continue;
                            RestoreFlags(other.Entity); world.Frames(1);
                            var near = NpcCast(other.Entity); foeLegs++;
                            Reset();
                            // The foe is hostile to the caster after a started cast: it is healed, its flags restored and its danger state cleared by hand (the shared calm requires the pass's own critters to calm clean), then it goes home.
                            session.Heal(session.Version, other.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                            if (session.QueryDanger(other.Entity).State != DangerState.None) session.SetDangerState(session.Version, new SessionDangerRequest { Entity = other.Entity, State = DangerState.None });
                            RestoreFlags(other.Entity);
                            var back = host.PlaceTeleported(other.Entity, home); world.Frames(1);
                            Require(back.Contains("->") || back.StartsWith("already on ", StringComparison.Ordinal), $"the foe {other.Entity[^6..]} went home again after spell {spell} (a foe left in the crowd would change the later pairs): {back}");
                            var nearRefusal = !near.Started && near.Why?.Contains("check NoValidTarget", StringComparison.Ordinal) == true ? ExplainBeginRefusal(near.Why) : null;
                            tried.Add(other.Entity[^6..] + (near.Started ? " started" : " " + (nearRefusal ?? near.Why)));
                            Require(!near.Stuck, $"the NPC's cast of spell {spell} at an NPC foe in range never settled: {Show(near)}");
                            if (near.Started) { proven = true; inRangeFoeStarts.Add(spell); extra += " | npc at an in-range NPC foe: " + Show(near); break; }
                            Require(nearRefusal?.Contains("excludes PCs", StringComparison.Ordinal) != true, $"spell {spell} excludes PCs, which an NPC foe is not: {Show(near)}");
                        }
                        Require(proven, $"spell {spell} excludes PCs and no other NPC of the map, stood in range, let the cast start: {string.Join("; ", tried)}");
                    }
                    else if (firstRefusal.Contains("excludes PCs", StringComparison.Ordinal)) inRangeFoeStarts.Add(spell);
                }
            }
            else if (kind == "self" && firstRefusal?.Contains("party-only", StringComparison.Ordinal) == true)
            {
                Reset();
                var join = session.ForceJoinParty(session.Version, entity);
                Require(join.Disposition != GameSessionDisposition.Rejected, "the NPC joined the party for the party-only spell: " + join.Failure);
                Side led; GameSessionMutationResult leftParty;
                // The cast runs while the NPC follows (the party-only area asks for a PC at the top of its leader chain); the calm goes after the NPC has left again.
                try { led = NpcCast(entity, false); ledLegs++; }
                finally { leftParty = session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)); }
                Require(leftParty.Disposition != GameSessionDisposition.Rejected && session.QueryCompanion(entity).Standing == CompanionStanding.Free, $"the NPC left the party again after spell {spell}: {leftParty.Failure}");
                Reset();
                var ledRefusal = !led.Started && led.Why?.Contains("check NoValidTarget", StringComparison.Ordinal) == true ? ExplainBeginRefusal(led.Why) : null;
                extra = " | npc led by the hero: " + Show(led) + (ledRefusal is not null ? " | NPC-REFUSED (" + ledRefusal + ")" : "");
                Require(!led.Stuck, $"the NPC's cast of spell {spell} while following the hero never settled: {Show(led)}");
                Require(led.Started, $"spell {spell} has a party-only area, which an NPC led by a PC passes (0x45DDA0): {Show(led)}");
            }

            // The NPC's invocation check tests its BEGIN area for a parent that is no PC (0x4564E0) and the hero's does not, so an NPC refusal is no difference of the run: it is counted apart (an issue names why). A hero run that
            // the release's re-check freed with nothing done (a tile spell cast at an object) has nothing to compare.
            var differences = new List<string>();
            string? apart = null;
            var npcComponents = npcAtHero.Kinds.Keys.Where(k => !aside.Contains(k)).Any();
            var heroComponents = heroCast.Kinds.Keys.Where(k => !aside.Contains(k)).Any();
            if (!npcAtHero.Started && heroCast.Started && npcAtHero.Why?.Contains("check NoValidTarget", StringComparison.Ordinal) == true)
            {
                var reason = ExplainBeginRefusal(npcAtHero.Why);
                apart = "NPC-REFUSED (" + (reason ?? "UNEXPLAINED") + ") " + npcAtHero.Why.Split(" | ")[0].Trim(); refused++;
                if (reason is null) unexplained.Add(spell);
            }
            else if (npcAtHero.Started && heroCast.Started && npcComponents && !heroComponents) { apart = "HERO-NOT-COMPARABLE (its run was freed at the release's re-check with nothing done)"; notComparable++; }
            // ARC-MAGIC-2656 (ledger AP8): the NPC's cast at the hero meets the hero's magic resistance, the hero's cast at itself does not (0x4537B0 rolls only for a PC target other than the caster: RS2, RS3, PT10; FT6 for the fate use), so a resisted NPC run is the original's rule and its early end and what the
            // resisted target is spared (the run's later eye candy, the effect) are not differences of the cast.
            else if (npcAtHero.Started && heroCast.Started && npcAtHero.Kinds.GetValueOrDefault("Resisted") > 0 && heroCast.Kinds.GetValueOrDefault("Resisted") == 0) { apart = "RESISTED-BY-THE-HERO (a PC target other than the caster rolls its resistance, the hero's own cast at itself does not)"; resistedApart++; }
            // ARC-MAGIC-2656 (ledger AP9): an NPC pays its cast (the hero's script cast pays none, AP2) and a payment that leaves an untimed spell's caster below 0 fatigue fails after the money is taken (0x450420, PC7, PC12): BEGIN is refused, the run ends by event with no component and no message
            // (Familiar 74, cost 60, against the strongest NPC's fatigue). The NPC's run did nothing at all but pay, which no hero-side difference explains.
            else if (spell == 74 && npcAtHero.Started && heroCast.Started && !npcComponents && heroComponents && npcAtHero.Paid > 0) { apart = "NPC-PAYMENT-FAILED (0x450420: the NPC's fatigue cannot carry the cost, BEGIN refused after the payment)"; payFailedApart++; }
            else if (npcAtHero.Started != heroCast.Started) differences.Add($"started npc={npcAtHero.Started} hero={heroCast.Started}");
            else if (npcAtHero.Started)
            {
                foreach (var name in npcAtHero.Kinds.Keys.Union(heroCast.Kinds.Keys).Where(k => !aside.Contains(k)).Order(StringComparer.Ordinal))
                {
                    var a = npcAtHero.Kinds.GetValueOrDefault(name); var b = heroCast.Kinds.GetValueOrDefault(name);
                    if (byPresence.Contains(name) ? (a > 0) != (b > 0) : a != b) differences.Add($"{name} npc={a} hero={b}");
                }
                // ARC-MAGIC-2656 (ledger AP10): Call Fog (26) lists its eye candy on the summoned and an entry whose Summon is refused re-aims to the previous entry's creature (0x452830, 0x453D40, SUM1); an NPC parent tests the hero's object against the BEGIN tile mask (0x4564E0, IV6) and gets another tile list than the hero's own, so the entries that carry a creature differ by one (16 = 2 x 8 against 18 = 2 x 9) while the Summoned counts agree.
                if (spell == 26 && differences.Count == 1 && differences[0] == $"EyeCandyAdded npc={heroCast.Kinds.GetValueOrDefault("EyeCandyAdded") - 2} hero={heroCast.Kinds.GetValueOrDefault("EyeCandyAdded")}" && npcAtHero.Kinds.GetValueOrDefault("Summoned") == heroCast.Kinds.GetValueOrDefault("Summoned")) { differences.Clear(); apart = "SUMMON-REAIM (the NPC's tile list differs from the hero's, one entry fewer carries a creature)"; reaimApart++; }
                if (npcAtHero.Alive != heroCast.Alive || npcAtHero.Maintained != heroCast.Maintained) differences.Add($"after the cast alive npc={npcAtHero.Alive} hero={heroCast.Alive}, maintained npc={npcAtHero.Maintained} hero={heroCast.Maintained}");
            }
            // ARC-MAGIC-2675 (ledger AP6): a Summon pair's hero cast is comparable: it casts at an empty tile and meets the spell's willpower minimum, so its run is not freed at the re-check or the BEGIN stage with nothing done.
            if (lists.Contains("Summon", StringComparison.Ordinal)) Require(npcAtHero.Started && heroCast.Started && heroComponents, $"the hero's cast of Summon spell {spell} does something: {Show(heroCast)} ({heroCastWhy})");
            ran++;
            if (differences.Count > 0) { differs++; differing.Add(spell); }
            Console.WriteLine($"ai-cast-pass spell={spell} lists={lists} target={kind} npc: {Show(npc)}" + (ReferenceEquals(npc, npcAtHero) ? "" : " | npc at the hero: " + Show(npcAtHero))
                + " | hero: " + Show(heroCast) + (apart is not null ? " | " + apart : "") + extra + (differences.Count > 0 ? " | npc trace: " + host.TraceOf(entity)?.Cast + " | DIFF " + string.Join("; ", differences) : ""));
            bool? deadAfterHero = kind == "ally" ? session.QueryLife(ally!.Value.Life).View?.Status.IsDead : null;
            // ARC-MAGIC-2657 (ledger AP12): the hero's cast raises the dead ally (the pin); the NPC's forced cast does not, because the fighting NPC's next pass starts an attack on the hero over the casting goal and frees the run before its BEGIN.
            if (kind == "ally") { Console.WriteLine($"ai-cast-pass spell={spell} RAISE dead before={deadBefore} after the NPC's cast={deadAfterNpc} after the hero's cast={deadAfterHero}"); Require(deadBefore == true && deadAfterHero == false, $"the hero's cast of Resurrect spell {spell} raises the dead ally (before {deadBefore}, after {deadAfterHero})"); }
            Require(!npcAtHero.Stuck, $"the NPC's cast of spell {spell} at the hero never settled: {Show(npcAtHero)}");
            Require(!npc.Stuck, $"the NPC's cast of spell {spell} never settled: {Show(npc)}");
            Require(!heroCast.Stuck, $"the hero's cast of spell {spell} never settled: {Show(heroCast)}");
            // ARC-DEV-4421 (#4736): the hero's casting goal ends, whatever the spell does.
            Require(!world.HeroCasting, $"the hero's casting goal of spell {spell} never ended: {Show(heroCast)}");
            // ARC-MAGIC-2654 (ledger AP4): a maintained Defensive spell an NPC casts at itself keeps its run and its maintenance slot while the NPC fights; only leaving combat ends it (the AI gate's demaintain, UE5).
            if (maintainedSelf.Contains(spell) && kind == "self") Require(npc.Started && npc.Alive && npc.Maintained, $"the NPC's maintained spell {spell} cast at itself keeps its run and slot: {Show(npc)}");
        }
        var leftOver = session.QuerySpellRuns().Runs.Where(r => !baseline.Contains(r.Id)).Select(r => r.Id).ToArray();
        Require(leftOver.Length == 0, $"no run is left after the pass: {string.Join(",", leftOver)}");
        Require(ran > 0, "at least one pair ran");
        // ARC-MAGIC-2656 (ledger AP6-AP10): every difference between the NPC's cast and the hero's is classified, so none is left.
        Require(differing.Count == 0, $"every NPC-against-hero difference is classified (ledger AP6-AP10); left: {string.Join(',', differing)}");
        Require(unexplained.Count == 0, $"every NPC refusal by the BEGIN-area test is explained by an area bit the original tests too (ARC-MAGIC-2655); not explained: {string.Join(",", unexplained)}");
        // ARC-DEV-4421 (#4736): the casting goals that played their cast eye candy popped after it, the release within two 50 ms frames of its action frame.
        Require(world.HeroCastGoalEnds.Count > 0, "a hero casting goal played its cast eye candy to the end");
        foreach (var end in world.HeroCastGoalEnds)
            Require(end.PlannedReleaseMs > 0 && end.PlannedEndMs >= end.PlannedReleaseMs && end.ReleasedAfterMs is { } after && Math.Abs(after - end.PlannedReleaseMs) <= 100,
                $"spell {end.Spell}: released {end.ReleasedAfterMs} ms after the start, planned release {end.PlannedReleaseMs} and end {end.PlannedEndMs} ms");
        // ARC-WORLD-105: the NPC's and the hero's missiles left the casters' tiles and none is left in flight.
        Assert.IsTrue(world.MissileLaunches.Count > 0, "a missile flew");
        Assert.AreEqual(0, world.MissilesInFlight, "no missile is left in flight");
        // ARC-MAGIC-2706: the installed data lists Offensive 142 and 39 (area excludes PCs); each must have started at an in-range NPC foe, whatever the nearest NPC is.
        foreach (var excludesPcs in new[] { 142, 39 }.Where(sp => pairs.Any(pr => pr.Spell == sp)))
            Require(inRangeFoeStarts.Contains(excludesPcs), $"spell {excludesPcs} never started at an NPC foe in range and not an animal (started: {string.Join(",", inRangeFoeStarts)})");
        Console.WriteLine($"ai-cast-pass caster={entity[^6..]} pairs={pairs.Count} ran={ran} notRun={notRun} refused={refused} foeLegs={foeLegs} ledLegs={ledLegs} notComparable={notComparable} resistedApart={resistedApart} payFailedApart={payFailedApart} reaimApart={reaimApart} differs={differs} spells={string.Join(",", differing.Distinct())} missiles={world.MissileLaunches.Count}");
    }

    // ARC-MAGIC-2655: the invocation check (0x4564E0) tests a non-PC parent's target against the spell's BEGIN mask (IV6); the refusal note names the mask and the bits whose removal alone lets the target pass. The reasons below are rules of
    // the area test (0x4F2D20) that the original applies to the same target: they explain a refusal; null is a refusal no listed bit explains.
    private static string? ExplainBeginRefusal(string why)
    {
        var match = System.Text.RegularExpressions.Regex.Match(why, "begin-mask=([0-9A-F]+) failing=([0-9A-F]+)");
        if (!match.Success) return null;
        var mask = Convert.ToUInt64(match.Groups[1].Value, 16);
        var failing = Convert.ToUInt64(match.Groups[2].Value, 16);
        var reasons = new List<string>();
        // A mask whose only object bit is the self bit (low 0x15 = 0x1) and that also holds tile bits (Flee 3) has no single bit to remove: with the self bit gone the tile tests fail on the missing tile, so the mask alone names the reason.
        if ((failing & 0x1) != 0 || (failing == 0 && ((uint)mask & 0x15) == 0x1)) reasons.Add("self-only area, target is not the caster");
        if ((failing & 0x20000000) != 0) reasons.Add("area excludes PCs, target is the PC");
        if ((failing & (0xC000000UL << 32)) != 0) reasons.Add("party-only area, target has no PC leader");
        if ((failing & 0x100000) != 0) reasons.Add("area needs a damaged target");
        if ((failing & 0x400000) != 0) reasons.Add("area needs a poisoned target");
        if ((failing & 0x200000) != 0) reasons.Add("area needs a damaged or poisoned target");
        if ((failing & 0x1000000) != 0) reasons.Add("area needs a flesh target");
        if ((failing & 0x40000000) != 0) reasons.Add("area excludes animals, target is an animal");
        return reasons.Count == 0 ? null : string.Join("; ", reasons);
    }
}
