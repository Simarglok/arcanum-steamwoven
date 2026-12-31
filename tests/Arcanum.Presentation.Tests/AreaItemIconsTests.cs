using Arcanum.Session;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Simulation.Equipment;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-032: the fields the type icon (0x554C20, ledger HK17) reads from an item's stored fields; invented items.</summary>
[TestClass]
public sealed class AreaItemIconsTests
{
    private static CombatFields Item(int type, int complexity, uint flags, uint inventoryArt = 0, uint useArt = 0) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields(type, 15000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(flags, 1, 1, 0, complexity, 3, 0, [], 0, 0, inventoryArt, useArt), null, null, null, null, null, null);

    [TestMethod]
    public void Identified_is_complexity_zero_or_less_the_stored_flag_or_the_session_mark()
    {
        Assert.IsTrue(AreaItemIcons.Facts(Item(5, 0, 0), false).Identified, "neutral items are always identified");
        Assert.IsTrue(AreaItemIcons.Facts(Item(5, -5, 0), false).Identified, "technological items too");
        Assert.IsFalse(AreaItemIcons.Facts(Item(5, 5, 0x40), false).Identified, "a magickal item needs the flag");
        Assert.IsTrue(AreaItemIcons.Facts(Item(5, 5, 0x1), false).Identified, "the stored flag 0x1");
        Assert.IsTrue(AreaItemIcons.Facts(Item(5, 5, 0), true).Identified, "the session's identification mark");
        Assert.IsTrue(AreaItemIcons.Facts(Item(5, 5, 0x40), false).Hexed, "item flag 0x40");
        // Not identified: a magickal hexed weapon shows the plain magick icon; identified, the hexed one.
        Assert.AreEqual(392, HotkeyBarRules.ItemTypeIcon(AreaItemIcons.Facts(Item(5, 5, 0x40), false)));
        Assert.AreEqual(HotkeyBarRules.HexedIcon, HotkeyBarRules.ItemTypeIcon(AreaItemIcons.Facts(Item(5, 5, 0x40), true)));
        // ARC-UI-035: the item window's name colour (0x554F10).
        Assert.AreEqual(AreaMessageColour.Hexed, AreaItemIcons.NameColour(AreaItemIcons.Facts(Item(5, 5, 0x40), true)), "identified and hexed: orange");
        Assert.AreEqual(AreaMessageColour.Magick, AreaItemIcons.NameColour(AreaItemIcons.Facts(Item(5, 5, 0x40), false)), "hexed but not identified: magick blue");
        Assert.AreEqual(AreaMessageColour.Magick, AreaItemIcons.NameColour(AreaItemIcons.Facts(Item(5, 5, 0), false)));
        Assert.AreEqual(AreaMessageColour.Hexed, AreaItemIcons.NameColour(AreaItemIcons.Facts(Item(5, -5, 0x40), false)), "a technological item counts as identified");
        Assert.AreEqual(AreaMessageColour.White, AreaItemIcons.NameColour(AreaItemIcons.Facts(Item(5, -5, 0), false)));
    }

    [TestMethod]
    public void A_key_ring_has_the_picture_1_without_a_key_and_the_picture_0_with_one()
    {
        // 0x466BD0: bits 17 to 27 of the art id are the number; every other bit stays, and no other item's picture changes.
        const uint art = CombatItemArt.ItemArtType << 28 | 1u << 17 | 0x1C1;
        Assert.AreEqual(art, CombatItemArt.KeyRing(true, art, false));
        Assert.AreEqual(art & ~0x20000u, CombatItemArt.KeyRing(true, art, true));
        Assert.AreEqual(art, CombatItemArt.KeyRing(true, art & ~0x20000u, false), "emptied again");
        Assert.AreEqual(art, CombatItemArt.KeyRing(false, art, true));
        Assert.AreEqual(0x20000u, CombatItemArt.KeyRing(true, 0x20000u, true), "no item art");
    }

    [TestMethod]
    public void A_plain_prototype_reads_as_the_hexed_magickal_item_the_session_kept_for_it()
    {
        // ARC-WORLD-4191: the Hexed Dagger is a plain dagger prototype (complexity 0, no flags) whose map instance is magickal and hexed; away from the map the session's row says so.
        var plain = Item(5, 0, 0);
        Assert.IsTrue(AreaItemIcons.Facts(plain, false).Identified, "the bare prototype reads as an ordinary item");
        var kept = new SessionItemWeight(20, 0, 20, true, 30688);
        var shown = AreaItemNames.Tracked(plain, kept)!;
        var notIdentified = AreaItemIcons.Facts(shown, false);
        Assert.IsFalse(notIdentified.Identified);
        Assert.IsTrue(notIdentified.Hexed);
        Assert.AreEqual(AreaMessageColour.Magick, AreaItemIcons.NameColour(notIdentified), "blue until identified");
        Assert.AreEqual(392, HotkeyBarRules.ItemTypeIcon(notIdentified));
        var identified = AreaItemIcons.Facts(shown, true);
        Assert.AreEqual(AreaMessageColour.Hexed, AreaItemIcons.NameColour(identified), "orange once identified");
        Assert.AreEqual(HotkeyBarRules.HexedIcon, HotkeyBarRules.ItemTypeIcon(identified));
        // A row that says nothing of the item, or no row, leaves the prototype as it is.
        Assert.AreSame(plain, AreaItemNames.Tracked(plain, new SessionItemWeight(20)));
        Assert.AreSame(plain, AreaItemNames.Tracked(plain, null));
        Assert.IsNull(AreaItemNames.Tracked(null, kept));
    }

