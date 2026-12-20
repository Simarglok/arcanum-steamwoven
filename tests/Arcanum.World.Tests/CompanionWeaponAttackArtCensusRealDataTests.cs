using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-2800 opt-in (<c>DAT_ROOT</c>): the installed weapon prototypes by weapon skill and use-art subtype (the weapon part an NPC
/// shows, WA1), against the attack ARTs of the installed bodies (names only, no content).
/// </summary>
[TestClass]
public sealed class CompanionWeaponAttackArtCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Installed_weapon_prototypes_by_skill_and_part()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var prototypes = ContentPrototypes.Open(stack);
        var groups = new SortedDictionary<(string Skill, int Range, uint Part), int>();
        foreach (var number in prototypes.Numbers)
        {
            var fields = CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields;
            if (fields?.Weapon is not { } weapon || fields.Item is not { } item) continue;
            var key = (weapon.Skill.ToString() + (weapon.Flags.HasFlag(CombatWeaponFlags.Boomerangs) ? "+returning" : ""), weapon.Range > 1 ? 2 : weapon.Range, (item.UseArtFragment >> 6) & 15u);
            groups[key] = groups.GetValueOrDefault(key) + 1;
        }
        foreach (var (key, count) in groups) Console.WriteLine($"ARC-COMBAT-2800 skill={key.Skill} range>1={key.Range} part={key.Part} protos={count}");
        // Reach melee weapons (range above 1, the spear case) and the ranged weapons (bow, firearms) show these parts, with the attack animation 20 (a returning throw is 14 and draws no weapon).
        var parts = groups.Where(g => !g.Key.Skill.StartsWith("Throwing", StringComparison.Ordinal)).Select(g => (int)g.Key.Part).Distinct().Order().ToArray();
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 5, 6, 7, 8, 10, 13 }, parts, "the installed weapon parts changed: update ledger CA1");
        CollectionAssert.AreEqual(new[] { 2 }, groups.Where(g => g.Key.Skill == "Melee" && g.Key.Range == 2).Select(g => (int)g.Key.Part).ToArray());
        // Bodies with a bare-hand stand, and of them those without the attack (20) ART of each part, by folder (first observation 2026-12-20, installed 1.0.7.4): every critter body has every part but firearm part 6
        // (five half-ogre bodies, whose wield the original refuses, WA8); a unique NPC body has few weapon slots.
        var expected = new Dictionary<string, (int Bodies, int[] Missing)>
        {
            ["art/critter/"] = (44, [0, 0, 0, 0, 5, 0, 0, 0, 0]),
            ["art/unique_npc/"] = (35, [26, 29, 34, 33, 27, 35, 31, 34, 32]),
        };
        foreach (var (folder, want) in expected)
        {
            var names = stack.Keys(folder).Where(k => k.EndsWith(".art", StringComparison.Ordinal) && k.Length >= folder.Length + 8).ToHashSet(StringComparer.Ordinal);
            var bodies = names.Where(k => k[^7] == 'x' && k[^6] == 'b' && k[^5] == 'a').Select(k => k[..^7]).Distinct().ToArray();
            var missing = parts.Select(part => bodies.Count(stem => !names.Contains($"{stem}x{char.ToLowerInvariant(HeroBody.WeaponCode(part, 0))}u.art"))).ToArray();
            Assert.AreEqual(want.Bodies, bodies.Length, folder);
            CollectionAssert.AreEqual(want.Missing, missing, $"{folder} bodies without the attack ART of parts {string.Join(",", parts)}: the installed bodies changed, update ledger CA1");
        }
    }
}
