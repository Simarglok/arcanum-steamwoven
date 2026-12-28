using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Magic;

/// <summary>ARC-MAGIC-017 opt-in check of the installed original (DAT_ROOT = the game folder): the spells' eye-candy table against
/// the census in docs/formats/spell-eye-candy.md. Counts only; no game text.</summary>
[TestClass]
public sealed class SpellEyeCandyRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_eye_candy_table_matches_the_census()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var read = SpellEyeCandyTable.Open(stack);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, $"{read.Refusal}");
        var entries = read.Table!.Entries;
        Assert.AreEqual((SpellRecord.Count * SpellEyeCandyTable.PerSpell, 364), (entries.Count, entries.Count(e => e.Art is not null)));
        Assert.AreEqual("103/12/176/64/4/5", string.Join('/', Enumerable.Range(0, 6).Select(k => entries.Where((e, i) => i % 6 == k).Count(e => e.Art is not null))));
        Assert.AreEqual(80, Enumerable.Range(0, SpellRecord.CollegeSpells).Count(s => read.Table.Entry(s, SpellEyeCandyTable.Cast).Art is not null),
            "every college spell has a cast eye candy");
        Assert.AreEqual(0, Enumerable.Range(0, SpellRecord.CollegeSpells).Count(s => read.Table.Entry(s, SpellEyeCandyTable.SecondaryCast).Art is not null));
        Assert.AreEqual((356, 55, 249), (entries.Count(e => e.Art is { } a && EyeCandyArt.Translucent(a)),
            entries.Count(e => e.Art is { } a && EyeCandyArt.Scale(a) != EyeCandyArt.UnscaledIndex), entries.Count(e => e.Light is not null)));
        var withArt = entries.Where(e => e.Art is not null).ToArray();
        Assert.AreEqual(0, withArt.Count(e => (e.Flags & SpellEyeCandyFlags.Underlay) != 0 && (e.Flags & (SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Background)) != 0),
            "no installed entry has an underlay beside an overlay");
        Assert.AreEqual(2, withArt.Count(e => (e.Flags & (SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Underlay)) == 0),
            "two entries name an art without a part (nothing is placed)");
        Assert.AreEqual(64, withArt.Count(e => (e.Flags & SpellEyeCandyFlags.Forever) != 0));
    }

    // R6433-5: what the order of the parts among the bodies reaches.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_lists_have_underlays_backgrounds_and_foregrounds()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        foreach (var (name, read, expected) in new[] { ("spell", SpellEyeCandyTable.Open(stack), (21, 167, 341)), ("script", SpellEyeCandyTable.OpenScript(stack), (29, 16, 46)), ("trap", SpellEyeCandyTable.OpenTrap(stack), (0, 2, 13)), ("anim", SpellEyeCandyTable.OpenAnim(stack), (0, 0, 11)), ("weapon", SpellEyeCandyTable.OpenWeapon(stack), (0, 31, 34)) })
        {
            var entries = read.Table!.Entries;
            int With(SpellEyeCandyFlags part) => entries.Count(e => e.Art is not null && (e.Flags & part) != 0);
            Assert.AreEqual(expected, (With(SpellEyeCandyFlags.Underlay), With(SpellEyeCandyFlags.Background), With(SpellEyeCandyFlags.Foreground)), name);
        }
    }

    // TT8 (0x4BCB70): what a fired native trap (30000..30006) plays on its triggerer (entry 3 * n of the trap list) and on each victim (3 * n + 1); a shot's (30002) is a sound with no picture, the bow.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_traps_fire_with_these_pictures_and_sounds()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var table = SpellEyeCandyTable.OpenTrap(stack).Table!;
        string Of(int place) => string.Join(' ', Enumerable.Range(0, 7).Select(n => table.At(3 * n + place)).Select((e, n) => $"{30000 + n}:{(e.Art is null ? "-" : e.Flags)}/{e.Sound}/{e.Light}"));
        Assert.AreEqual("30000:-/-1/ 30001:Foreground, Translucent, Animates/24095/1 30002:-/4060/ 30003:-/4080/ 30004:Foreground, Translucent, Animates/24095/1 30005:Foreground, Background, Translucent, Animates/24105/1 30006:Foreground, Background, Translucent, Animates/-1/1", Of(0), "triggerer");
        Assert.AreEqual("30000:-/-1/ 30001:Foreground, Translucent, Animates/-1/ 30002:-/-1/ 30003:-/-1/ 30004:Foreground, Translucent, Animates/-1/ 30005:-/-1/ 30006:-/-1/", Of(1), "victim");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_missiles_match_the_census()
    {
        // ARC-MAGIC-018: the projectile entries (6·spell + 1) the casting goal launches as missiles (0x429C40); counts only.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var table = SpellEyeCandyTable.Open(stack).Table!;
        var missiles = Enumerable.Range(0, SpellRecord.Count).Select(s => (Spell: s, Entry: table.Entry(s, SpellEyeCandyTable.Projectile)))
            .Where(m => m.Entry.Art is not null).ToArray();
        Assert.AreEqual((12, 6), (missiles.Length, missiles.Count(m => m.Spell < SpellRecord.CollegeSpells)), "12 missiles, 6 of college spells");
        Assert.AreEqual("0,2,16,22,33,34", string.Join(',', missiles.Where(m => m.Spell < SpellRecord.CollegeSpells).Select(m => m.Spell)));
        Assert.AreEqual((11, 1, 0), (missiles.Count(m => m.Entry.ProjectileSpeed == 0), missiles.Count(m => m.Entry.ProjectileSpeed == 4),
            missiles.Count(m => m.Entry.ProjectileSpeed < 0)), "one speed of 4 steps, the rest take the default (4); none negative");
        Assert.IsTrue(missiles.All(m => EyeCandyArt.IsEyeCandy(m.Entry.Art!.Value) && EyeCandyArt.Rotation(m.Entry.Art.Value) == 0
            && EyeCandyArt.Number(m.Entry.Art.Value) + 3 < 0x200), "eye-candy arts whose four faced numbers fit");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_script_eye_candy_list_reads_and_has_entries_the_scripts_name()
    {
        // ARC-SCRIPT-1592: rules\ScriptEyeCandy.mes (0x5E2FB0) is read like the spell list; counts only, no game text.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var read = SpellEyeCandyTable.OpenScript(stack);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, $"{read.Refusal}");
        var entries = read.Table!.Entries;
        Console.WriteLine($"script eye candy entries={entries.Count} withArt={entries.Count(e => e.Art is not null)} animating={entries.Count(e => e.Art is not null && (e.Flags & SpellEyeCandyFlags.Animates) != 0)} "
            + $"forever={entries.Count(e => (e.Flags & SpellEyeCandyFlags.Forever) != 0)} lit={entries.Count(e => e.Light is not null)} sounds={entries.Count(e => e.Sound >= 0)}");
        Assert.AreEqual((75, 75, 75, 33, 13, 22), (entries.Count, entries.Count(e => e.Art is not null), entries.Count(e => e.Art is not null && (e.Flags & SpellEyeCandyFlags.Animates) != 0),
            entries.Count(e => (e.Flags & SpellEyeCandyFlags.Forever) != 0), entries.Count(e => e.Light is not null), entries.Count(e => e.Sound >= 0)));
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_animation_list_holds_the_blood_of_a_hit_as_eleven_entries()
    {
        // ARC-RENDER-1794: rules\AnimEyeCandy.mes (0x5DE670): entries 0 to 10 are the normal, poison, electrical, fire, fatigue and critical splotches, the undead and the clean effect and the damage tiers; counts and flags only.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var read = SpellEyeCandyTable.OpenAnim(stack);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, $"{read.Refusal}");
        var entries = read.Table!.Entries;
        Assert.AreEqual(11, entries.Count);
        Assert.IsTrue(entries.All(e => e.Art is not null && (e.Flags & (SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates)) == (SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates)), "every entry has art, a foreground part and animates");
        Assert.AreEqual(0, entries.Count(e => (e.Flags & (SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Underlay | SpellEyeCandyFlags.Forever)) != 0), "no background, underlay or looping entry");
        Assert.AreEqual(3, entries.Count(e => EyeCandyArt.Translucent(e.Art!.Value)), "the poison, electrical and fire splotches are translucent");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_weapon_list_names_a_hit_effect_for_the_tesla_rod_and_bronwycks_gun_only()
    {
        // ARC-RENDER-1990: rules\WeaponEyeCandy.mes (0x5DE610): 150 groups of five entries; the hit entries (kind 3, message 10g + 4) with art belong to two weapons, the Tesla Rod (prototype 6060) and Bronwyck's Gun (6069); counts and flags only.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var read = SpellEyeCandyTable.OpenWeapon(stack);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, $"{read.Refusal}");
        var entries = read.Table!.Entries;
        Assert.AreEqual(750, entries.Count);
        var hits = Enumerable.Range(0, entries.Count / 5).Where(g => entries[g * 5 + 3].Art is not null).Select(g => g + 6029 + 20).ToArray();
        CollectionAssert.AreEqual(new[] { 6060, 6069 }, hits);
        foreach (var prototype in hits)
        {
            var entry = entries[(prototype - 20 - 6029) * 5 + 3];
            Assert.AreEqual(SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Animates, entry.Flags & (SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Underlay | SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Forever), "both overlay parts, animating, not looping");
            Assert.IsTrue(EyeCandyArt.Translucent(entry.Art!.Value), "additive");
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_weapon_list_gives_a_projectile_speed_to_nine_weapons_only()
    {
        // ARC-RENDER-2035 (PF4, 0x435870 → 0x4CE300): the kind-2 entry (message 10g + 3) of the weapon list carries the weapon's projectile speed: Bronwyck's Gun (prototype 6069) 1, the eight weapons 6184 to 6191 2; every other entry none.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in eye-candy check; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var read = SpellEyeCandyTable.OpenWeapon(stack);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, $"{read.Refusal}");
        var entries = read.Table!.Entries;
        var withSpeed = Enumerable.Range(0, entries.Count).Where(i => entries[i].ProjectileSpeed != 0).ToArray();
        CollectionAssert.AreEqual(new[] { 6069 }.Concat(Enumerable.Range(6184, 8)).Select(prototype => (prototype - 20 - 6029) * 5 + 2).ToArray(), withSpeed);
        Assert.AreEqual(1, entries[withSpeed[0]].ProjectileSpeed);
        Assert.IsTrue(withSpeed.Skip(1).All(i => entries[i].ProjectileSpeed == 2));
    }
}
