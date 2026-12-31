using Arcanum.Data;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): which installed attack ARTs of a bow, pistol or rifle fire on within one swing (ledger ARC-COMBAT-6797): frames and action frames only, no content.</summary>
[TestClass]
public sealed class FiresOnArtCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Installed_bow_and_gun_attacks_fire_on()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var shapes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var totals = new SortedDictionary<AttackArtWeapon, (int All, int On)>();
        foreach (var folder in new[] { "art/critter/", "art/monster/", "art/unique_npc/" })
        foreach (var key in stack.Keys(folder).Where(k => k.EndsWith(".art", StringComparison.Ordinal) && k.Length >= folder.Length + 8 && k[^7] is 'x' or 's' && k[^5] is 'u' or 'v'))
        {
            var weapon = key[^6] switch { 'g' => AttackArtWeapon.Pistol, 'i' => AttackArtWeapon.Bow, 'k' => AttackArtWeapon.Rifle, _ => AttackArtWeapon.NoWeapon };
            if (weapon == AttackArtWeapon.NoWeapon) continue;
            var header = ArtDecoder.InspectHeader(stack.ReadStart(stack.Resolve(key).Winner!, ArtDecoder.HeaderBytes).Bytes!);
            var on = RealTimeCombatRules.FireOn(new AttackClip(header.FramesPerGroup, header.ActionFrame, 100, weapon)) is not null;
            var shape = $"{weapon} frames={header.FramesPerGroup} action={header.ActionFrame} on={on}";
            shapes[shape] = shapes.GetValueOrDefault(shape) + 1;
            var (all, fires) = totals.GetValueOrDefault(weapon);
            totals[weapon] = (all + 1, fires + (on ? 1 : 0));
        }
        foreach (var (shape, count) in shapes) Console.WriteLine($"ARC-COMBAT-6797 {shape} arts={count}");
        var prototypes = ContentPrototypes.Open(stack);
        foreach (var number in prototypes.Numbers)
            if (CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is { Weapon: { Skill: CombatWeaponSkill.Bow or CombatWeaponSkill.Firearms } weapon, Item: { } item })
                Console.WriteLine($"ARC-COMBAT-6797 proto={number} part={(item.UseArtFragment >> 6) & 15u} {weapon}");
        foreach (var (weapon, (all, fires)) in totals) Console.WriteLine($"ARC-COMBAT-6797 {weapon} arts={all} fire-on={fires}");
        Assert.AreEqual(3, totals.Count);
    }
}
