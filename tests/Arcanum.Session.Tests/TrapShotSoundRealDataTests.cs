using Arcanum.Data.Audio;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>Opt-in (DAT_ROOT = the game folder): the arrow a trap's shot sounds as (<see cref="SessionSoundCues.TrapShotHit"/>) is the arrow of every installed bow. Numbers only.</summary>
[TestClass]
public sealed class TrapShotSoundRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void A_traps_arrow_sounds_as_the_material_hit_of_every_installed_bow()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = SoundCatalog.Open(stack).Catalog!;
        var prototypes = ContentPrototypes.Open(stack);
        const int arrowArt = 0x40000000, trapFiredSound = 4060;
        var bows = prototypes.Numbers.Where(n => CombatFieldReader.ReadPrototype(prototypes.Read, n).Fields?.Weapon is { Skill: CombatWeaponSkill.Bow, MissileArt: arrowArt }).ToArray();
        Assert.AreEqual(12, bows.Length, "the bows whose missile is the art of a trap's shot");
        foreach (var bow in bows)
        {
            var fields = ObjectSoundReader.ReadPrototype(prototypes.Read, bow).Fields!;
            Assert.AreEqual(trapFiredSound, fields.SoundEffect, $"bow {bow}: its shot is the sound a trap goes off with");
            for (var material = 0; material < SoundCueRules.MaterialCount; material++)
            {
                var hit = SoundCueRules.Item(ItemSoundAction.Hit, SessionSoundCues.Item(fields), new(material))!;
                Assert.AreEqual(SfxStatus.EmptyRecord, catalog.ResolveSfx(hit.Id).Status, $"bow {bow}: its own hit is empty");
                var trap = SessionSoundCues.TrapShotHit(new(3, 0, 0, material, 0, 0), null)!.Cue;
                Assert.AreEqual(hit.Unresolved, trap, $"bow {bow} on material {material}");
                Assert.IsTrue(catalog.ResolveSfx(trap.Id).Playable && catalog.ResolveSfx(trap.Id + 1).Playable, $"material {material}: installed files");
            }
        }
    }
}
