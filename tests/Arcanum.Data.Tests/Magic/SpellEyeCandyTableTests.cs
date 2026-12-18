using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Magic.SpellRecordTableTests;

namespace Arcanum.Data.Tests.Magic;

/// <summary>ARC-MAGIC-017: the eye-candy art id and the <c>rules\SpellEyeCandy.mes</c> reader on synthetic tables (no game text).</summary>
[TestClass]
public sealed class SpellEyeCandyTableTests
{
    private static readonly Func<uint, bool> AllLoad = _ => true;

    // ARC-SCRIPT-1829: the art modifier 0x502930 for an eye-candy art id.
    [TestMethod]
    public void TurnToReplacesTheRotationBitsAndClampsLikeTheOriginal()
    {
        var aid = EyeCandyArt.Make(27, 5, 2, true, 1, 2, 6)!.Value;
        Assert.AreEqual(aid, EyeCandyArt.TurnTo(aid, 0), "a modifier of 0 leaves the art as it is, whatever its own rotation");
        var turned = EyeCandyArt.TurnTo(aid, 5);
        Assert.AreEqual(5, EyeCandyArt.Rotation(turned));
        Assert.AreEqual(EyeCandyArt.Make(27, 5, 5, true, 1, 2, 6), turned, "nothing else changes");
        Assert.AreEqual(0, EyeCandyArt.Rotation(EyeCandyArt.TurnTo(aid, 8)), "8 or more is taken as 0");
        Assert.AreEqual(7, EyeCandyArt.Rotation(EyeCandyArt.TurnTo(aid, -3)), "a negative one as 7");
        Assert.AreEqual(0x4000u, EyeCandyArt.TurnTo(0x4000, 3), "another art class passes through");
    }

    [TestMethod]
    public void ArtIdPacksAndReadsEveryPart()
    {
        var aid = EyeCandyArt.Make(27, 5, 3, true, 1, 2, 6)!.Value;
        Assert.AreEqual(14u, aid >> 28);
        Assert.AreEqual(27, EyeCandyArt.Number(aid));
        Assert.AreEqual(5, EyeCandyArt.Frame(aid));
        Assert.AreEqual(3, EyeCandyArt.Rotation(aid));
        Assert.IsTrue(EyeCandyArt.Translucent(aid));
        Assert.AreEqual(EyeCandyVariant.Background, EyeCandyArt.Variant(aid));
        Assert.AreEqual(2, EyeCandyArt.Palette(aid));
        Assert.AreEqual(6, EyeCandyArt.Scale(aid));
        Assert.AreEqual(0u, aid & 1);
        Assert.AreEqual((14u << 28) | (27u << 19) | (5u << 12) | (3u << 9) | (1u << 8) | (1u << 6) | (2u << 4) | (6u << 1), aid);
        var other = EyeCandyArt.WithFrame(EyeCandyArt.WithVariant(aid, EyeCandyVariant.Underlay), 9);
        Assert.AreEqual(EyeCandyVariant.Underlay, EyeCandyArt.Variant(other));
        Assert.AreEqual(9, EyeCandyArt.Frame(other));
        Assert.AreEqual(27, EyeCandyArt.Number(other));
        // The original's error 12 for a part out of range.
        Assert.IsNull(EyeCandyArt.Make(512, 0, 0, false, 0, 0, 4));
        Assert.IsNull(EyeCandyArt.Make(1, 128, 0, false, 0, 0, 4));
        Assert.IsNull(EyeCandyArt.Make(1, 0, 8, false, 0, 0, 4));
        Assert.IsNull(EyeCandyArt.Make(1, 0, 0, false, 4, 0, 4));
        Assert.IsNull(EyeCandyArt.Make(1, 0, 0, false, 0, 4, 4));
        Assert.IsNull(EyeCandyArt.Make(1, 0, 0, false, 0, 0, 8));
        Assert.AreEqual("art/eye_candy/Blip_F.art", EyeCandyArt.FilePath("Blip", EyeCandyVariant.Foreground));
        Assert.AreEqual("art/eye_candy/Blip_U.art", EyeCandyArt.FilePath("Blip", EyeCandyVariant.Underlay));
    }

