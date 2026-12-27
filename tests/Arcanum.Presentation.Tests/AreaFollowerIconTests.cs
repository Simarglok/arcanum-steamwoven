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
/// What a follower frame shows for a critter without a portrait (0x56B290 through the image chooser 0x553D10, ledger CH9, PA6, CHW25): the interface icon of its critter flags, else of its race. Invented rows
/// and flags, no original data.
/// </summary>
[TestClass]
public sealed class AreaFollowerIconTests
{
    private const int Undead = 0x4, Animal = 0x8, Monster = 0x8000, Mechanical = 0x20000000;

    private static void Flag(GameSessionOwner session, AreaObjectRecord row, int mask, bool on = true) =>
        Assert.AreEqual(GameSessionFailure.None, session.WriteObjectFlag(session.Version, AreaConversationState.EntityId(row), SessionObjectFlagField.Critter, mask, on).Failure);

    [TestMethod]
    public void A_map_npc_shows_the_icon_of_its_race()
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.IsNull(AreaPortraits.Shown(f.RowA, null, null, f.Session), "the row stores no portrait");
        Assert.AreEqual(375, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "a human");
        Assert.AreEqual(375, AreaHoverWindow.CritterIcon(null, f.RowA), "without a session: the stored fields");
        var target = SessionCritterCombat.From(AreaConversationState.EntityId(f.RowA), AreaWrittenCritterFields.Read(f.Session, f.RowA)!).Combat!.Target;
        Assert.AreEqual(GameSessionFailure.None, f.Session.AddNpcEffect(f.Session.Version, target,
            new SessionEffectDefinition(216, [new(EffectAttributeKind.Stat, AreaHoverWindow.RaceStat, EffectChangeOperator.Add, 6)]), EffectCause.Item).Failure);
        Assert.AreEqual(381, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "the race is the stat getter's: a half-orc under the effect");
    }

    [TestMethod]
    public void A_raised_or_summoned_critter_shows_the_icon_of_its_flags_as_they_are_now()
    {
        using var f = AreaAiHostRebindTests.Open();
        Flag(f.Session, f.RowA, Mechanical);
        Assert.AreEqual(434, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "a machine");
        Flag(f.Session, f.RowA, Animal);
        Assert.AreEqual(385, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "an animal before a machine");
        Flag(f.Session, f.RowA, Monster);
        Assert.AreEqual(383, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "a monster before an animal");
        Flag(f.Session, f.RowA, Undead);
        Assert.AreEqual(384, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "the undead first");
        Flag(f.Session, f.RowA, Undead, on: false);
        Assert.AreEqual(383, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "the flag taken off again");
    }

    [TestMethod]
    public void A_summoned_critter_shows_the_icon_of_its_own_identity()
    {
        using var f = AreaAiHostRebindTests.Open();
        var made = f.RowA with { Key = new(CreatedObjectRows.Source, 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId("oid:critter:1"), 0) };
        Flag(f.Session, made, Undead);
        Assert.IsNull(AreaPortraits.Shown(made, null, null, f.Session));
        Assert.AreEqual((384, 375), (AreaHoverWindow.CritterIcon(f.Session, made), AreaHoverWindow.CritterIcon(f.Session, f.RowA)), "the summoned one is undead, the map's NPC is not");
    }

    [TestMethod]
    public void A_mind_controlled_npc_keeps_its_own_icon()
    {
        using var f = AreaAiHostRebindTests.Open();
        const int MindControlled = 0x8000000;
        Flag(f.Session, f.RowA, Animal);
        Assert.AreEqual(GameSessionFailure.None, f.Session.WriteObjectFlag(f.Session.Version, AreaConversationState.EntityId(f.RowA), SessionObjectFlagField.Spell, MindControlled, true).Failure);
        Assert.AreEqual(385, AreaHoverWindow.CritterIcon(f.Session, f.RowA), "the spell flag chooses nothing (0x553D10 reads the critter flags)");
    }

    [TestMethod]
    public void Every_icon_is_among_the_frames_arts()
    {
        CollectionAssert.IsSubsetOf(new[] { 375, 376, 377, 378, 379, 380, 381, 382, 383, 384, 385, 434, 634 }, AreaFollowerFrameLayout.IconNumbers.ToArray());
    }

    /// <summary>The installed icons read and are 64 × 64, so the half size fills the portrait's 32 × 32.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_icons_fill_the_portraits_square_at_half_size()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        var content = AreaPortraitContent.Load(Path.Combine(root, "modules", "Arcanum.dat"), []);
        Assert.IsTrue(content.ArtReady, content.Detail);
        foreach (var number in AreaFollowerFrameLayout.IconNumbers)
        {
            var load = content.Art[number];
            Console.WriteLine($"icon {number}: {load.Status} {(load.Frames.Count > 0 ? $"{load.Frames[0].Width}x{load.Frames[0].Height}" : "")}");
        }
        foreach (var number in AreaFollowerFrameLayout.IconNumbers)
            Assert.AreEqual((64, 64), (content.Art[number].Frames[0].Width, content.Art[number].Frames[0].Height), $"icon {number}");
    }
}
