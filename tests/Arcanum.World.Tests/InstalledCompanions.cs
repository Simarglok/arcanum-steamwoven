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

/// <summary>The installed companions (DAT_ROOT = the game folder), for the opt-in census runs: one placed NPC per script and prototype, of every installed map, that a dialog or its own script can make a follower, with its recruit's sheet, combat build and weapons.</summary>
internal sealed class InstalledCompanions
{
    /// <param name="Build">The recruit's combat values, or null with <paramref name="Input"/> when its fields give no sheet.</param>
    /// <param name="Own">The weapon prototypes it has: its own and its inventory source's lines.</param>
    internal sealed record Companion(string Who, SessionCritterCombat? Build, CombatFields? Fields, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers) Input, int[] Own)
    {
        /// <summary>ARC-COMBAT-5649: what it holds as placed (every item whose parent it is), for the weight of its list.</summary>
        public IReadOnlyList<SessionSeedItem> Load { get; init; } = [];
        /// <summary>Its row, own fields over its prototype's.</summary>
        public AreaObjectRecord? Row { get; init; }
    }

    private const int DialogPoint = 9, ParentSlot = 37;

    internal required AreaHeroLoad Hero { get; init; }
    internal required IReadOnlyDictionary<int, SessionWearableItem> Weapons { get; init; }
    /// <summary>The weapon prototypes' fields by number, to build a companion that wields one.</summary>
    internal required IReadOnlyDictionary<int, CombatFields> WeaponFields { get; init; }
    internal required IReadOnlyList<Companion> All { get; init; }
    /// <summary>The row of a critter made from each installed prototype, by its file number.</summary>
    internal required Func<int, AreaObjectRecord?> Made { get; init; }

    internal static GameSessionOwner Session(string root, AreaHeroLoad hero)
    {
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, hero).Owner!;
        AreaSpellCasterHost.AttachNpcEffectRules(session, AreaInsertDestroyOriginalTests.InstalledEffects(root));
        return session;
    }

    internal static InstalledCompanions Read(string root)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        byte[] Bytes(string key) => stack.Read(stack.Resolve(key).Winner!).Bytes!.ToArray();
        var hero = AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Premade[0]);
        var barter = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;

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
        var weaponFields = new Dictionary<int, CombatFields>();
        foreach (var number in catalog.PrototypeNumbers)
        {
            if (catalog.ReadPrototype(number).Prototype is not { } prototype) continue;
            prototypes[number] = prototype;
            if (prototype.Type == CombatFieldReader.WeaponType && barter.Prototype(number) is { } fields && Weapon(number, fields) is { } facts) (all[number], weaponFields[number]) = (facts, fields);
        }
        var companions = new List<Companion>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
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
                if (!seen.Add(who)) continue;
                if (AreaAdvancement.Npc(who, fields, hero.Effects!) is not { } input || SessionCritterCombat.From(who, fields).Combat is not { } build) { companions.Add(new(who, null, null, default, []) { Row = Effective(o, prototype, i) }); continue; }

                var own = held[o.OwnIdSha256].Where(item => item.PrototypeNumber is not null).Select(item => item.PrototypeNumber!.Value)
                    .Concat(critter.InventorySource == 0 ? [] : (Arcanum.Data.Characters.InventorySourceRules.Read(barter.Sources, barter.Buy, critter.InventorySource, barter.Existing.Contains).Set?.Items ?? []).Select(item => item.BasicPrototype + 20))
                    .Where(all.ContainsKey).Distinct().Order().ToArray();
                var load = mobiles.Select((item, at) => (Item: item, At: at)).Where(held => Enum.IsDefined((SessionItemType)held.Item.Type) && held.Item.PrototypeNumber is { } number && prototypes.ContainsKey(number)
                        && held.Item.Fields.GetValueOrDefault(ParentSlot)?.Fingerprint is { } parent && parent == o.OwnIdSha256)
                    .Select(held => LoadItem($"oid:load:{companions.Count}:{held.At}", held.Item, prototypes[held.Item.PrototypeNumber!.Value], held.At)).ToArray();
                companions.Add(new(who, build, fields, input, own) { Load = load, Row = Effective(o, prototype, i) });
            }
        }
        return new() { Hero = hero, Weapons = all, WeaponFields = weaponFields, All = companions, Made = number => prototypes.TryGetValue(number, out var made) ? Effective(made, made, 0) : null };
    }

    // The weight facts of a held item, by the slots of the inventory view (AreaInventoryReader: weight 38, magic adjustment 39, complexity 45, the count of gold and ammunition 60).
    private static SessionSeedItem LoadItem(string entity, WorldObject item, WorldObject prototype, int index)
    {
        var fields = Effective(item, prototype, index).EffectiveFields.ToDictionary(field => field.Slot, field => (int)(field.Number ?? 0));
        var type = (SessionItemType)item.Type;
        return new(entity, new(new(type, item.PrototypeNumber!.Value, 0, 0), fields.GetValueOrDefault(38), fields.GetValueOrDefault(45), 0,
            type is SessionItemType.Gold or SessionItemType.Ammo ? fields.GetValueOrDefault(60) : null, []) { MagicWeight = fields.GetValueOrDefault(39), AmmoType = type == SessionItemType.Ammo ? fields.GetValueOrDefault(61) : null }, null);
    }

    private static SessionWearableItem? Weapon(int number, CombatFields fields) =>
        SessionEquipmentFacts.Wearable(new(SessionItemType.Weapon, number, fields.Object.Name, fields.Object.Description), fields);

    internal static AreaObjectRecord Effective(WorldObject instance, WorldObject prototype, int index)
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
