using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4766 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the retired windowed smoke stage <c>spell-effects</c> (ARC-DEV-1148), headless over the kit's world on the Crash Site. The four
/// college spells whose Effect component writes a stat change: Shield of Protection (30) and Hasten (77) on the hero by a script with no caster, Weaken (46) and Congeal Time (76) at a living free NPC by a script whose caster
/// is the hero (the casting goal plays). Each BEGIN adds its effects and moves the watched stat, and a forced END removes them and brings every value back (ARC-MAGIC-1234: also spell 76's).
/// </summary>
[TestClass]
public sealed class QuestScenarioSpellEffectsRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int WillpowerEffectNumber = 399; // the last effect number the session admits; no spell here uses it
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    public void The_stat_spells_add_their_effects_and_their_end_takes_them_off()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var npc = session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => (c.Entity, c.Row, Build: world.Combat.Build(session, world.MapNumber, c.Entity), Facts: world.SpellCaster.Facts(c.Entity)))
            .Where(c => c.Build.Combat is not null && c.Facts is { } f && f.Location != SpellLocation.None && (f.ObjectFlags & SpellTargetObject.Invulnerable) == 0)
            .OrderBy(c => Math.Max(Math.Abs(c.Row.WorldX!.Value - CrashSite.X), Math.Abs(c.Row.WorldY!.Value - CrashSite.Y))).FirstOrDefault();
        Assert.IsNotNull(npc.Entity, "a living free NPC with a cell on the map");
        var npcCombat = npc.Build.Combat!;

        int HeroStat(CharacterStat stat) => session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(stat);
        int NpcStat(CharacterStat stat) => session.WithNpcEffects(npcCombat).EffectiveStat(stat, npcCombat.Loaded);
        string[] HeroList() => [.. session.QueryHeroEffects()!.Effects.Select(e => "effect=" + e.Number).Order(StringComparer.Ordinal)];
        string[] NpcList() => [.. (session.QueryNpcEffects(npcCombat.Target)?.Entries ?? []).Select(e => "effect=" + e.Number).Order(StringComparer.Ordinal)];

        void Probe(int spell, string target, Func<CharacterStat, int> stat, Func<string[]> list, CharacterStat watched, int direction, bool heroCasts)
        {
            var record = world.SpellRecords[spell];
            Assert.IsNotNull(record, $"spell {spell}'s record is read");
            var added = record.Of(SpellRunAction.Begin).Where(c => c.Type == SpellComponentType.Effect && c.Effect is { Add: true }).Select(c => c.Effect!).ToArray();
            Assert.IsTrue(added.Length > 0, $"spell {spell}'s BEGIN adds an effect");
            var valuesBefore = Enum.GetValues<CharacterStat>().ToDictionary(s => s, stat);
            var listBefore = list();
            int run;
            if (!heroCasts)
            {
                var attempt = world.SpellCaster.CastByScript(null, spell, target, free: true, unresistable: true);
                Assert.IsTrue(attempt.Outcome == SpellCastAttemptOutcome.Started && attempt.RunId is not null, $"the script cast of spell {spell} started: {attempt.Outcome} {attempt.Run?.Disposition} {attempt.Run?.Failure}");
                run = attempt.RunId!.Value;
            }
            else
            {
                var cast = world.HeroCast(spell, target, default, byScript: true, unresistable: true);
                Assert.IsTrue(cast.Started, $"the hero's cast of spell {spell} plays: {cast.Why}");
                run = cast.Run!.Value;
            }
            var expected = added.Sum(e => e.Count);
            for (var i = 0; i < 400 && list().Length < listBefore.Length + expected; i++) world.Frames(1);
            Assert.IsTrue(list().Length >= listBefore.Length + expected, $"the BEGIN of spell {spell} added its effects within 400 frames: {string.Join(",", listBefore)} -> {string.Join(",", list())} run {session.QuerySpellRuns()[run]?.Action} log {string.Join(",", world.SpellCaster.Log.TakeLast(14).Select(e => $"{e.Kind}:{e.Run}:{e.Value}:{e.Detail}"))}");
            foreach (var effect in added) CollectionAssert.Contains(list(), "effect=" + effect.Effect, $"effect {effect.Effect} of spell {spell} is on the target");
            Assert.AreEqual(direction, Math.Sign(stat(watched) - valuesBefore[watched]), $"spell {spell} moves {watched}: {valuesBefore[watched]} -> {stat(watched)}");
            Console.WriteLine($"spell-effects spell={spell} run={run} list={string.Join(",", list())} {watched}:{valuesBefore[watched]}->{stat(watched)}");
            // The casting goal plays out before the run is ended, so the END is the run's own and not a free of a run still being cast.
            for (var i = 0; i < 400 && world.HeroCasting; i++) world.Frames(1);
            Assert.IsFalse(world.HeroCasting, $"spell {spell}'s casting goal ended");
            Assert.IsNotNull(session.QuerySpellRuns()[run], $"spell {spell}'s run is still there");
            world.SpellCaster.Act(new(SessionSpellRunActionKind.ForceEnd, run));
            world.Frames(20);
            CollectionAssert.AreEqual(listBefore, list(), $"the END of spell {spell} removed its effects");
            Assert.IsTrue(Enum.GetValues<CharacterStat>().All(s => stat(s) == valuesBefore[s]), $"the stats are back at their values after spell {spell}");
        }

        Probe(30, SessionSpellCaster.Hero, HeroStat, HeroList, CharacterStat.AcAdjustment, 1, heroCasts: false);
        Probe(77, SessionSpellCaster.Hero, HeroStat, HeroList, CharacterStat.Speed, 1, heroCasts: false);
        // The premade hero's willpower is below the NPC spells' minimum ("You lose your concentration", spell.mes 602): a made-up effect adds to it for these casts.
        var granted = session.AddHeroEffect(session.Version, new(WillpowerEffectNumber, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item);
        Assert.AreEqual(GameSessionFailure.None, granted.Failure, "the willpower effect is added");
        Probe(46, npc.Entity, NpcStat, NpcList, CharacterStat.Strength, -1, heroCasts: true);
        Probe(76, npc.Entity, NpcStat, NpcList, CharacterStat.Speed, -1, heroCasts: true);
    }
}
