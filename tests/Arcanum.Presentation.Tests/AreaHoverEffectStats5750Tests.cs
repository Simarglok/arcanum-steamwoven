using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-UI-5750 (0x553F70 and 0x553D10 through the stat getter 0x4B0490, ledger OH11, AP5): the hover window's level, alignment and race carry the critter's effects over the stored values, clamped to the stat's
/// range. The fixture NPC is the AI tests' (level 1, alignment 0, race 0); invented rows and effects, no original data.
/// </summary>
[TestClass]
public sealed class AreaHoverEffectStats5750Tests
{
    private const int Number = 216;

    private static EffectChange Change(int stat, int value) => new(EffectAttributeKind.Stat, stat, EffectChangeOperator.Add, value);

    private static SessionLifeTarget Target(GameSessionOwner session, AreaObjectRecord row) =>
        SessionCritterCombat.From(AreaConversationState.EntityId(row), AreaWrittenCritterFields.Read(session, row)!).Combat!.Target;

    private static void Add(GameSessionOwner session, AreaObjectRecord row, params EffectChange[] changes) =>
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, Target(session, row), new SessionEffectDefinition(Number, [.. changes]), EffectCause.Item).Failure);

    private static AreaMessageEntry Window(GameSessionOwner session, AreaObjectRecord row)
    {
        var stats = AreaHoverWindow.CritterStats(session, row)!.Value;
        return AreaHoverWindow.CritterWindow("N", 375, new(AreaHoverWindow.NpcType, false, stats.Level, stats.Alignment, null, false, null, true))!;
    }

    [TestMethod]
    public void An_effect_on_the_alignment_moves_the_number_and_the_image_band()
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.IsTrue(Window(f.Session, f.RowA).SecondLine.EndsWith(": 0", StringComparison.Ordinal));
        Assert.AreEqual(AreaHoverWindow.AlignmentImages[3], Window(f.Session, f.RowA).Icon, "0 is in the fourth band");
        Add(f.Session, f.RowA, Change(AreaHoverWindow.AlignmentStat, -500));
        Assert.IsTrue(Window(f.Session, f.RowA).SecondLine.EndsWith(": -50", StringComparison.Ordinal), Window(f.Session, f.RowA).SecondLine);
        Assert.AreEqual(AreaHoverWindow.AlignmentImages[1], Window(f.Session, f.RowA).Icon, "-500 is in the second band");
        // The value the follow checks and the NPC's sheet read.
        var critter = AreaWrittenCritterFields.Read(f.Session, f.RowA)!.Critter!;
        Assert.AreEqual(AreaAiHost.AlignmentUnder(critter, f.Session.QueryNpcEffects(Target(f.Session, f.RowA))), AreaHoverWindow.CritterStats(f.Session, f.RowA)!.Value.Alignment);
        Assert.AreEqual(GameSessionFailure.None, f.Session.RemoveNpcEffect(f.Session.Version, Target(f.Session, f.RowA), Number).Failure);
        Assert.AreEqual(0, AreaHoverWindow.CritterStats(f.Session, f.RowA)!.Value.Alignment, "taken off");
    }

    [TestMethod]
    public void Level_and_race_carry_their_effects_and_every_value_stays_in_its_range()
    {
        using var f = AreaAiHostRebindTests.Open();
        Add(f.Session, f.RowA, Change(AreaHoverWindow.LevelStat, 4), Change(AreaHoverWindow.RaceStat, 2), Change(AreaHoverWindow.AlignmentStat, -40));
        Assert.AreEqual((5, -40, 2), AreaHoverWindow.CritterStats(f.Session, f.RowA));
        var fields = AreaWrittenCritterFields.Read(f.Session, f.RowA)!;
        Assert.AreEqual(16, AreaHoverWindow.CritterStats(fields, 12, f.Session.QueryNpcEffects(Target(f.Session, f.RowA))).Level, "over a follower's saved level");
        using var g = AreaAiHostRebindTests.Open();
        Add(g.Session, g.RowA, Change(AreaHoverWindow.LevelStat, 500), Change(AreaHoverWindow.RaceStat, 500), Change(AreaHoverWindow.AlignmentStat, -5000));
        Assert.AreEqual((51, -1000, 11), AreaHoverWindow.CritterStats(g.Session, g.RowA));
    }

    [TestMethod]
    public void A_created_critter_and_an_npc_of_another_map_read_the_effects_of_their_own_identity()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = f.RowA with { Key = new(CreatedObjectRows.Source, 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId("oid:critter:1"), 0) };
        var away = f.RowA with { Key = f.RowA.Key with { RuntimeMap = 77, ObjectIdSha256 = new string('7', 64) } };
        Add(f.Session, created, Change(AreaHoverWindow.AlignmentStat, -50));
        Add(f.Session, away, Change(AreaHoverWindow.AlignmentStat, -70));
        Assert.AreEqual((-50, -70, 0), (Alignment(created), Alignment(away), Alignment(f.RowA)));
        int Alignment(AreaObjectRecord row) => AreaHoverWindow.CritterStats(f.Session, row)!.Value.Alignment;
    }

    [TestMethod]
    public void An_effect_the_map_data_stores_counts()
    {
        using var f = AreaAiHostRebindTests.Open();
        AreaSpellCasterHost.AttachNpcEffectRules(f.Session, number => number == Number ? new(Number, true, [Change(AreaHoverWindow.AlignmentStat, -50)]) : null);
        static AreaFieldValue List(int slot, long value) => new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(0, [value])], null);
        var row = f.RowA with { EffectiveFields = [.. f.RowA.EffectiveFields.Where(field => field.Slot is not (46 or 47)), List(46, Number), List(47, (long)EffectCause.Item)] };
        Assert.AreEqual(-50, AreaHoverWindow.CritterStats(f.Session, row)!.Value.Alignment);
    }
}