    [TestMethod]
    public void EyeCandyArtResolvesThroughItsNameTable()
    {
        var aid = EyeCandyArt.Make(10, 3, 0, false, 1, 0, 4)!.Value;
        var resolved = AreaObjectArt.Resolve(aid, (role, key) => role == AreaMappingRole.EyeCandy && key == 10 ? "Glow" : null);
        Assert.AreEqual(AreaObjectArtStatus.Resolved, resolved.Status);
        Assert.AreEqual("art/eye_candy/Glow_B.art", resolved.Path!.Path);
        Assert.AreEqual(3, resolved.Path.Frame);
        Assert.AreEqual(AreaObjectArtStatus.UnnamedNumber, AreaObjectArt.Resolve(EyeCandyArt.Make(11, 0, 0, false, 0, 0, 4)!.Value, (_, _) => null).Status);
        Assert.AreEqual("art/eye_candy/eye_candy.mes", AreaObjectArt.MappingPath(AreaMappingRole.EyeCandy));
    }

    [TestMethod]
    public void MessagesMapToSixEntriesPerGroupWhileTheGroupsFirstMessageExists()
    {
        var table = Read("{0}{Art: 3, Flags: overlay_f | animates}\n{4}{Art: 4, Flags: overlay_f}\n{5}{Art: 5, Flags: overlay_f}\n{6}{Art: 6, Flags: overlay_f}\n"
            + "{10}{}\n{12}{Art: 7, Flags: underlay}\n{30}{Art: 9, Flags: overlay_f}\n");
        // Messages 0 and 10 exist, 20 does not: two groups; 30 is past the gap and never read; 6 is not one of a group's six.
        Assert.AreEqual(12, table.Entries.Count);
        Assert.AreEqual(3, EyeCandyArt.Number(table.Entry(0, 0).Art!.Value));
        Assert.AreEqual(4, EyeCandyArt.Number(table.At(4).Art!.Value));
        Assert.AreEqual(5, EyeCandyArt.Number(table.At(5).Art!.Value));
        Assert.IsNull(table.At(6).Art, "message 10 is empty");
        Assert.AreEqual(7, EyeCandyArt.Number(table.Entry(1, 2).Art!.Value));
        Assert.AreEqual(EyeCandyVariant.Underlay, EyeCandyArt.Variant(table.Entry(1, 2).Art!.Value));
        Assert.AreEqual(SpellEyeCandyEntry.Empty, table.Entry(2, 0));
        Assert.AreEqual(SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates, table.Entry(0, 0).Flags);
        Assert.AreEqual(SpellDataStatus.FileEmpty, SpellEyeCandyTable.Read(Mes("{1}{Art: 1}\n"), AllLoad).Status);
    }

