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
/// Opt-in ARC-MAGIC-4598 probe (<c>DAT_ROOT</c> = the game folder, <c>ARC_REPORT_ROOT</c> = the folder that holds the owner's Ctrl+B report folders, which stay local): it loads the
/// reports' saves in the viewer's own hosts without a window (<see cref="QuestWorld"/>) and asks the shown map's cast host, built as the viewer builds it, about the player's spell 60 at Virgil
/// (#4582) and the AI host about Virgil's own heal step (#4583). Virgil's map row lies in another window of the same runtime map (the Crash Site); since ARC-MAGIC-4644 the cast map joins him
/// there by his entity. The composition before the fix (visitors only of another home map) is the control. No game text is read into the repository or written.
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

    /// <summary>The shown map's cast host as the viewer composes it (TerrainViewerSpellCast.SpellCasterNow): the companions stand on their live cells and join as visitors (AreaCompanionGroup.CastVisitors,
    /// ARC-MAGIC-4644). <paramref name="homeOnly"/>: the composition before the fix, which joined only companions of another home map (the control).</summary>
    private static (SessionSpellCaster Caster, AreaSpellCastMap Map) CastHost(QuestWorld world, bool homeOnly = false)
    {
        var group = world.Group() ?? throw new AssertFailedException("no companion group");
        var runtimeMap = world.Area.Snapshot.RuntimeMap;
        var grid = (AreaGridSession)world.Hero.Session!;
        var map = new AreaSpellCastMap(world.Session, runtimeMap, grid.Snapshot, world.Area.Snapshot.Objects, world.Combat, () => world.HeroCell, () => null,
            placed: () => { var placed = new Dictionary<AreaObjectKey, (long X, long Y)?>(); group.PlaceForCast(placed); return placed; },
            visitors: () => homeOnly ? [.. group.Companions.Where(c => c.Template.Home.RuntimeMap != runtimeMap).Select(c => (c.Entity, c.Speaker.Row))] : group.CastVisitors());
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

    /// <summary>ARC-MAGIC-4644 (#4582): in every report Virgil is the companion the hero leads, wounded by the saved damage, with his row on another window of map 1; the viewer's cast map finds him by his entity,
    /// so the area test and the pick pass. The control without the other-window join fails with reason 0 (a lost target). The hero's self test is as before.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_players_spell_60_finds_Virgil_in_every_report()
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
                var (before, beforeMap) = CastHost(world, homeOnly: true);
                Assert.IsNull(beforeMap.Object(Virgil), report);
                Assert.AreEqual(new SpellTargetTest(false, 0), before.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None), "the log's target-refused reason=0x0");

                var (caster, map) = CastHost(world);
                var virgil = map.Object(Virgil)!;
                Assert.AreEqual((damage, SessionSpellCaster.Hero), (virgil.HitPointDamage, virgil.PcLeader), $"{report}: the saved damage on the runtime actor");
                Assert.AreEqual(Virgil, map.IdOf(companion.Key), "the screen pick's key 16:2907 has his cast id");
                var pick = caster.PickTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, null);
                Assert.AreEqual((Virgil, true), (pick.Object?.Id, pick.Test.Passes), report);
                // The hero is found by the same test: wounded he passes, whole he gets the expected "not damaged" refusal.
                var self = caster.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, SessionSpellCaster.Hero, SpellLocation.None);
                var heroDamage = map.Object(SessionSpellCaster.Hero)!.HitPointDamage;
                Assert.AreEqual(heroDamage > 0 ? new SpellTargetTest(true) : new SpellTargetTest(false, NotDamaged), self, $"{report}: hero damage {heroDamage}");
            }
            finally { world.Dispose(); }
        }
    }

    /// <summary>Healthy control (#4582): with Virgil's damage cleared the viewer's map refuses him with the expected reason, "not damaged" (spell.mes 606); the control without the join still loses him.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Healthy_control_tells_the_lost_target_from_the_expected_refusal()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var (report, x, y, _) = Reports[0];
        var world = Load(root, reports, report, new(x, y), whole: true);
        try
        {
            var (before, _) = CastHost(world, homeOnly: true);
            Assert.AreEqual(new SpellTargetTest(false, 0), before.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None));
            var (caster, map) = CastHost(world);
            Assert.AreEqual(0, map.Object(Virgil)!.HitPointDamage);
            Assert.AreEqual(new SpellTargetTest(false, NotDamaged), caster.TestTarget(SessionSpellCaster.Hero, HealLight, CursorMask, Virgil, SpellLocation.None));
        }
        finally { world.Dispose(); }
    }

    /// <summary>ARC-MAGIC-4644 (#4583): one AI heal decision of Virgil (0x4A8940, ledger SP1/SP2), out of combat, not waiting, fatigue full. With the viewer's cast map his spell book (white necromancy rank 2) is
    /// found, the light-heal list holds spell 60, the heal step chooses it at Virgil and the NPC's own BEGIN test (#2655) passes. The control without the join has no book and an empty list.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Virgils_own_heal_step_chooses_spell_60()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var (report, x, y, _) = Reports[0];
        var world = Load(root, reports, report, new(x, y));
        try
        {
            Assert.IsFalse(world.Session.QueryParty().Followers.Single().WaitFlag, "not set to wait");
            var (before, _) = CastHost(world, homeOnly: true);
            var (joined, _) = CastHost(world);
            var windowAi = AiWith(world, before);
            var joinedAi = AiWith(world, joined);
            var support = joinedAi.Support(Virgil);
            Assert.AreEqual((100, 30, 0, false), (support.FatiguePercent, support.CurrentFatigue, support.PoisonLevel, support.Mechanical), "fatigue full, not poisoned, not mechanical");
            Assert.IsTrue(support.MagickPoints > 0, "the spell half of the list build needs magick points");
            Assert.AreEqual(20, joinedAi.SupportParameters(Virgil).HealOthersChance, "parameter 14 (read only in combat mode)");
            Assert.IsNull(joinedAi.HealingItem(Virgil), "no heal skill tool in this save");

            Assert.IsNull(before.Book(Virgil), "without the join the cast map finds no book");
            Assert.AreEqual(0, windowAi.List(Virgil, AiActionList.HealingLight).Length);
            var windowHeal = AiSupportRules.Heal(windowAi, Virgil, world.Session.AiRolls, world.Session.Rules.Combat);
            Assert.AreEqual((Virgil, AiHealStep.Nothing), (windowHeal.Attempts[0].Target, windowHeal.Attempts[0].Step), "Virgil (61 % HP) reaches the light rung with an empty list");
            var begin = world.AimLive.Records![HealLight].Areas[0].Targets;
            Assert.AreEqual(CursorMask, begin);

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