    [TestMethod]
    public void The_subtype_and_coverage_come_from_the_item_art_ids()
    {
        // An item art id (class 6): the use-art fragment's subtype is bits 6..9, the inventory art's coverage bits 14..16.
        var facts = AreaItemIcons.Facts(Item(7, 0, 0, inventoryArt: 0x60000000u | (5u << 14) | (1u << 12), useArt: 0x60000000u | (8u << 6)), false);
        Assert.AreEqual((8, 5, 3), (facts.UseArtSubtype, facts.Coverage, facts.Discipline));
        Assert.AreEqual(411, HotkeyBarRules.ItemTypeIcon(facts), "a ring");
        var other = AreaItemIcons.Facts(Item(5, 0, 0, inventoryArt: 0x40000000u | (5u << 14), useArt: 0x40000000u | (8u << 6)), false);
        Assert.AreEqual((0, 0), (other.UseArtSubtype, other.Coverage), "an art id of another class reads 0 (0x5044F0, 0x504570)");
    }

    private const string ListedElixir = "i_elixir_of_hypnotic_suggestion.ART", RealElixir = "i_elixr_of_hypnotic_suggestion.ART";
    // Type 4, number 64: 64 + 20 × 50 × 4 = 4064, in the inventory place.
    private const uint ElixirArt = 0x60000000u | 4u | (1u << 12) | (64u << 17);

