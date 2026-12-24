using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-AI-5508 census (DAT_ROOT = the game folder): for the placed NPCs of every installed map a dialog or their own script can make a follower, the weapon the best-items choice takes with the recruit's skills (the old reading) and with
/// those of the sheet its scheme bought at the level it has then, up to level 50: among the weapons it has (its own and its inventory source's lines), and for every pair of installed weapons it may wear (the hero can give it any), whether the winner is
/// another one at level 50. With ammunition for each; the art check is left out. Prints prototype numbers and script file names, no original text.</summary>
[TestClass]
public sealed class LevelledWeaponChoiceCensusRealDataTests
{
    private const int DialogPoint = 9, ParentSlot = 37, MaxLevel = 50;

    [TestMethod, TestCategory("RealData")]
    public void The_companions_whose_weapon_choice_changes_with_their_level_are_listed()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        byte[] Bytes(string key) => stack.Read(stack.Resolve(key).Winner!).Bytes!.ToArray();
        var hero = AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Premade[0]);
        var barter = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, hero).Owner!;
        AreaSpellCasterHost.AttachNpcEffectRules(session, AreaInsertDestroyOriginalTests.InstalledEffects(root));

        // The scripts that can make a follower, by number: a dialog with the join action, a script with the make-follow action.
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        static int Number(string key) => int.Parse(Path.GetFileName(key)[..5], System.Globalization.CultureInfo.InvariantCulture);
        static bool Numbered(string key) => Path.GetFileName(key) is { Length: > 5 } name && name[..5].All(char.IsAsciiDigit);
        var dialogs = stack.Keys("dlg/").Where(k => k.EndsWith(".dlg", StringComparison.Ordinal) && Numbered(k) && join.IsMatch(Encoding.Latin1.GetString(Bytes(k))))
            .GroupBy(Number).ToDictionary(g => g.Key, g => Path.GetFileNameWithoutExtension(g.First()));
        var scripts = stack.Keys("scr/").Where(k => k.EndsWith(".scr", StringComparison.Ordinal) && Numbered(k)
                && ScrProgram.Read(Bytes(k)).Program is { } program && program.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.MakeFollow || l.OnFalse.Type == ScrCatalogue.Action.MakeFollow))
            .GroupBy(Number).ToDictionary(g => g.Key, g => Path.GetFileNameWithoutExtension(g.First()));

        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject>();
        var all = new SortedDictionary<int, SessionWearableItem>();
        foreach (var number in catalog.PrototypeNumbers)
        {
            if (catalog.ReadPrototype(number).Prototype is not { } prototype) continue;
            prototypes[number] = prototype;
            if (prototype.Type == CombatFieldReader.WeaponType && barter.Prototype(number) is { } fields && Weapon(number, fields) is { } facts) all[number] = facts;
        }
        var ammunition = Enumerable.Range(0, SessionAmmoRecord.AmmoTypes).ToDictionary(type => type, _ => 1000);
        var companions = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var rearmed = new SortedSet<string>(StringComparer.Ordinal);
        var gifts = 0;
        foreach (var map in catalog.Maps)
        {
            var mobiles = catalog.ReadMobiles(map).Objects;
            var held = mobiles.Where(o => o.Type == CombatFieldReader.WeaponType).ToLookup(o => o.Fields.GetValueOrDefault(ParentSlot)?.Fingerprint);
            for (var i = 0; i < mobiles.Count; i++)
            {
                if (mobiles[i] is not { Type: CombatFieldReader.NpcType, PrototypeNumber: { } p } o || !prototypes.TryGetValue(p, out var prototype)) continue;
                if (CombatFieldReader.Read(Effective(o, prototype, i)).Fields is not { Critter: { } critter } fields) continue;
                var names = fields.Object.ScriptAttachments.Where(a => a.Script > 0).Select(a => a.Point == DialogPoint && dialogs.TryGetValue(a.Script, out var d) ? "dlg:" + d
                    : scripts.TryGetValue(a.Script, out var s) ? $"scr{a.Point}:" + s : null).OfType<string>().Distinct().ToArray();
                if (names.Length == 0) continue;
                var who = $"{string.Join('+', names)}:{p}";
                if (companions.ContainsKey(who)) continue;
                if (AreaAdvancement.Npc(who, fields, hero.Effects!) is not { } input || SessionCritterCombat.From(who, fields).Combat is not { } build) { companions[who] = "no sheet"; continue; }

                var own = held[o.OwnIdSha256].Where(item => item.PrototypeNumber is not null).Select(item => item.PrototypeNumber!.Value)
                    .Concat(critter.InventorySource == 0 ? [] : (Arcanum.Data.Characters.InventorySourceRules.Read(barter.Sources, barter.Buy, critter.InventorySource, barter.Existing.Contains).Set?.Items ?? []).Select(item => item.BasicPrototype + 20))
                    .Where(all.ContainsKey).Distinct().Order().ToArray();
                var wearer = build.Wearer(build.Loaded.Conditions);
                EquipmentCandidate Candidate(int n) => new(all[n].Item) { Worth = all[n].Worth, Throwable = all[n].Throwable, Weight = all[n].Weight };
                bool Wears(int n) => EquipmentRules.CheckWear(all[n].Item, EquipmentSlot.Weapon, wearer, new Dictionary<EquipmentSlot, EquipmentItem>()) == EquipmentRefusal.None;
                EquipmentChooser Chooser(SessionCritterCombat npc) => npc.Chooser(build.Loaded) with { Ammunition = ammunition };
                int? Best(EquipmentChooser chooser) =>
                    EquipmentChoice.ChooseBest(EquipmentSlot.Weapon, own.Select(Candidate).ToArray(), at => Wears(own[at]), null, chooser) is { } index ? own[index] : null;
                var recruit = Chooser(session.WithNpcEffects(build));
                var last = Best(recruit);
                var line = $"{last?.ToString() ?? "none"}";
                for (var level = input.Loaded.Sheet.Level; level < MaxLevel; level++)
                {
                    if (session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1)).Disposition != GameSessionDisposition.Changed) break;
                    if (Best(Chooser(session.Levelled(build))) is var best && best == last) continue;
                    line += $" {level + 1}:{last?.ToString() ?? "none"}>{best?.ToString() ?? "none"}";
                    last = best;
                    rearmed.Add(who);
                }
                var levelled = Chooser(session.Levelled(build));
                var every = all.Keys.Where(Wears).Select(n => (Before: EquipmentChoice.WeaponScore(Candidate(n), recruit), After: EquipmentChoice.WeaponScore(Candidate(n), levelled))).ToArray();
                int pairs = 0, flips = 0;
                for (var a = 0; a < every.Length; a++)
                    for (var b = a + 1; b < every.Length; b++)
                    {
                        pairs++;
                        if (every[b].Before >= every[a].Before != every[b].After >= every[a].After) flips++;
                    }
                if (flips > 0) gifts++;
                static string Levels(EquipmentChooser c) => $"{c.MeleeLevel}/{c.BowLevel}/{c.ThrowingLevel}/{c.FirearmsLevel}";
                companions[who] = $"level={input.Loaded.Sheet.Level} scheme={input.Loaded.AutoLevelScheme} levels={Levels(recruit)}>{Levels(levelled)} own=[{string.Join(',', own)}] {line} pairs={flips}/{pairs}";
            }
        }
        foreach (var (who, line) in companions) Console.WriteLine($"ARC-AI-5508 {who} {line}");
        Assert.AreEqual(38, companions.Count, "script and prototype pairs (ARC-WORLD-5507)");
        // First observation 2026-12-24 (installed 1.0.7.4 data): Doc Roberts takes 6051 for 6053 at level 45; no other companion changes among the weapons it has, and for 21 some pair of given weapons has another winner.
        CollectionAssert.AreEqual(new[] { "scr9:01280docroberts:17102" }, rearmed.ToArray());
        StringAssert.Contains(companions["scr9:01280docroberts:17102"], "6053 45:6053>6051 ");
        Assert.AreEqual(21, gifts);
    }

    private static SessionWearableItem? Weapon(int number, CombatFields fields) =>
        SessionEquipmentFacts.Wearable(new(SessionItemType.Weapon, number, fields.Object.Name, fields.Object.Description), fields);

    private static AreaObjectRecord Effective(WorldObject instance, WorldObject prototype, int index)
    {
        static AreaFieldValue Value(int slot, WorldFieldValue v, AreaValueOrigin origin) =>
            new(slot, (AreaPresence)((int)v.Presence + 1), origin, v.Number, v.Elements.Select(e => new AreaSparseElement(e.Key, e.Words)).ToArray(), v.Fingerprint);
        var effective = instance.Fields.Keys.Union(prototype.Fields.Keys).Order()
            .Select(slot => instance.Fields.TryGetValue(slot, out var own) ? Value(slot, own, AreaValueOrigin.Instance) : Value(slot, prototype.Fields[slot], AreaValueOrigin.Prototype))
            .ToArray();
        return new(new("", 0, AreaSourceKind.Mobile, null, index, 0, instance.OwnIdSha256, 0), 119, instance.Type, instance.PrototypeNumber ?? 0,
            "", "", "", "", AreaScope.Unknown, null, null, null, Arcanum.Data.Area.AreaDisposition.ContextOnly, [], effective, true, true, true);
    }
}
