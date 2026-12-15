using System.Text.Json.Nodes;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-4598 triage probe (<c>DAT_ROOT</c> = the game folder, <c>ARC_REPORT_ROOT</c> = the folder that holds the owner's Ctrl+B report folders, which stay local): it loads the
/// reports' saves in the viewer's own hosts without a window (<see cref="QuestWorld"/>) and asks the shown map's cast host, built as the viewer builds it, about the player's spell 60 at Virgil
/// (#4582) and the AI host about Virgil's own heal step (#4583). Virgil's map row lies in another window of the same runtime map (the Crash Site), so the viewer's cast map, whose visitors are
/// only the companions of another runtime map, has no row for him. A second cast map with his row joined as a visitor is the counterfactual. No game text is read into the repository or written.
/// The asserts record the state of main at triage (2026-12-16) as characterisations: the fix of the confirmed cause flips the window map's asserts (docs/research/spell-triage-4598.md).
/// </summary>
[TestClass]
public sealed class SpellTriage4598RealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const string Virgil = "oid:bd0cff305f47b07e845a120966b402c5c44073aba7ffd1407b626f93733bf601";
    private const int HealLight = 60;
    // The cursor's mask the owner's log prints for spell 60 (`activate spell=60 kind=Target mask=0x200480100044`): the record's BEGIN area.
    private const ulong CursorMask = 0x200480100044;
    // The "not damaged" reason of the area test (spell.mes 606), the expected refusal of a whole target.
    private const ulong NotDamaged = 0x100000;

    private static (string Root, string Reports)? Setup() =>
        Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root && Environment.GetEnvironmentVariable("ARC_REPORT_ROOT") is { Length: > 0 } reports ? (root, reports) : null;

    /// <summary>Loads a report's save (taken at the report key) at the hero's cell of the report; the report's copy is rewritten to the kit's invented world, module and clock ids (the owner's file is never touched).
    /// <paramref name="whole"/> clears Virgil's hit-point damage in the copy: the healthy control.</summary>
    private static QuestWorld Load(string root, string reports, string report, CellCoord hero, bool whole = false)
    {
        var directory = Directory.CreateTempSubdirectory("triage-4598-").FullName;
        var first = QuestWorld.Open(root, Map, hero);
        var identity = first.Session.Capture().Identity;
        var text = File.ReadAllText(Path.Combine(reports, report, "save", "slot0000.json"));
        var saved = JsonNode.Parse(text)!.AsObject();
        if (whole)
        {
            foreach (var critter in saved["life"]!["critters"]!.AsArray())
                if (critter!["entity"]!.GetValue<string>() == Virgil) critter["hpDamage"] = 0;
            text = saved.ToJsonString();
        }
        text = text.Replace(saved["world"]!.GetValue<string>(), identity.World.Value.ToString()).Replace(saved["module"]!.GetValue<string>(), identity.Module.Value.ToString());
        var profile = first.Session.Capture().Clock.Profile;
        foreach (var (name, value) in new[] { ("sourceRevision", profile.SourceRevision), ("sourceDataSha256", profile.SourceDataSha256), ("startupResourceSha256", profile.StartupResourceSha256) })
            text = text.Replace(saved["clock"]![name]!.GetValue<string>(), value);
        File.WriteAllText(Path.Combine(directory, GameSessionSaveSlot.QuickSaveFileName), text);
        var loaded = first.LoadInto(Map, hero, GameSessionSaveSlot.QuickSave(directory));
        loaded.StartAi();
        loaded.Frames(60);
        return loaded;
    }

    /// <summary>The shown map's cast host as the viewer composes it (TerrainViewerSpellCast.SpellCasterNow): the companions stand on their live cells (placed), and the visitors are the companions whose home
    /// runtime map is another one (SpellVisitingCompanions). <paramref name="joinVirgil"/>: Virgil's own row joins as a visitor too (the counterfactual fix).</summary>
    private static (SessionSpellCaster Caster, AreaSpellCastMap Map) CastHost(QuestWorld world, bool joinVirgil)
    {
        var group = world.Group() ?? throw new AssertFailedException("no companion group");
        var runtimeMap = world.Area.Snapshot.RuntimeMap;
        var grid = (AreaGridSession)world.Hero.Session!;
        var map = new AreaSpellCastMap(world.Session, runtimeMap, grid.Snapshot, world.Area.Snapshot.Objects, world.Combat, () => world.HeroCell, () => null,
            placed: () => group.Companions.ToDictionary(c => c.Key, c => (ValueTuple<long, long>?)group.WorldCell(c.Speaker)),
            visitors: () => [.. group.Companions.Where(c => c.Template.Home.RuntimeMap != runtimeMap || joinVirgil && c.Entity == Virgil).Select(c => (c.Entity, c.Speaker.Row))]);
        var records = world.AimLive.Records ?? throw new AssertFailedException("no spell records");
        return (new SessionSpellCaster(world.Session, n => n >= 0 && n < records.Length ? records[n] : null, map, world.Events, _ => null), map);
    }

    /// <summary>A second AI host over the kit's scene with <paramref name="caster"/> as its cast host (the viewer's scene has the cast host; the kit's has none). Only its decisions are asked; it schedules nothing.</summary>
    private static AreaAiHost AiWith(QuestWorld world, SessionSpellCaster caster) =>
        new(world.Session, world.Ai.Scene with { Spells = () => caster }, world.Events, new AreaCombatWorld(world.Area.Snapshot.RuntimeMap, () => [], _ => null));

    private static readonly (string Report, int X, int Y, int Damage)[] Reports =
    [
        ("2026-12-13_11-50-30", 90249, 84090, 14),
        ("2026-12-13_11-51-41", 90168, 84092, 19),
        ("2026-12-13_11-54-34", 90228, 84192, 2),
    ];

    /// <summary>AC1/AC2 (#4582): in every report Virgil is the companion the hero leads, wounded by the saved damage, with his row on another window of map 1; the viewer's cast map has no object for him, so the
    /// area test fails with reason 0 (no "not damaged" message) and the pick finds nothing. The hero's self test passes. With his row joined the same test passes.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_players_spell_60_loses_Virgil_in_every_report()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        foreach (var (report, x, y, damage) in Reports)
        {
            var world = Load(root, reports, report, new(x, y));
            try
            {
                CollectionAssert.AreEqual(new[] { Virgil }, world.Session.QueryParty().Followers.Select(f => f.Entity).ToArray(), report);
                var companion = world.Group()!.Companions.Single(c => c.Entity == Virgil);
                Assert.AreEqual(2907, companion.Key.SourceIndex, "the log's pick 16:2907 is Virgil's mobile row");
                Assert.IsFalse(world.Area.Snapshot.Objects.Any(r => r.Key == companion.Key), "his row is not among the shown window's rows");
                Assert.AreEqual(world.Area.Snapshot.RuntimeMap, companion.Template.Home.RuntimeMap, "and his home is the same runtime map, so he is no visitor either");
                var (caster, map) = CastHost(world, joinVirgil: false);
                Assert.IsNull(map.Object(Virgil), report);
                Assert.IsNull(map.IdOf(companion.Key), "the screen pick's key 16:2907 has no cast id");
                Assert.AreEqual(new SpellTargetTest(false, 0), caster.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None), report);
                Assert.AreEqual(new SpellTargetTest(false, 0), caster.PickTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, null).Test, "the log's target-refused reason=0x0");
                // The hero is found by the same test: wounded he passes, whole he gets the expected "not damaged" refusal.
                var self = caster.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, SessionSpellCaster.Hero, SpellLocation.None);
                var heroDamage = map.Object(SessionSpellCaster.Hero)!.HitPointDamage;
                Assert.AreEqual(heroDamage > 0 ? new SpellTargetTest(true) : new SpellTargetTest(false, NotDamaged), self, $"{report}: hero damage {heroDamage}");

                var (joined, joinedMap) = CastHost(world, joinVirgil: true);
                var virgil = joinedMap.Object(Virgil)!;
                Assert.AreEqual((damage, SessionSpellCaster.Hero), (virgil.HitPointDamage, virgil.PcLeader), $"{report}: the saved damage on the runtime actor");
                var pick = joined.PickTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, null);
                Assert.AreEqual((Virgil, true), (pick.Object?.Id, pick.Test.Passes), report);
            }
            finally { world.Dispose(); }
        }
    }

    /// <summary>AC1/AC3 healthy control (#4582): with Virgil's damage cleared the viewer's map refuses him the same way (reason 0, a lost target); with his row joined the refusal is the expected one,
    /// "not damaged" (spell.mes 606).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Healthy_control_tells_the_lost_target_from_the_expected_refusal()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var (report, x, y, _) = Reports[0];
        var world = Load(root, reports, report, new(x, y), whole: true);
        try
        {
            var (caster, _) = CastHost(world, joinVirgil: false);
            Assert.AreEqual(new SpellTargetTest(false, 0), caster.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None));
            var (joined, joinedMap) = CastHost(world, joinVirgil: true);
            Assert.AreEqual(0, joinedMap.Object(Virgil)!.HitPointDamage);
            Assert.AreEqual(new SpellTargetTest(false, NotDamaged), joined.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None));
        }
        finally { world.Dispose(); }
    }

    /// <summary>AC2/AC3 (#4583): one AI heal decision of Virgil (0x4A8940, ledger SP1/SP2), out of combat, not waiting, fatigue full. With the viewer's cast map his spell book is not found, so his light-heal
    /// list is empty and the heal step does nothing; the NPC's own BEGIN test (#2655) of spell 60 at himself fails with reason 0. With his row joined the book (white necromancy rank 2) lists spell 60 and the
    /// heal step chooses it at Virgil; the BEGIN test passes.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Virgils_own_heal_step_misses_his_spell_book()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var (report, x, y, _) = Reports[0];
        var world = Load(root, reports, report, new(x, y));
        try
        {
            Assert.IsFalse(world.Session.QueryParty().Followers.Single().WaitFlag, "not set to wait");
            var (caster, _) = CastHost(world, joinVirgil: false);
            var (joined, _) = CastHost(world, joinVirgil: true);
            var windowAi = AiWith(world, caster);
            var joinedAi = AiWith(world, joined);
            var support = joinedAi.Support(Virgil);
            Assert.AreEqual((100, 30, 0, false), (support.FatiguePercent, support.CurrentFatigue, support.PoisonLevel, support.Mechanical), "fatigue full, not poisoned, not mechanical");
            Assert.IsTrue(support.MagickPoints > 0, "the spell half of the list build needs magick points");
            Assert.AreEqual(20, joinedAi.SupportParameters(Virgil).HealOthersChance, "parameter 14 (read only in combat mode)");
            Assert.IsNull(joinedAi.HealingItem(Virgil), "no heal skill tool in this save");

            Assert.IsNull(caster.Book(Virgil), "the viewer's cast map finds no book for Virgil");
            Assert.IsFalse(caster.AiKnows(Virgil, HealLight));
            Assert.AreEqual(0, windowAi.List(Virgil, AiActionList.HealingLight).Length);
            var windowHeal = AiSupportRules.Heal(windowAi, Virgil, world.Session.AiRolls, world.Session.Rules.Combat);
            Assert.IsFalse(windowHeal.Chose);
            Assert.AreEqual((Virgil, AiHealStep.Nothing), (windowHeal.Attempts[0].Target, windowHeal.Attempts[0].Step), "Virgil (61 % HP) reaches the light rung with an empty list");
            var begin = world.AimLive.Records![HealLight].Areas[0].Targets;
            Assert.AreEqual(CursorMask, begin);
            Assert.AreEqual(new SpellTargetTest(false, 0), caster.TestTarget(Virgil, HealLight, begin, Virgil, SpellLocation.None), "the NPC's BEGIN test (#2655) has no caster object either");

            Assert.AreEqual(2, joined.Book(Virgil)!.Ranks[12], "white necromancy rank 2");
            Assert.IsTrue(joined.AiKnows(Virgil, HealLight));
            CollectionAssert.Contains(joinedAi.List(Virgil, AiActionList.HealingLight).Select(e => e.Spell).ToArray(), HealLight);
            var joinedHeal = AiSupportRules.Heal(joinedAi, Virgil, world.Session.AiRolls, world.Session.Rules.Combat);
            Assert.IsTrue(joinedHeal.Chose, string.Join("; ", joinedHeal.Attempts.Select(a => $"{a.Target} {a.Step} {string.Join(",", a.Chooser?.Checks.Select(c => $"{c.Entry.Spell}:{c.Refusal}") ?? [])}")));
            Assert.AreEqual((AiHealStep.HealingLight, HealLight, Virgil), (joinedHeal.Attempts[^1].Step, joinedHeal.Choice!.Spell, joinedHeal.Choice.Target));
            Assert.IsTrue(joined.TestTarget(Virgil, HealLight, begin, Virgil, SpellLocation.None).Passes, "and the BEGIN test passes on the wounded Virgil");
        }
        finally { world.Dispose(); }
    }
}