    // A game folder with the item name table and the given item arts; the inventory art as the item windows read it.
    private static (AreaInterfaceFrame? Frame, string Detail) SyntheticFrame(uint art, string table, params (string Name, byte[] Bytes)[] files)
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-6299-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            var entries = files.Select(file => (Name: "art\\item\\" + file.Name.ToLowerInvariant(), file.Bytes)).Append((Name: "art\\item\\item_inven.mes", Bytes: System.Text.Encoding.ASCII.GetBytes(table)));
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat([.. entries.OrderBy(entry => entry.Name, StringComparer.Ordinal)]));
            var opened = ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!);
            Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
            using var icons = new AreaItemIcons(opened.Stack!);
            return icons.InventoryFrame(new SessionItemKind(SessionItemType.Generic, 10131, 0, 0), Item(12, 0, 0, art));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void The_misspelled_elixir_reads_its_real_file_and_a_source_with_the_listed_name_wins()
    {
        var table = $"{{4064}}{{{ListedElixir}}}\n{{4065}}{{i_elixir_of_health.art}}\n";
        var real = SyntheticFrame(ElixirArt, table, (RealElixir, AreaOwnerFixture.Art(20, 32, 0, 0, false)));
        Assert.AreEqual((20, 32), (real.Frame?.Width, real.Frame?.Height), real.Detail);
        var listed = SyntheticFrame(ElixirArt, table, (RealElixir, AreaOwnerFixture.Art(20, 32, 0, 0, false)), (ListedElixir, AreaOwnerFixture.Art(10, 12, 0, 0, false)));
        Assert.AreEqual((10, 12), (listed.Frame?.Width, listed.Frame?.Height), listed.Detail);
        // No similar name is searched for.
        var other = SyntheticFrame(ElixirArt + (1u << 17), table, ("i_elixr_of_health.art", AreaOwnerFixture.Art(8, 8, 0, 0, false)));
        Assert.IsNull(other.Frame);
        StringAssert.Contains(other.Detail, "missing");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_elixir_of_hypnotic_suggestion_has_its_picture()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrEmpty(root)) { Assert.Inconclusive("DAT_ROOT = the installed game folder"); return; }
        using var icons = new AreaItemIcons(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var (frame, detail) = icons.InventoryFrame(new SessionItemKind(SessionItemType.Generic, 10131, 0, 0), Item(12, 0, 0, ElixirArt));
        Assert.AreEqual((20, 32), (frame?.Width, frame?.Height), detail);
    }

    // Number 7 of subtype 1: a sword of the synthetic tables, in the inventory place 1 or the paper-doll place 2.
    private static uint WornNumber(uint type, uint place, uint palette = 0) => 0x60000000u | type | (palette << 4) | (1u << 6) | (place << 12) | (7u << 17);

    private static CombatFields Wearable(int type, uint inventoryArt, uint? paperDoll)
    {
        var fields = Item(type, 0, 0, inventoryArt);
        return fields with { Item = fields.Item! with { PaperDollArt = paperDoll } };
    }

    [TestMethod]
    public void A_worn_weapon_or_armour_has_its_paper_doll_picture_and_any_other_item_its_inventory_picture()
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-6179-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            // 7 + 20 x 1 = 27 is the weapon; 27 + 20 x 50 x 2 = 2027 the armour.
            (string Name, byte[] Bytes)[] entries =
            [
                ("art\\item\\i_armour.art", AreaOwnerFixture.Art(40, 60, 0, 0, false)), ("art\\item\\i_sword.art", AreaOwnerFixture.Art(20, 32, 0, 0, false)),
                ("art\\item\\item_inven.mes", System.Text.Encoding.ASCII.GetBytes("{27}{i_sword.art}\n{2027}{i_armour.art}\n{28}{i_sword.art}\n")),
                ("art\\item\\item_paper.mes", System.Text.Encoding.ASCII.GetBytes("{27}{p_sword.art}\n{2027}{p_armour.art}\n{28}{p_gone.art}\n")),
                ("art\\item\\p_armour.art", AreaOwnerFixture.Art(100, 150, 0, 0, false)), ("art\\item\\p_sword.art", AreaOwnerFixture.Art(24, 100, 0, 0, false)),
            ];
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat(entries));
            using var icons = new AreaItemIcons(ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Stack!);
            var kind = new SessionItemKind(SessionItemType.Weapon, 6000, 0, 0);
            (int, int)? Size(CombatFields fields) => icons.WornFrame(kind, fields) is { Frame: { } frame, Failure: null } ? (frame.Width, frame.Height) : null;

            Assert.AreEqual((24, 100), Size(Wearable(5, WornNumber(0, 1), WornNumber(0, 2))), "a weapon, field 0x71");
            Assert.AreEqual((100, 150), Size(Wearable(7, WornNumber(2, 1), WornNumber(2, 2))), "armour, field 0x97");
            Assert.AreEqual((20, 32), Size(Wearable(14, WornNumber(0, 1), null)), "another type has no such field");
            var plain = icons.InventoryFrame(kind, Wearable(5, WornNumber(0, 1), WornNumber(0, 2))).Frame;
            Assert.AreEqual((20, 32), (plain?.Width, plain?.Height), "the grid's picture stays the inventory one");

            foreach (var unread in new[] { WornNumber(0, 2) + (1u << 17), 0u })
            {
                var (frame, _, failure) = icons.WornFrame(kind, Wearable(5, WornNumber(0, 1), unread));
                Assert.AreEqual((20, 32), (frame?.Width, frame?.Height), "a picture that does not read falls back to the inventory one");
                StringAssert.Contains(failure, $"0x{unread:X8}");
            }
        }
        finally { root.Delete(true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_installed_weapon_and_armour_prototype_has_a_paper_doll_picture_that_fits_its_slot()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrEmpty(root)) { Assert.Inconclusive("DAT_ROOT = the installed game folder"); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var prototypes = ContentPrototypes.Open(stack);
        using var icons = new AreaItemIcons(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!, new(MaxRgbaBytes: 256L << 20, MaxPrototypes: 8192));
        var (worn, wrong) = (0, new List<string>());
        foreach (var number in prototypes.Numbers)
        {
            if (CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is not { Item: { PaperDollArt: { } art } item } fields) continue;
            worn++;
            var (frame, _, failure) = icons.WornFrame(new SessionItemKind((SessionItemType)fields.Object.Type, number, 0, 0), null);
            var slot = fields.Object.Type == 5 ? EquipmentSlot.Weapon : CombatItemArt.Coverage(item.InventoryArt) switch
            {
                0 => EquipmentSlot.Armor, 1 => EquipmentSlot.Shield, 2 => EquipmentSlot.Helmet, 3 => EquipmentSlot.Gauntlets, 4 => EquipmentSlot.Boots, 5 => EquipmentSlot.Ring1, _ => EquipmentSlot.Medallion,
            };
            var place = AreaInventoryDrag.SlotRects[slot];
            if (failure is not null || frame is null || frame.Width > place.Width || frame.Height > place.Height) wrong.Add($"{number} 0x{art:X8} {slot} {frame?.Width}x{frame?.Height} {failure}");
        }
        Console.WriteLine($"worn pictures {worn}, not right {wrong.Count}: {string.Join("; ", wrong.Take(20))}");
        Assert.IsTrue(worn > 400, $"{worn}");
        Assert.AreEqual(0, wrong.Count, string.Join("; ", wrong.Take(20)));
    }
}