    [TestMethod]
    public void TheLineIsParsedInTheOriginalsKeyOrderWithItsDefaults()
    {
        var table = Read("{0}{Art: 27, Palette: 1, Scale: 50%, Blend: Add, Sound: 9010, Flags: overlay_fb | anim_forever, Light: 1, Light Color:  (187 @ 0 @ 215), Proj Speed: 6}\n");
        var entry = table.At(0);
        var aid = entry.Art!.Value;
        Assert.AreEqual(1, EyeCandyArt.Palette(aid));
        Assert.AreEqual(0, EyeCandyArt.Scale(aid), "50 % is index 0");
        Assert.AreEqual(EyeCandyVariant.Foreground, EyeCandyArt.Variant(aid));
        Assert.IsTrue(EyeCandyArt.Translucent(aid), "a blend other than none is translucent");
        Assert.AreEqual(SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Forever
            | SpellEyeCandyFlags.Translucent, entry.Flags);
        Assert.AreEqual(9010, entry.Sound);
        Assert.AreEqual(1, entry.Light);
        Assert.AreEqual(((byte)187, (byte)0, (byte)215), entry.LightColor);
        Assert.AreEqual(6, entry.ProjectileSpeed);

        var plain = Read("{0}{Art: 2}\n").At(0);
        Assert.AreEqual(0, EyeCandyArt.Palette(plain.Art!.Value));
        Assert.AreEqual(EyeCandyArt.UnscaledIndex, EyeCandyArt.Scale(plain.Art!.Value));
        Assert.AreEqual(EyeCandyVariant.Underlay, EyeCandyArt.Variant(plain.Art!.Value), "no foreground or background flag: the underlay variant");
        Assert.IsFalse(EyeCandyArt.Translucent(plain.Art!.Value));
        Assert.AreEqual(SpellEyeCandyFlags.None, plain.Flags);
        Assert.AreEqual(-1, plain.Sound);
        Assert.IsNull(plain.Light);
        Assert.AreEqual(0, plain.ProjectileSpeed);
        // Light without a colour is white.
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), Read("{0}{Art: 2, Light: 4}\n").At(0).LightColor);
    }

    [TestMethod]
    public void ScaleAndBlendShareOneValueSoAScaleWithoutBlendIsTranslucent()
    {
        Assert.IsTrue(EyeCandyArt.Translucent(Read("{0}{Art: 2, Scale: 100%, Flags: overlay_f}\n").At(0).Art!.Value));
        Assert.IsFalse(EyeCandyArt.Translucent(Read("{0}{Art: 2, Scale: 100%, Blend: none, Flags: overlay_f}\n").At(0).Art!.Value));
        Assert.IsFalse(EyeCandyArt.Translucent(Read("{0}{Art: 2, Flags: overlay_f}\n").At(0).Art!.Value));
        // A percent outside the table is logged by the original and takes index 0.
        Assert.AreEqual(0, EyeCandyArt.Scale(Read("{0}{Art: 2, Scale: 90%, Flags: overlay_f}\n").At(0).Art!.Value));
        Assert.AreEqual(7, EyeCandyArt.Scale(Read("{0}{Art: 2, Scale: 200%, Flags: overlay_f}\n").At(0).Art!.Value));
    }

    [TestMethod]
    public void AKeyOutOfOrderIsNotReadAndAValueSwallowsTheNextKey()
    {
        // "Sound:" without a value reads the next key's text as its number: the flags are then never reached (an installed line has
        // this form).
        var swallowed = Read("{0}{Art: 2, Sound: Flags: overlay_fb | animates, Light: 1}\n").At(0);
        Assert.AreEqual(0, swallowed.Sound);
        Assert.AreEqual(SpellEyeCandyFlags.None, swallowed.Flags);
        Assert.AreEqual(1, swallowed.Light);
        // A key after its place (Palette: after Flags:) is never read.
        Assert.AreEqual(SpellEyeCandyFlags.Foreground, Read("{0}{Art: 2, Flags: overlay_f, Palette: 3}\n").At(0).Flags);
    }

    [TestMethod]
    public void AnEntryWithoutSoundTakesItsGroupsFirstSoundPlusItsOffset()
    {
        var table = Read("{0}{Art: 1, Sound: 9010, Flags: overlay_f}\n{1}{Art: 1, Flags: overlay_f}\n{2}{Art: 1, Flags: overlay_f}\n{3}{Art: 1, Flags: overlay_f}\n"
            + "{4}{Art: 1, Flags: overlay_f}\n{5}{Art: 1, Flags: overlay_f}\n{10}{Art: 1, Flags: overlay_f}\n{11}{Art: 1, Flags: overlay_f}\n{12}{Sound: 77}\n");
        CollectionAssert.AreEqual(new[] { 9010, 9014, 9015, 9016, 9013, 9017 }, table.Entries.Take(6).Select(e => e.Sound).ToArray());
        Assert.AreEqual(-1, table.At(6).Sound);
        Assert.AreEqual(-1, table.At(7).Sound, "the group's first entry has no sound");
        Assert.AreEqual(77, table.At(8).Sound, "a line without Art: reads Sound:");
        Assert.IsNull(table.At(8).Art);
    }

    [TestMethod]
    public void ArtEffectAndAMissingPartLeaveNoArt()
    {
        Assert.AreEqual(SpellEyeCandyFlags.Translucent, Read("{0}{ArtEffect: Translucency}\n").At(0).Flags);
        Assert.AreEqual(SpellEyeCandyFlags.Tinting, Read("{0}{ArtEffect: Tinting}\n").At(0).Flags);
        // The background ART does not load: no art, no flags; the sound stays.
        var asked = new List<uint>();
        var table = SpellEyeCandyTable.Read(Mes("{0}{Art: 5, Sound: 3, Flags: overlay_fb}\n"), aid => { asked.Add(aid); return EyeCandyArt.Variant(aid) == EyeCandyVariant.Foreground; });
        Assert.IsNull(table.Table!.At(0).Art);
        Assert.AreEqual(SpellEyeCandyFlags.None, table.Table.At(0).Flags);
        Assert.AreEqual(3, table.Table.At(0).Sound);
        CollectionAssert.AreEqual(new[] { EyeCandyVariant.Foreground, EyeCandyVariant.Background }, asked.Select(EyeCandyArt.Variant).ToArray());
        // A palette out of range builds no art id.
        Assert.IsNull(Read("{0}{Art: 5, Palette: 4, Flags: overlay_f}\n").At(0).Art);
    }

    [TestMethod]
    public void ProcessEndingValuesAreRefused()
    {
        Assert.AreEqual(SpellDataStatus.UnknownName, SpellEyeCandyTable.Read(Mes("{0}{Art: 1, Blend: Glow}\n"), AllLoad).Status);
        Assert.AreEqual(SpellDataStatus.UnknownFlag, SpellEyeCandyTable.Read(Mes("{0}{Art: 1, Flags: overlay_x}\n"), AllLoad).Status);
        Assert.AreEqual(SpellDataStatus.MissingParenthesis, SpellEyeCandyTable.Read(Mes("{0}{Art: 1, Light: 1, Light Color: 4 @ 5}\n"), AllLoad).Status);
        Assert.AreEqual(SpellDataStatus.NonAsciiByte, SpellEyeCandyTable.Read(Mes("{0}{Art: 1é}\n"), AllLoad).Status);
    }

    [TestMethod]
    public void TripleValueReadsLikeThePairWithDefaults()
    {
        Assert.AreEqual(((byte)4, (byte)5, (byte)4), Read("{0}{Art: 1, Light: 1, Light Color: (4 @ 5)}\n").At(0).LightColor);
        Assert.AreEqual(((byte)4, (byte)4, (byte)4), Read("{0}{Art: 1, Light: 1, Light Color: (4)}\n").At(0).LightColor);
    }

    [TestMethod]
    public void The_trap_list_has_three_entries_per_group_and_a_group_every_ten_messages()
    {
        // ARC-RENDER-4881: the trap module's list (0x4BBD00): entry 3g + k is message 10g + k, so a script's spotted entry 3 * (script - 30000) + 2 is message 10 * (script - 30000) + 2.
        var read = SpellEyeCandyTable.Read(Mes("{0}{Art: 3}\n{1}{Art: 4}\n{2}{Art: 5, Flags: overlay_f | animates}\n{10}{Art: 6}\n{12}{Art: 7, Flags: overlay_f | animates}\n"), AllLoad, EyeCandyListShape.Trap);
        Assert.AreEqual(SpellDataStatus.Read, read.Status);
        Assert.AreEqual(5, EyeCandyArt.Number(read.Table!.At(2).Art!.Value), "entry 2 of group 0");
        Assert.AreEqual(7, EyeCandyArt.Number(read.Table.At(5).Art!.Value), "entry 5 = message 12 = the spotted entry of script 30001");
        Assert.AreEqual(6, EyeCandyArt.Number(read.Table.At(3).Art!.Value));
    }

    [TestMethod]
    public void The_script_list_has_one_entry_per_message_in_a_row_and_names_its_own_file_in_a_refusal()
    {
        // ARC-SCRIPT-1592: entry n of rules\ScriptEyeCandy.mes is message n (the loader's defaults, 0x4CDB30: one entry per group, stride 1) up to the first missing message; a script's play action names that number.
        var read = SpellEyeCandyTable.Read(Mes("{0}{Art: 3, Flags: overlay_f | animates}\n{1}{Art: 4, Flags: underlay | animates}\n{2}{}\n{3}{Art: 8, Flags: overlay_f | anim_forever}\n{5}{Art: 9, Flags: overlay_f}\n"),
            AllLoad, EyeCandyListShape.Script);
        Assert.AreEqual(SpellDataStatus.Read, read.Status);
        Assert.AreEqual(4, read.Table!.Entries.Count, "message 4 is missing: the list ends before 5");
        Assert.AreEqual(3, EyeCandyArt.Number(read.Table.At(0).Art!.Value));
        Assert.AreEqual(4, EyeCandyArt.Number(read.Table.At(1).Art!.Value));
        Assert.IsNull(read.Table.At(2).Art, "an empty message");
        Assert.IsTrue((read.Table.At(3).Flags & SpellEyeCandyFlags.Forever) != 0);
        Assert.IsNull(read.Table.At(4).Art, "past the table");
        // No sound offsets: an entry without Sound: has none, where the spell list would give it its group's first sound plus an offset.
        var sounds = SpellEyeCandyTable.Read(Mes("{0}{Art: 3, Sound: 40, Flags: overlay_f | animates}\n{1}{Art: 4, Flags: overlay_f | animates}\n"), AllLoad, EyeCandyListShape.Script);
        Assert.AreEqual((40, -1), (sounds.Table!.At(0).Sound, sounds.Table.At(1).Sound));
        var refused = SpellEyeCandyTable.Read(Mes("{5}{Art: 3}\n"), AllLoad, EyeCandyListShape.Script);
        Assert.AreEqual(SpellDataStatus.FileEmpty, refused.Status);
        Assert.AreEqual(SpellEyeCandyTable.ScriptPath, refused.Refusal!.File);
        Assert.AreEqual(SpellEyeCandyTable.Path, SpellEyeCandyTable.Read(Mes("{5}{Art: 3}\n"), AllLoad).Refusal!.File, "the spell list's default");
    }

    [TestMethod]
    public void The_animation_list_is_the_blood_list_one_entry_per_message_and_names_its_own_file()
    {
        // ARC-RENDER-1794: rules\AnimEyeCandy.mes is the animation module's list (0x5DE670), the loader's defaults like the script list: entry n is message n (the hit's blood, indices 0 to 10).
        var read = SpellEyeCandyTable.Read(Mes("{0}{Art: 3, Flags: overlay_f | animates}\n{1}{Art: 4, Flags: overlay_f | animates}\n{2}{Art: 5, Flags: overlay_f | animates}\n"), AllLoad, EyeCandyListShape.Anim);
        Assert.AreEqual(SpellDataStatus.Read, read.Status);
        Assert.AreEqual(3, read.Table!.Entries.Count);
        Assert.AreEqual(4, EyeCandyArt.Number(read.Table.At(1).Art!.Value));
        Assert.AreEqual(SpellEyeCandyTable.AnimPath, SpellEyeCandyTable.Read(Mes("{5}{Art: 3}\n"), AllLoad, EyeCandyListShape.Anim).Refusal!.File);
    }

    [TestMethod]
    public void The_weapon_list_is_five_entries_for_each_ten_messages_from_message_one()
    {
        // ARC-RENDER-1990: the weapon list (0x5DE610) starts at message 1, five entries a group, ten messages apart: entry 5g + k is message 10g + 1 + k, the groups counted while message 10g + 1 exists. Messages 0 and 10 (the labels) are no entry.
        var read = SpellEyeCandyTable.Read(Mes("{0}{Art: 9, Flags: overlay_f | animates}\n{1}{Art: 3, Flags: overlay_f | animates}\n{4}{Art: 6, Flags: overlay_f | animates}\n{10}{Art: 9, Flags: overlay_f | animates}\n{11}{Art: 4, Flags: overlay_f | animates}\n{12}{Art: 5, Flags: overlay_f | animates}\n{20}{Art: 9}\n"),
            AllLoad, EyeCandyListShape.Weapon);
        Assert.AreEqual(SpellDataStatus.Read, read.Status);
        var table = read.Table!;
        Assert.AreEqual(10, table.Entries.Count, "two groups of five: messages 1 and 11 exist, 21 does not");
        Assert.AreEqual(3, EyeCandyArt.Number(table.At(0).Art!.Value), "entry 0 is message 1");
        Assert.AreEqual(6, EyeCandyArt.Number(table.At(3).Art!.Value), "entry 3, the hit, is message 4");
        Assert.AreEqual(4, EyeCandyArt.Number(table.At(5).Art!.Value), "entry 5 is message 11");
        Assert.AreEqual(5, EyeCandyArt.Number(table.At(6).Art!.Value), "entry 6 is message 12");
        Assert.IsNull(table.At(1).Art);
        Assert.AreEqual(SpellEyeCandyTable.WeaponPath, SpellEyeCandyTable.Read(Mes("{5}{Art: 3}\n"), AllLoad, EyeCandyListShape.Weapon).Refusal!.File, "a file without message 1 is empty and names its own file");
    }

    private static SpellEyeCandyTable Read(string text)
    {
        var read = SpellEyeCandyTable.Read(Mes(text), AllLoad);
        Assert.AreEqual(SpellDataStatus.Read, read.Status, read.Refusal?.ToString());
        return read.Table!;
    }
}
