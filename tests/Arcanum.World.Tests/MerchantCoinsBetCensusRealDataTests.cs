using System.Globalization;
using Arcanum.Data;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, the game folder): the installed NPCs whose coins can lie on a bet box (ledger R6545-1): their dialog opens the barter window, they have Gambling points and they hold coins themselves, which the
/// window shows when no substitute container takes the place of their own list. Counts only.
/// </summary>
[TestClass]
public sealed class MerchantCoinsBetCensusRealDataTests
{
    private const int NpcType = 16, GoldType = 8, DialogPoint = 9, ScriptsSlot = 31, ParentSlot = 37, SubstituteSlot = 83;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_merchants_that_gamble_and_show_their_own_coins()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var trading = stack.Keys().Where(key => key.EndsWith(".dlg", StringComparison.Ordinal))
            .Where(key => DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!.ToArray(), new DlgReaderOptions { Mode = DlgReadMode.Original }).Records
                .Any(record => System.Text.Encoding.Latin1.GetString([.. record.Text.Bytes]).StartsWith("b:", StringComparison.OrdinalIgnoreCase)))
            .Select(key => int.Parse(string.Concat(key[(key.LastIndexOf('/') + 1)..].TakeWhile(char.IsAsciiDigit)), CultureInfo.InvariantCulture)).ToHashSet();
        var catalog = WorldCatalog.Open(stack);
        int traders = 0, gamblers = 0, ownList = 0, withCoins = 0;
        var own = new List<string>();
        foreach (var map in catalog.Maps)
        {
            var objects = catalog.ReadMobiles(map).Objects;
            var gold = objects.Where(o => o.Type == GoldType).ToLookup(o => o.Fields.GetValueOrDefault(ParentSlot)?.Fingerprint);
            for (var index = 0; index < objects.Count; index++)
            {
                if (objects[index] is not { Type: NpcType, PrototypeNumber: { } number } npc || catalog.ReadPrototype(number).Prototype is not { } prototype) continue;
                var scripts = (npc.Fields.GetValueOrDefault(ScriptsSlot) ?? prototype.Fields.GetValueOrDefault(ScriptsSlot))?.Elements ?? [];
                if (!scripts.Any(e => e.Words.Count == 3 && e.Key == DialogPoint && trading.Contains((int)e.Words[2]))) continue;
                traders++;
                if (CombatFieldReader.Read(InstalledCompanions.Effective(npc, prototype, index)).Fields?.Critter is not { } critter || (critter.BasicSkills[(int)Skill.Gambling] & 0x3F) == 0) continue;
                gamblers++;
                if (npc.Fields.GetValueOrDefault(SubstituteSlot)?.Fingerprint is not null) continue;
                ownList++;
                own.Add($"{map.Name} prototype {number} inventory source {critter.InventorySource}");
                if (npc.OwnIdSha256 is { } id && gold[id].Any()) withCoins++;
            }
        }
        // A companion's window has the bet box too, and shows the coins the hero gave it.
        var companions = InstalledCompanions.Read(root).All.Count(one => one.Fields?.Critter is { } critter && (critter.BasicSkills[(int)Skill.Gambling] & 0x3F) != 0);
        Console.WriteLine($"companions with Gambling {companions}; trading dialogs {trading.Count}; traders {traders}; gamblers {gamblers}; without a substitute container {ownList}; holding coins {withCoins}: {string.Join("; ", own)}");
        Assert.AreEqual((86, 49, 2, 0, 3), (traders, gamblers, ownList, withCoins, companions), "the census changed: update ledger R6545-1");
    }
}
