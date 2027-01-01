using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (DAT_ROOT = the game folder; ARC-SCRIPT-6947): the placed NPCs whose dumb test (0x45FC00) comes out otherwise by the effective intelligence than by the stored one, the primary stats a clamp before the effects would
/// change, and the placed NPCs whose effect list changes the gender or the race. Prints maps, prototypes and numbers, no original text.
/// </summary>
[TestClass]
public sealed class DullNpcCensusRealDataTests
{
    private const int DumbIntelligence = 4, IntelligenceStat = 4, GenderStat = 26, RaceStat = 27;

    [TestMethod, TestCategory("RealData")]
    public void The_npcs_dull_by_their_effects_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = catalog.PrototypeNumbers.ToDictionary(number => number, number => catalog.ReadPrototype(number).Prototype);
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaSpellCasterHost.AttachNpcEffectRules(session, AreaInsertDestroyOriginalTests.InstalledEffects(root));

        int npcs = 0, skipped = 0, dulled = 0, cleared = 0, mainMap = 0, genderOrRace = 0;
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var clamped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
        {
            var mobiles = catalog.ReadMobiles(map).Objects;
            for (var index = 0; index < mobiles.Count; index++)
            {
                var npc = mobiles[index];
                if (npc.Type != CombatFieldReader.NpcType || npc.PrototypeNumber is not { } number || prototypes.GetValueOrDefault((int)number) is not { } prototype) continue;
                var row = InstalledCompanions.Effective(npc, prototype, index);
                if (CombatFieldReader.Read(row).Fields is not { Critter: { } critter } fields || SessionCritterCombat.From(AreaConversationState.EntityId(row), fields).Combat is not { } built) { skipped++; continue; }
                npcs++;
                var list = session.QueryNpcEffects(built.Target);
                if (AreaAiHost.EffectChangesOf(list, GenderStat).Count + AreaAiHost.EffectChangesOf(list, RaceStat).Count > 0) genderOrRace++;
                for (var stat = 0; stat < 8; stat++)
                {
                    var range = CharacterStatRules.Range((CharacterRace)critter.BaseStats[RaceStat], (CharacterStat)stat);
                    var changes = AreaAiHost.EffectChangesOf(list, stat);
                    int Clamp(int value) => Math.Clamp(value, range.Minimum, range.Maximum);
                    var (after, before) = (Clamp(EffectModifiers.Apply(critter.BaseStats[stat], changes)), Clamp(EffectModifiers.Apply(Clamp(critter.BaseStats[stat]), changes)));
                    if (after == before) continue;
                    var line = $"stat={stat} prototype={number} stored={critter.BaseStats[stat]} original={after} clamped-first={before}";
                    clamped[line] = clamped.GetValueOrDefault(line) + 1;
                }
                var (stored, now) = (critter.BaseStats[IntelligenceStat], AreaWrittenCritterFields.Intelligence(session, row, fields)!.Value);
                if (stored <= DumbIntelligence == now <= DumbIntelligence) continue;
                if (now <= DumbIntelligence) dulled++; else cleared++;
                if (map.Name.Contains("Arcanum1-024", StringComparison.OrdinalIgnoreCase)) mainMap++;
                var kind = $"prototype={number} race={critter.BaseStats[RaceStat]} stored={stored} now={now}";
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            }
        }
        foreach (var (kind, count) in kinds) Console.WriteLine($"ARC-SCRIPT-6947 {kind} x{count}");
        foreach (var (line, count) in clamped) Console.WriteLine($"ARC-SCRIPT-6947 clamp {line} x{count}");
        Console.WriteLine($"ARC-SCRIPT-6947 npcs={npcs} skipped={skipped} dulled={dulled} cleared={cleared} main-map={mainMap} gender-or-race={genderOrRace} clamped={clamped.Values.Sum()}");
        Assert.AreEqual((0, 55, 0, 0), (skipped, dulled, cleared, genderOrRace), "NPCs without life facts, dull by their effects, clever by them, gender or race changed");
    }
}
