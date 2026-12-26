using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>ARC-MAGIC-5821 opt-in census (DAT_ROOT = the game folder): which installed spell records the two switches MG49 and MG50 reach. Numbers only.</summary>
[TestClass]
public sealed class DisintegrateCensusRealDataTests
{
    private const ulong NoPc = 0x20000000, Critter = 0x40;

    [TestMethod, TestCategory("RealData")]
    public void Only_record_34_destroys_by_an_eye_candy_and_says_no_pc_without_the_critter_bit()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        var records = Enumerable.Range(0, SpellRecord.Count).Select(number => SessionSpellRecords.Translate(spells.Data!.Records[number])).ToArray();
        // The object test runs with a self, object or radius bit (low 0x15) only.
        static bool Unread(ulong targets) => (targets & 0x15) != 0 && (targets & NoPc) != 0 && (targets & Critter) == 0;
        var noPc = records.SelectMany(r => r.Areas.Select((a, i) => (Where: $"{r.Data.Number}:area{i}", a.Targets))
            .Concat(r.Components.Select(c => (Where: $"{r.Data.Number}:{c.Action}{c.Index}", c.Area.Targets)))).Where(a => Unread(a.Targets)).ToArray();
        foreach (var (where, targets) in noPc) Console.WriteLine($"no-pc-unread {where} 0x{targets:X}");
        var destroys = records.Where(r => r.Components.Any(c => c.EyeCandy is { } eye && (eye.Play & SessionSpellCaster.PlayDestroy) != 0)).Select(r => r.Data.Number).ToArray();
        Console.WriteLine($"destroy-play-flag records={string.Join(",", destroys)}");
        CollectionAssert.AreEqual(new[] { 34 }, destroys);
        // The record names its BEGIN area for every action (area0 to area4 are the same words).
        CollectionAssert.AreEqual(Enumerable.Range(0, 5).Select(i => $"34:area{i}").ToArray(), noPc.Select(a => a.Where).ToArray());
        // An NPC with the record on the hero: the target rule of the real area, in both modes.
        var area = records[34].Areas[0];
        SpellTargetObject elf = new("oid:elf", SpellTargetObject.Npc, new(6, 5), HitPoints: 30), hero = new("pc", SpellTargetObject.Pc, new(5, 5), HitPoints: 30);
        bool Accepts(MagicAnomalyProfile profile, SpellTargetObject target) =>
            SpellTargetRules.Test(new(area, elf, elf, elf.Location, target), new NoWorld(), profile).Passes;
        Assert.IsTrue(Accepts(MagicAnomalyProfile.Original, hero), "the original's rule takes the hero although the record says no PC");
        Assert.IsFalse(Accepts(MagicAnomalyProfile.Steamwoven, hero));
        foreach (var profile in MagicAnomalyProfile.All) Assert.IsTrue(Accepts(profile, hero with { Id = "oid:orc", Type = SpellTargetObject.Npc }), profile.Name);
    }

    private sealed class NoWorld : ISpellTargetWorld
    {
        public SpellTargetObject? Object(string id) => null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
    }
}
