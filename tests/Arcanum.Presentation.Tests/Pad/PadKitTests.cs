using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The kit of parts in assets/pad-kit: both themes are whole, the layers a group names are drawn with it and nothing of a layout changes by it, and what is missing is drawn plainly.</summary>
[TestClass]
public sealed class PadKitTests
{
    private static readonly GlyphFamily[] Families = [GlyphFamily.Xbox, GlyphFamily.PlayStation, GlyphFamily.Nintendo, GlyphFamily.SteamDeck];
    private static readonly PadLook[] Looks = [.. from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television)];

    private static readonly string Folder = Path.Combine(Root(), "assets", "pad-kit");

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Arcanum.Steamwoven.sln"))) folder = folder.Parent;
        return folder!.FullName;
    }

    private static byte[]? File_(string name) => File.Exists(Path.Combine(Folder, name)) ? File.ReadAllBytes(Path.Combine(Folder, name)) : null;

    internal static PadKit Kit(string theme, Func<string, byte[]?>? read = null, List<string>? said = null)
    {
        var told = said ?? [];
        var kit = PadKit.Read(theme, read ?? File_, told.Add);
        if (said is null) Assert.AreEqual("", string.Join("\n", told));
        return kit!;
    }

    // Every page the tests know is dressed, whatever the groups name until now.
    private static PadKit Everywhere(string theme)
    {
        string[] layers = [.. Scenes().SelectMany(open => open().Pad.Stack.Layers).Select(page => page.Layer.Id).Append(PadLayer.World).Distinct()];
        return Kit(theme, name => name == "style/rest.json" ? Encoding.UTF8.GetBytes("{\"layers\": [" + string.Join(",", layers.Select(layer => $"\"{layer}\"")) + "], \"parts\": {}}") : File_(name));
    }

    private static IEnumerable<Func<PadScene>> Scenes() => [.. PadTwiceTests.Scenes(), PadTalkPageTests.Long, PadBagPageTests.Long, PadExchangePageTests.Long];

    private static double Measure(string text, double size, bool heavy) => PadTextSizeTests.Measure(text, size, heavy);

    [TestMethod]
    public void Both_themes_have_every_part_at_its_size_and_the_same_inks()
    {
        var kits = PadThemes.All.Select(theme => Kit(theme)).ToArray();
        CollectionAssert.AreEqual(PadThemes.All.ToArray(), Directory.GetDirectories(Path.Combine(Folder, "themes")).Select(folder => Path.GetFileName(folder)!).Order().Reverse().ToArray());
        foreach (var kit in kits)
        {
            Assert.IsGreaterThan(30, kit.Parts.Count);
            foreach (var part in kit.Parts)
            {
                Assert.IsNotNull(kit.Picture(part), $"{kit.Theme} {part.Name}");
                Assert.IsNull(PadKit.Fault(part), $"{part.Name}: its cuts fit");
            }
            CollectionAssert.AreEquivalent(kits[0].Inks.ToArray(), kit.Inks.ToArray(), kit.Theme);
            CollectionAssert.AreEquivalent(kit.Parts.Select(part => part.Name + ".png").Append("theme.json").ToArray(),
                Directory.GetFiles(Path.Combine(Folder, "themes", kit.Theme)).Select(Path.GetFileName).ToArray(), kit.Theme + ": no picture without a part");
        }
    }

    // A kind in two files, or a part that is not there, is a fault the reading tells; here it tells none.
    [TestMethod]
    public void The_style_names_only_parts_that_exist_and_each_kind_once()
    {
        CollectionAssert.AreEquivalent(PadKit.Groups.Select(group => group + ".json").ToArray(), Directory.GetFiles(Path.Combine(Folder, "style")).Select(Path.GetFileName).ToArray());
        var kit = Kit(PadThemes.Usual);
        Assert.IsGreaterThan(40, kit.Kinds.Count);
        CollectionAssert.AreEqual(Array.Empty<string>(), kit.Kinds.Keys.Where(kind => kit.For(kind) is null).ToArray());
        foreach (var (kind, group) in new[] { ("plate", "hud"), ("row", "pages") })
        {
            var said = new List<string>();
            Kit(PadThemes.Usual, name => name == $"style/{group}.json" ? Encoding.UTF8.GetBytes("{\"layers\": [\"world\"], \"parts\": {\"" + kind + "\": [\"plate\"]}}") : File_(name), said);
            Assert.HasCount(1, said);
            Assert.Contains(kind, said[0]);
        }
    }

    [TestMethod]
    public void A_state_without_an_entry_takes_that_of_its_kind_and_an_ink_too()
    {
        var kit = Kit(PadThemes.Wood);
        string Names(string kind, string state) => string.Join(" ", kit.For(kind, state)!.Select(laid => laid.Part.Name));
        Assert.AreEqual("focus.off", Names("row", ".focus.grey"));
        Assert.AreEqual("held", Names("tab", ".grey"));
        Assert.AreEqual("sign.pad.off", Names("sign.pad", ".grey"));
        Assert.IsNull(kit.For("no such kind", ".focus"));
        Assert.AreEqual(kit.Ink("text"), kit.Ink("no such ink.focus"));
        Assert.AreEqual(kit.Ink("speaker"), kit.Ink("speaker.grey"));
        Assert.AreEqual(new PadColour(0xa9, 0xcc, 0xff, 9), kit.Of(PadPicture.Blue with { A = 9 }));
    }

    private static PadStack World(double held = 0, params PadElement[] elements)
    {
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), new TestPage(new PadLayer(PadLayer.World, [PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", X)]), elements))) { Notice = () => "The door is locked." };
        stack.Follow(PadLayer.World);
        if (held > 0) new PadDriver(stack).Wait(0).Down(A).Wait(held);
        return stack;
    }

    private static readonly PadElement Name = new("name", PadElementKind.Label, new(600, 300, 300, 48), "A chest", 24) { Button = A };

    private static string[] Parts(IEnumerable<PadMark> marks) => [.. marks.Where(mark => mark.Kind == PadMarkKind.Part).Select(mark => mark.Text)];

    [TestMethod]
    public void The_play_screen_is_drawn_with_plates_signs_and_prompts_of_the_kit_and_an_unnamed_layer_plainly()
    {
        var kit = Kit(PadThemes.Wood);
        var marks = PadPicture.Draw(World(.2, Name), GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
        CollectionAssert.AreEqual(new[] { "plate", "sign", "prompt", "prompt.held", "sign", "prompt", "sign", "plate" }, Parts(marks));
        Assert.IsFalse(marks.Any(mark => mark.Kind is PadMarkKind.Fill or PadMarkKind.Frame), "nothing plain is left");
        Assert.IsTrue(marks.Where(mark => mark.Kind == PadMarkKind.Sign).All(mark => mark.Bare && mark.Colour == kit.Ink("sign")));
        var (pill, held) = (marks.First(mark => mark.Text == "prompt"), marks.Single(mark => mark.Text == "prompt.held"));
        Assert.IsTrue(held.Box == pill.Box && held.Seen is { } seen && seen.Right > pill.Box.X && seen.Right < pill.Box.X + pill.Box.Width * .6, "it fills from the left");
        // No group names this one.
        var stack = World(0, Name);
        stack.Open(new TestPage(new("unnamed", PadLayer.Row("use", "Use", A)), Name));
        var both = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
        CollectionAssert.AreEqual(new[] { "plate", "sign" }, Parts(both), "the world alone; the prompts are those of the layer on top");
        Assert.IsTrue(both.Any(mark => mark.Kind == PadMarkKind.Fill && mark.Radius > 0));
    }

    [TestMethod]
    public void The_values_over_the_world_keep_their_colours_and_nothing_of_the_hud_is_plain()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            var slots = new PadSlotsPageTests.Port();
            PadElement[] elements = [.. PadHud.Elements(PadHudTests.Full with { Progress = 550 }, ["The door is locked."], Measure), .. PadSlots.NearElements(slots)];
            var marks = PadPicture.DrawHud(elements, Measure, kit: kit);
            CollectionAssert.IsSubsetOf(new[] { kit.Of(PadHud.Poison), kit.Of(PadHud.Fatigue) }, marks.Where(mark => mark.Text == "fill").Select(mark => mark.Colour).ToArray(), "the hero of the test is poisoned");
            Assert.IsFalse(marks.Any(mark => mark.Kind == PadMarkKind.Frame || mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Well with { A = mark.Colour.A }), "nothing is plain but the ground under a number");
            Assert.IsFalse(marks.Any(mark => mark.Text == "holder"), "the lamps stand by themselves");
            Assert.AreEqual(elements.Count(element => element.Role == "spell"), PadPicture.DrawHud([.. elements.Where(element => element.Role == "spell")], Measure, kit: kit).Count(mark => mark.Text == "thing"), "each spell has the frame of a thing");
            Assert.IsTrue(elements.Any(element => element.Role == "spell"));
            var lit = marks.Where(mark => mark.Text == "long").ToArray();
            Assert.AreEqual((10, 6), (marks.Count(mark => mark.Text == "long.off"), lit.Length), "550 thousandths are six elevenths and a twentieth of the next");
            Assert.IsTrue(lit.All(mark => mark.Seen is null), "a lamp is lit or dark");
            var (bed, line) = (marks.Single(mark => mark.Text == "line.off"), marks.Single(mark => mark.Text == "line"));
            Assert.IsTrue(line.Box == bed.Box && line.Seen is { } seen && seen.Right > bed.Box.X && seen.Right < bed.Box.X + bed.Box.Width * .1, "the line runs from the left");
        }
    }

    [TestMethod]
    public void Every_screen_has_the_same_texts_in_the_same_places_with_the_kit_as_without_it()
    {
        var seen = 0;
        foreach (var theme in PadThemes.All)
        {
            var kit = Everywhere(theme);
            foreach (var look in Looks) TestLook.With(look, () =>
            {
                foreach (var open in Scenes())
                {
                    var scene = open();
                    var stack = scene.Pad.Stack;
                    stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                    scene.Pad.Wait(.1);
                    if (stack.Top.Layer.OriginalWindow) continue;
                    (PadMarkKind, PadBox, double, string, bool)[] Texts(PadKit? of) => [.. PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, of)
                        .Where(mark => mark.Kind is PadMarkKind.Text or PadMarkKind.Sign).Select(mark => (mark.Kind, mark.Box, mark.Size, mark.Text, mark.Heavy))];
                    CollectionAssert.AreEqual(Texts(null), Texts(kit), $"{theme} {look} {scene.Name}");
                    seen++;
                }
            });
        }
        Assert.IsGreaterThan(400, seen);
    }

    // A mark of an element, whatever its state, is a part when its layer is dressed: no kind was forgotten.
    [TestMethod]
    public void Every_kind_and_state_has_its_parts()
    {
        var kit = Everywhere(PadThemes.Wood);
        var box = new PadBox(300, 300, 400, 300);
        var wrong = new List<string>();
        foreach (var kind in Enum.GetValues<PadElementKind>().Except([PadElementKind.Ring, PadElementKind.Ground, PadElementKind.Line, PadElementKind.Spot, PadElementKind.Cursor, PadElementKind.Land, PadElementKind.Face, PadElementKind.Block, PadElementKind.Dial, PadElementKind.Picture, PadElementKind.Art]))
            foreach (var grey in new[] { false, true }) foreach (var marked in new[] { false, true }) foreach (var focus in new[] { false, true })
            {
                var element = new PadElement("one", kind, box, "A word", 24) { Grey = grey, Marked = marked, TakesFocus = focus, Cells = (4, 3), Thumb = box with { Height = 40 }, Part = .5, Colour = PadHud.Health };
                var page = new TestPage(new(PadLayer.World) { FirstFocus = focus ? "one" : null }, element);
                var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), page));
                stack.Follow(PadLayer.World);
                var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
                // How long a button is held shows on a row too, as wide as its share.
                if (kind == PadElementKind.Entry && !marks.Any(mark => mark.Part?.Name == "held" && mark.Box == box with { Width = 200 })) wrong.Add($"{kind} grey {grey} marked {marked} focus {focus}: no share");
                // The number of a pile has the ground of the cells under it.
                if (marks.Any(mark => mark.Kind == PadMarkKind.Frame || mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Well with { A = mark.Colour.A }) || Parts(marks).Length == 0) wrong.Add($"{kind} grey {grey} marked {marked} focus {focus}: {string.Join(" ", marks.Select(mark => mark.Kind))}");
            }
        Assert.AreEqual("", string.Join("\n", wrong));
    }

    [TestMethod]
    public void A_part_without_its_row_in_the_manifest_leaves_the_rest_of_the_kit_even_when_it_has_a_line()
    {
        var rows = System.Text.Json.Nodes.JsonNode.Parse(File_("parts.json")!)!.AsObject();
        Assert.IsTrue(rows.Remove("row"));
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKit.Read(theme, name => name == "parts.json" ? Encoding.UTF8.GetBytes(rows.ToJsonString()) : File_(name), _ => { });
            Assert.IsNotNull(kit, theme);
            Assert.IsNull(kit.Hair("row"), theme);
            Assert.IsNotNull(kit.Hair("edge"), theme);
        }
    }

    [TestMethod]
    public void What_is_missing_or_broken_is_drawn_plainly_and_told_once()
    {
        foreach (var (file, bytes, lost) in new (string, byte[]?, string)[] { ("themes/wood/plate.png", null, "plate"), ("themes/wood/sign.png", [1, 2, 3], "sign"), ("themes/wood/prompt.held.png", File_("themes/wood/page.png"), "prompt.held") })
        {
            var said = new List<string>();
            var kit = Kit(PadThemes.Wood, name => name == file ? bytes : File_(name), said);
            foreach (var again in new[] { 1, 2 }) foreach (var part in kit.Parts) kit.Picture(part);
            Assert.HasCount(1, said, string.Join("\n", said));
            Assert.Contains($"'{lost}'", said[0]);
            var marks = PadPicture.Draw(World(.2, Name), GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
            Assert.DoesNotContain(lost, Parts(marks));
            Assert.IsTrue(lost switch
            {
                "plate" => marks.Any(mark => mark.Kind == PadMarkKind.Fill && mark.Box == Name.Box && mark.Colour == PadPicture.Plate),
                "sign" => marks.Where(mark => mark.Kind == PadMarkKind.Sign).All(mark => !mark.Bare) && Parts(marks).Contains("plate"),
                _ => marks.Any(mark => mark is { Kind: PadMarkKind.Fill, Radius: > 0 } && mark.Colour == PadPicture.OffDark),
            }, lost);
        }
        foreach (var file in new[] { "parts.json", "themes/wood/theme.json" }) foreach (var bytes in new byte[]?[] { null, [.. "{\"panel\": 3"u8], [.. "{\"panel\": {}}"u8] })
        {
            var said = new List<string>();
            Assert.IsNull(PadKit.Read(PadThemes.Wood, name => name == file ? bytes : File_(name), said.Add));
            Assert.HasCount(1, said);
        }
        // Right as JSON, but not what the kit asks for.
        const string Row = "\"stretch\": \"fixed\", \"cut\": 0, \"out\": 0, \"size\": [4, 4]";
        foreach (var text in new[] { "{\"a\": {" + Row.Replace("[4, 4]", "[60]") + "}}", "{\"a\": {" + Row.Replace("\"cut\": 0", "\"cut\": [3, 9]") + "}}", "{\"a\": {" + Row.Replace("fixed", "rubber") + "}}", "{\"a\": {" + Row + "}, \"a\": {" + Row + "}}" })
        {
            var said = new List<string>();
            Assert.IsNull(PadKit.Read(PadThemes.Wood, name => name == "parts.json" ? Encoding.UTF8.GetBytes(text) : File_(name), said.Add), text);
            Assert.HasCount(1, said, text);
        }
        foreach (var text in new[] { "{\"layers\": [\"world\"], \"parts\": {\"fill\": [{\"part\": null}]}}", "{\"layers\": [null], \"parts\": {}}" })
        {
            var said = new List<string>();
            var kit = Kit(PadThemes.Wood, name => name == "style/hud.json" ? Encoding.UTF8.GetBytes(text) : File_(name), said);
            Assert.IsFalse(kit.Dresses(PadLayer.World), text);
            Assert.IsNotNull(kit.For("plate"), text);
            Assert.HasCount(1, said, text);
        }
        // A row of the manifest is gone: what wants the part is plain, the rest of its group is not.
        foreach (var (part, plain, drawn) in new[] { ("rule", "rule", "play"), ("focus", "row.focus", "row"), ("sign", "sign", "prompt") })
        {
            var rows = System.Text.Json.Nodes.JsonNode.Parse(File_("parts.json")!)!.AsObject();
            Assert.IsTrue(rows.Remove(part));
            var said = new List<string>();
            var kit = Kit(PadThemes.Wood, name => name == "parts.json" ? Encoding.UTF8.GetBytes(rows.ToJsonString()) : File_(name), said);
            Assert.IsNull(kit.For(plain), part);
            Assert.IsNotNull(kit.For(drawn), part);
            Assert.HasCount(1, said, string.Join("\n", said));
            Assert.Contains($"'{part}'", said[0]);
        }
        // Without the file of a group its layers are as they were.
        var without = new List<string>();
        Assert.IsFalse(Kit(PadThemes.Wood, name => name == "style/hud.json" ? null : File_(name), without).Dresses(PadLayer.World));
        Assert.HasCount(1, without);
    }

    /// <summary>A plate at a creature looks the same whether a blow is aimed or a spell, so every layer of a fight is dressed.</summary>
    [TestMethod]
    public void Every_layer_of_a_fight_is_dressed()
    {
        foreach (var theme in PadThemes.All)
            foreach (var layer in new[] { PadLayer.World, PadPages.Turn, "target menu", PadPages.Choice })
                Assert.IsTrue(Kit(theme).Dresses(layer), $"{theme}: {layer}");
    }

    [TestMethod]
    public void No_name_of_a_part_leads_out_of_the_kit()
    {
        foreach (var name in new[] { "../../secret", "a/b", "A", "" })
            Assert.IsNull(PadKit.Read(PadThemes.Wood, file => file == "parts.json" ? Encoding.UTF8.GetBytes("{\"" + name + "\": {\"stretch\": \"fixed\", \"cut\": 0, \"out\": 0, \"size\": [4, 4]}}") : File_(file), _ => { }));
    }

    // ---- How a part is laid

    private static readonly PadPart Nine = new("nine", PadStretch.Nine, (12, 12, 12, 12), 6, 132, 132);

    [TestMethod]
    [DataRow(2 / 3d)]
    [DataRow(1d)]
    [DataRow(.7114583)]
    [DataRow(2d)]
    public void The_pieces_fill_the_place_without_a_gap_and_corners_keep_their_size(double scale)
    {
        foreach (var part in Kit(PadThemes.Wood).Parts.Append(Nine))
            foreach (var (wide, high) in new[] { (40, 40), (276, 100), (61, 61), (800, 60), (1411, 733), (20, 14), (100, 400) })
            {
                var place = new PadBox(101, 57, Math.Round(wide * scale), Math.Round(high * scale));
                var (width, height) = (PadPartPieces.Size(part.Width, scale), PadPartPieces.Size(part.Height, scale));
                var pieces = PadPartPieces.Lay(part, place, scale, width, height);
                var what = $"{part.Name} {wide}x{high} at {scale}";
                Assert.IsTrue(pieces.All(piece => piece.From is { X: >= 0, Y: >= 0 } && piece.From.Right <= width + .001 && piece.From.Bottom <= height + .001), what + ": out of the picture");
                Assert.IsTrue(pieces.All(piece => piece.To.X == Math.Round(piece.To.X) && piece.To.Y == Math.Round(piece.To.Y)), what + ": on whole pixels");
                var around = PadBox.Around([.. pieces.Select(piece => piece.To)]);
                Assert.AreEqual(around.Width * around.Height, pieces.Sum(piece => piece.To.Width * piece.To.Height), .01, what + ": a gap or twice the same place");
                static bool Near(double from, double to) => Math.Abs(to - from) <= from / 2 + 1;
                var beyond = Math.Round(part.Out * scale);
                if (part.Stretch is not (PadStretch.Fixed or PadStretch.Upright)) Assert.IsTrue(Math.Abs(around.X - place.X + (part.Stretch == PadStretch.Fit ? 0 : beyond)) < .01 && Math.Abs(around.Right - place.Right - (part.Stretch == PadStretch.Fit ? 0 : beyond)) < .01, what + ": from end to end");
                // Nothing is pulled long: a piece is drawn out or in by less than half of it.
                if (part.Stretch is PadStretch.Nine or PadStretch.Three or PadStretch.Upright) Assert.IsTrue(pieces.All(piece => Near(piece.From.Width, piece.To.Width) && Near(piece.From.Height, piece.To.Height)), what + ": pulled");
            }
    }

    // The owner saw it in the prototype at a window of 1987 pixels (2027-01-02): the upper line of a row weaker than the lower one, and lines spread over two or three pixels.
    [TestMethod]
    [DataRow(1280)]
    [DataRow(1366)]
    [DataRow(1920)]
    [DataRow(1987)]
    [DataRow(2560)]
    [DataRow(3840)]
    public void A_thin_line_is_as_wide_on_all_sides_at_every_size_of_the_window_and_the_ground_lies_inside_it(int window)
    {
        var scale = window / 1920d;
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            CollectionAssert.IsSubsetOf(new[] { "row", "grey", "hollow", "cell", "thing", "edge", "divider" }, kit.Hairs.ToArray(), theme);
            using (var written = System.Text.Json.JsonDocument.Parse(File_($"themes/{theme}/theme.json")!)) Assert.HasCount(written.RootElement.GetProperty("hair").EnumerateObject().Count(), kit.Hairs, $"{theme}: every line names a part");
            foreach (var part in kit.Parts.Where(part => kit.Hair(part.Name) is { Fade: 0 })) foreach (var (wide, high) in new[] { (800d, 60d), (61, 61), (61.5, 60.4), (1411, 733), (30, 24) })
            {
                var (hair, what) = (kit.Hair(part.Name)!, $"{theme} {part.Name} {wide}x{high}");
                var place = new PadBox(101, 57, Math.Round(wide * scale), Math.Round(high * scale));
                Assert.IsTrue(PadHairlines.Fits(hair, place, scale), what);
                var line = Math.Max(1, (int)Math.Round(hair.Line * scale));
                // Two lines may lie over each other only where the lower one is the ground of the upper.
                var lines = PadHairlines.Lay(hair with { Under = null }, place, scale);
                Assert.HasCount(hair.Sides.Length, lines, what);
                Assert.IsTrue(lines.All(one => Math.Min(one.Box.Width, one.Box.Height) == line && one.Top == hair.Colour && one.Bottom == hair.Colour && new[] { one.Box.X, one.Box.Y, one.Box.Right, one.Box.Bottom }.All(edge => edge == Math.Round(edge))), what);
                Assert.AreEqual(place, hair.Sides == PadHair.All ? PadBox.Around([.. lines.Select(one => one.Box)]) : place, what);
                if (hair.Under is not null) CollectionAssert.AreEqual(lines.Select(one => one.Box).Concat(lines.Select(one => one.Box)).ToArray(), PadHairlines.Lay(hair, place, scale).Select(one => one.Box).ToArray(), what);
                if (hair.Own == 0) continue;
                var (width, height) = (PadPartPieces.Size(part.Width, scale), PadPartPieces.Size(part.Height, scale));
                var ground = PadPartPieces.Lay(part, place, scale, width, height, null, hair);
                Assert.AreEqual(place.Width * place.Height, ground.Sum(piece => piece.To.Width * piece.To.Height) + lines.Sum(one => one.Box.Width * one.Box.Height), .01, what + ": a gap or twice the same place");
                Assert.IsTrue(ground.All(piece => (!hair.Has('t') || piece.From.Y >= hair.Own * scale - .02) && (!hair.Has('l') || piece.From.X >= hair.Own * scale - .02) && piece.From.Right <= width - (hair.Has('r') ? hair.Own * scale - .02 : 0) && piece.From.Bottom <= height - hair.Own * scale + .02), what + ": the line of the picture shows");
                var half = PadHairlines.Lay(hair, place, scale, place with { Width = 5 });
                Assert.IsTrue(half.All(one => one.Box.Right <= place.X + 5), what + ": only what is seen");
            }
            var divider = PadHairlines.Lay(kit.Hair("divider")!, new(200, 50, Math.Round(9 * scale), Math.Round(32 * scale)), scale);
            Assert.HasCount(theme == PadThemes.Wood ? 6 : 3, divider);
            Assert.AreEqual(1, divider.Select(one => one.Box.Width).Distinct().Count());
            Assert.AreEqual((50, 50 + Math.Round(32 * scale)), (divider.Min(one => one.Box.Y), divider.Max(one => one.Box.Bottom)));
            Assert.IsTrue(divider.Where(one => one.Box.Y == 50).All(one => one.Top.A == 0 && one.Bottom.A > 0), "its ends run out");
        }
        var said = new List<string>();
        foreach (var bad in new[] { "\"line\": 0, \"colour\": [\"#ffffff\", 1]", "\"line\": 1", "\"line\": 1, \"own\": 9, \"colour\": [\"#ffffff\", 1]" })
            Assert.IsNull(PadKit.Read(PadThemes.Wood, name => name == "themes/wood/theme.json" ? Encoding.UTF8.GetBytes("{\"ink\": {\"text\": \"#ffffff\"}, \"hair\": {\"row\": {" + bad + "}}}") : File_(name), said.Add), bad);
        Assert.HasCount(3, said);
    }

    // Wherever it stands on the screen: one that is drawn out by a pixel looks twice as thick as its neighbour.
    [TestMethod]
    public void The_line_between_two_names_is_as_thick_everywhere()
    {
        var line = Kit(PadThemes.Wood).Parts.Single(part => part.Name == "divider");
        foreach (var scale in new[] { 2 / 3d, .7114583, 1, 2 })
        {
            var (width, height) = (PadPartPieces.Size(line.Width, scale), PadPartPieces.Size(line.Height, scale));
            foreach (var place in new[] { new PadBox(100, 50, width - 1, 30), new(100, 50, width, 30), new(100, 50, width + 1, 30) })
            {
                var pieces = PadPartPieces.Lay(line, place, scale, width, height);
                Assert.IsTrue(pieces.All(piece => piece.To.Width == width && piece.From.Width == width));
                Assert.AreEqual((place.Y, place.Bottom), (pieces.Min(piece => piece.To.Y), pieces.Max(piece => piece.To.Bottom)), "as high as its place");
            }
        }
    }

    [TestMethod]
    public void Only_what_is_seen_is_drawn_and_a_picture_of_another_size_has_the_same_pieces()
    {
        var place = new PadBox(0, 0, 300, 100);
        var half = PadPartPieces.Lay(Nine, place, 1, 132, 132, new(0, 0, 150, 100));
        Assert.AreEqual(new PadBox(0, 0, 150, 100), PadBox.Around([.. half.Select(piece => piece.To)]));
        var (one, other) = (PadPartPieces.Lay(Nine, place, 1, 132, 132), PadPartPieces.Lay(Nine, place, 1, 264, 264));
        CollectionAssert.AreEqual(one.Select(piece => piece.To).ToArray(), other.Select(piece => piece.To).ToArray());
        Assert.IsTrue(one.Zip(other).All(pair => pair.Second.From == new PadBox(pair.First.From.X * 2, pair.First.From.Y * 2, pair.First.From.Width * 2, pair.First.From.Height * 2)));
        Assert.IsEmpty(PadPartPieces.Lay(Nine, place, 1, 132, 132, new(900, 900, 5, 5)));
    }

    [TestMethod]
    public void A_picture_brought_to_size_keeps_its_light_and_has_no_dark_seam()
    {
        // White and black in turn are half the light, which is 188 and not 128; clear pixels beside white ones leave no grey.
        byte[] Stripes(Func<int, byte[]> of) => [.. Enumerable.Range(0, 64 * 64).SelectMany(i => of(i % 64))];
        var grey = PadPartSize.Brought(Stripes(x => x % 2 == 0 ? [255, 255, 255, 255] : [0, 0, 0, 255]), 64, 64, 32, 32);
        Assert.AreEqual(188, grey[(16 * 32 + 16) * 4], 3);
        var edge = PadPartSize.Brought(Stripes(x => x < 31 ? [255, 255, 255, 255] : [0, 0, 0, 0]), 64, 64, 32, 32);
        for (var at = 0; at < edge.Length; at += 4) if (edge[at + 3] > 8) Assert.IsGreaterThan(250, edge[at], "a halo");
        var same = Stripes(x => [(byte)x, 2, 3, 200]);
        CollectionAssert.AreEqual(same, PadPartSize.Brought(same, 64, 64, 64, 64));
        CollectionAssert.AreEqual(new byte[] { 200, 100, 50, 9, 0, 0, 0, 255 }, PadPartSize.Tinted([204, 204, 204, 9, 0, 0, 0, 255], new(200, 100, 50)));
    }

    // ---- What is read

    private static double Light(double red, double green, double blue)
    {
        static double Part(double part) => part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4);
        return .2126 * Part(red) + .7152 * Part(green) + .0722 * Part(blue);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Theme, string Part), HdPngImage> Pictures = new();

    // The contrast 99 of 100 pixels of the middle of the parts reach that lie over each other for a kind, over a white world and over a black one.
    private static double Contrast(PadKit kit, string kind, string state, PadColour ink, string? under = null, PadColour? over = null)
    {
        var laid = (under is null || under == kind ? [] : kit.For(under)!).Concat(kit.For(kind, state)!).Select(one => one.Part).Select(part =>
        {
            int Side(double units) => (int)((units + part.Out) * PadPart.Master);
            var (left, top, right, bottom) = part.Stretch switch { PadStretch.Three => (Side(part.Cut.Left), Side(10), Side(part.Cut.Right), Side(10)), _ => (Side(part.Cut.Left), Side(part.Cut.Top), Side(part.Cut.Right), Side(part.Cut.Bottom)) };
            return (Image: Pictures.GetOrAdd((kit.Theme, part.Name), _ => HdPng.Decode(kit.Picture(part)!, 1 << 25).Image!), Left: left, Top: top, Wide: part.Width * PadPart.Master - left - right, High: part.Height * PadPart.Master - top - bottom);
        }).ToArray();
        var (own, all) = (Light(ink.R / 255d, ink.G / 255d, ink.B / 255d), new List<double>());
        foreach (var world in new[] { 0d, 1d })
        {
            var found = new List<double>();
            // Of a large ground one pixel of 7 each way is enough: more than a hundred thousand.
            var step = laid[0].Wide > 1000 ? 7 : 1;
            for (var y = 0; y < laid[0].High; y += step) for (var x = 0; x < laid[0].Wide; x += step)
            {
                double[] ground = [world, world, world];
                foreach (var (image, left, top, wide, high) in laid)
                {
                    var at = ((top + y % high) * image.Width + left + x % wide) * 4;
                    var alpha = image.Rgba[at + 3] / 255d;
                    for (var i = 0; i < 3; i++) ground[i] = image.Rgba[at + i] / 255d * alpha + ground[i] * (1 - alpha);
                }
                // What code lays over the parts.
                if (over is { } veil) ground = [.. new[] { veil.R, veil.G, veil.B }.Zip(ground, (own, below) => own / 255d * (veil.A / 255d) + below * (1 - veil.A / 255d))];
                var light = Light(ground[0], ground[1], ground[2]);
                found.Add((Math.Max(own, light) + .05) / (Math.Min(own, light) + .05));
            }
            found.Sort();
            all.Add(found[found.Count / 100]);
        }
        return all.Min();
    }

    [TestMethod]
    public void Every_text_of_the_play_screen_has_the_contrast_of_the_rules_in_both_themes()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            foreach (var (kind, state, ink, asked) in new[] { ("plate", "", "text", 4.5), ("plate", "", "dim", 4.5), ("plate", ".grey", "off", 3), ("plate", ".marked", "marked", 4.5), ("panel.slot", "", "text", 4.5), ("panel.slot", ".grey", "off", 3), ("notice", "", "text", 4.5),
                ("prompt", "", "text", 4.5), ("prompt", ".held", "text", 4.5), ("sign", "", "sign", 4.5), ("sign", ".grey", "sign.grey", 3) })
                Assert.IsGreaterThanOrEqualTo(asked, Contrast(kit, kind, state, kit.Ink(ink)), $"{theme}: {ink} on {kind}{state}");
        }
    }

    // In play and in the hero's turn, at every moment of the pulse and without motion, where more words stand beside the row.
    [TestMethod]
    public void The_warning_of_the_fatigue_is_read_in_both_themes_at_every_moment_of_its_pulse()
    {
        double?[] moments = [null, .. Enumerable.Range(0, 20).Select(i => (double?)PadActiveSpells.PulseAt(i * .1)).Distinct()];
        Assert.IsTrue(moments.Min() < .5 && moments.Max() == 1);
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            foreach (var turn in new[] { false, true }) foreach (var moment in moments)
            {
                var facts = PadHudTests.Full with { Points = turn ? 9 : null, Fights = turn, Active = PadHudTests.Full.Active! with { Lasts = 20, Pulse = moment } };
                var marks = PadPicture.DrawHud(PadHud.Elements(facts, [], Measure), Measure, kit: kit);
                var words = marks.Where(mark => mark.Kind == PadMarkKind.Text && (mark.Text.StartsWith('\u2212') || mark.Text.StartsWith("fatigue for", StringComparison.Ordinal))).ToArray();
                Assert.HasCount(moment is null ? 2 : 1, words);
                foreach (var word in words)
                {
                    Assert.AreEqual((1d, kit.Of(PadActiveRow.WarnsInWords)), (word.Strength, word.Colour), $"{theme}, turn {turn}, {moment}: {word.Text}");
                    foreach (var ground in new[] { "plate", "panel" }.Where(ground => kit.For(ground, "") is not null)) Assert.IsGreaterThanOrEqualTo(4.5, Contrast(kit, ground, "", word.Colour), $"{theme}, turn {turn}: {word.Text} on {ground}");
                }
            }
        }
    }

    // The frame of the pages, the logbook and the book: nothing plain is left, and a line stands between the tabs.
    [TestMethod]
    public void The_logbook_and_a_book_are_drawn_wholly_with_the_kit_at_every_size()
    {
        var seen = new HashSet<string>();
        foreach (var theme in PadThemes.All) foreach (var look in Looks) TestLook.With(look, () =>
        {
            var kit = Kit(theme);
            foreach (var open in PadLogbookPageTests.Scenes().Concat(PadReadingPageTests.Scenes()))
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                if (!kit.Dresses(stack.Top.Layer.Id) || stack.Top is TestPage) continue;
                seen.Add(stack.Top.Layer.Id);
                var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
                // The line through a finished entry is two high.
                Assert.IsFalse(marks.Any(mark => mark.Kind is PadMarkKind.Frame || mark.Kind == PadMarkKind.Fill && mark.Box.Height != 2), $"{theme} {look} {scene.Name}");
                CollectionAssert.IsSubsetOf(stack.Top.Layer.Id == PadPages.Of(Arcanum.World.InterfaceMode.Book) ? new[] { "panel", "focus" } : ["page", "held", "divider", "focus", "panel"], Parts(marks), $"{theme} {look} {scene.Name}");
            }
        });
        CollectionAssert.AreEquivalent(new[] { PadPageFrame.ScreenOf(PadTab.Logbook), "logbook filter", "logbook entry", PadPages.Of(Arcanum.World.InterfaceMode.Book) }, seen.ToArray());
    }

    // The ground of a page is wider than a screen of 16:9, and below itself it stands moved along, so nothing is seen twice side by side or over itself.
    [TestMethod]
    public void The_ground_of_a_page_has_no_repeat_that_shows_and_fills_every_shape_of_the_window()
    {
        var page = Kit(PadThemes.Wood).Parts.Single(part => part.Name == "page");
        foreach (var (wide, high) in new[] { (1920, 1080), (1920, 1200), (2560, 1080), (3840, 1080) })
        {
            var pieces = PadPartPieces.Lay(page, new(0, 0, wide, high), 1, page.Width, page.Height);
            Assert.AreEqual(new PadBox(0, 0, wide, high), PadBox.Around([.. pieces.Select(piece => piece.To)]));
            Assert.AreEqual(wide * high, pieces.Sum(piece => piece.To.Width * piece.To.Height), .01);
            foreach (var row in pieces.GroupBy(piece => piece.To.Y)) for (var x = 0; x + page.Width < wide; x += page.Width) Assert.HasCount(1, row.Where(piece => piece.To.X <= x && piece.To.Right > x).ToArray());
            double At(double y) => pieces.Where(piece => piece.To.Y == y).MinBy(piece => piece.To.X)!.From.X;
            Assert.AreEqual(page.Width * .375, At(page.Height) - At(0));
        }
    }

    [TestMethod]
    public void Every_text_of_the_pages_has_the_contrast_of_the_rules_in_both_themes()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            var (blue, green, red) = (kit.Of(PadPicture.Blue), kit.Of(PadPicture.Green), kit.Of(PadPicture.Red));
            foreach (var (kind, state, ink, asked) in new[] { ("page", "", kit.Ink("text"), 4.5), ("page", "", kit.Ink("tab"), 4.5), ("tab", ".marked", kit.Ink("marked"), 4.5), ("tab", ".marked", kit.Ink("tab.marked"), 4.5), ("row", "", kit.Ink("text"), 4.5), ("row", "", kit.Ink("dim"), 4.5), ("row", "", blue, 4.5), ("row", "", green, 4.5), ("row", "", red, 4.5),
                ("row", ".grey", kit.Ink("off"), 3), ("row", ".focus", kit.Ink("focus"), 4.5), ("row", ".focus.grey", kit.Ink("focus.off"), 3) })
                Assert.IsGreaterThanOrEqualTo(asked, Contrast(kit, kind, state, ink, "page"), $"{theme}: {ink} on {kind}{state}");
            // What is read in a panel: a book and an entry of the logbook.
            foreach (var ink in new[] { kit.Ink("text"), blue }) Assert.IsGreaterThanOrEqualTo(7, Contrast(kit, "panel", "", ink, "page"), $"{theme}: {ink} in a panel");
            foreach (var ink in new[] { kit.Ink("title"), kit.Ink("dim"), green, red }) Assert.IsGreaterThanOrEqualTo(4.5, Contrast(kit, "panel", "", ink, "page"), $"{theme}: {ink} in a panel");
        }
    }

    // The sheet of the character: values in the light ink, what is given and not kept in orange, a small line that lies on the ground of the page until it has the focus, the letters of an attribute, a heading and a resistance.
    [TestMethod]
    public void Every_text_of_the_character_has_the_contrast_of_the_rules_in_both_themes()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            var (taken, better, worse, light) = (kit.Of(PadPicture.Taken), kit.Of(PadPicture.Green), kit.Of(PadPicture.Red), kit.Ink("text"));
            foreach (var (kind, state, inks) in new (string, string, PadColour[])[]
            {
                ("row", "", [light, taken, better, worse, kit.Ink("letters"), kit.Ink("dim")]), ("row", ".marked", [light, taken, kit.Ink("marked"), kit.Ink("letters")]), ("page", "", [kit.Ink("line"), kit.Ink("line.lit"), light, taken, kit.Ink("heading.quiet")]),
                ("panel", "", [kit.Ink("line"), light, taken, kit.Ink("letters"), kit.Ink("dim")]),
            })
                foreach (var ink in inks) Assert.IsGreaterThanOrEqualTo(4.5, Contrast(kit, kind, state, ink, "page"), $"{theme}: {ink} on {kind}{state}");
            foreach (var ink in new[] { light, taken, kit.Ink("line.lit") }) Assert.IsGreaterThanOrEqualTo(4.5, Contrast(kit, "page", "", ink, over: PadCharacterLook.Lit), $"{theme}: {ink} on a line that is lit");
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(kit, "line", ".focus", kit.Ink("line.focus"), "page"), $"{theme}: a small line in focus");
            Assert.IsGreaterThanOrEqualTo(3, Contrast(kit, "row", "", kit.Ink("off"), "page"), $"{theme}: a resistance of nothing");
        }
    }

    // All of the character is drawn with the kit: no plain frame, and no plain plate but the parts of a bar, the light on a line and the marks on a tube.
    [TestMethod]
    public void The_character_is_drawn_wholly_with_the_kit_at_every_size()
    {
        var seen = new HashSet<string>();
        foreach (var theme in PadThemes.All) foreach (var look in Looks) TestLook.With(look, () =>
        {
            var kit = Kit(theme);
            foreach (var open in PadCharacterPageTests.Scenes())
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                Assert.IsTrue(kit.Dresses(stack.Top.Layer.Id), $"{scene.Name}: {stack.Top.Layer.Id}");
                seen.Add(stack.Top.Layer.Id);
                var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
                Assert.IsFalse(marks.Any(mark => mark.Kind is PadMarkKind.Frame), $"{theme} {look} {scene.Name}");
                Assert.IsTrue(marks.Any(mark => mark.Kind == PadMarkKind.Part), $"{theme} {look} {scene.Name}");
            }
        });
        Assert.HasCount(4, seen);
    }

    // The bag, trade, a search, a pocket and a companion's belongings, with their menus: no frame and no ground is plain but the one things lie on.
    [TestMethod]
    public void Every_page_with_things_is_drawn_wholly_with_the_kit_at_every_size()
    {
        var seen = new HashSet<string>();
        foreach (var theme in PadThemes.All) foreach (var look in Looks) TestLook.With(look, () =>
        {
            var kit = Kit(theme);
            foreach (var open in PadBagPageTests.Scenes().Concat(PadExchangePageTests.Scenes()).Concat(PadTradePageTests.Scenes()).Concat(PadPocketPageTests.Scenes()))
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                if (!stack.Layers.All(page => kit.Dresses(page.Layer.Id))) continue;
                seen.Add(stack.Top.Layer.Id);
                var plain = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit).Where(mark => mark.Kind == PadMarkKind.Frame || mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Well with { A = mark.Colour.A } && mark.Colour.A != 87).ToArray();
                Assert.IsEmpty(plain, $"{theme} {look} {scene.Name}: {string.Join("; ", plain.Take(3))}");
            }
        });
        CollectionAssert.IsSubsetOf(new[] { PadPageFrame.ScreenOf(PadTab.Inventory), PadPages.BagChoice, PadBagPage.Menu, "bag move", PadPages.Of(Arcanum.World.InterfaceMode.Loot), PadPages.Of(Arcanum.World.InterfaceMode.Barter), PadPages.Of(Arcanum.World.InterfaceMode.Steal),
            PadPages.Belongings, PadPages.Shop, PadExchangePage.Menu }, seen.ToArray());
    }

    [TestMethod]
    public void A_thing_lies_on_the_ground_of_the_bag_and_its_focus_and_its_number_are_clear_of_it()
    {
        var (_, _, stack, _) = PadBagPageTests.OpenForKit();
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);
            foreach (var mark in marks.Where(mark => mark.Text is "cell" or "thing" && mark.Kind == PadMarkKind.Part && mark.Box.X < 1364 && mark.Box.Y < 818)) Assert.AreEqual(PadPicture.Well, mark.Ground, $"{theme}: {mark.Text} at {mark.Box}");
            var well = Light(PadPicture.Well.R / 255d, PadPicture.Well.G / 255d, PadPicture.Well.B / 255d);
            double Over(PadColour ink) => (Light(ink.R / 255d, ink.G / 255d, ink.B / 255d) + .05) / (well + .05);
            Assert.IsGreaterThanOrEqualTo(4.5, Over(kit.Ink("count")), theme);
            Assert.IsGreaterThanOrEqualTo(3, Over(kit.Ink("off")), theme);
            // The frame of the focus: its light line against the ground, also where what lies in it is as dark as that.
            foreach (var (part, asked) in new[] { ("focus.thing", 4.5), ("focus.off", 3) })
            {
                var image = HdPng.Decode(kit.Picture(kit.Parts.Single(one => one.Name == part))!, 1 << 24).Image!;
                var lightest = 0d;
                for (var y = image.Height / 3; y < image.Height * 2 / 3; y++) for (var x = 0; x < image.Width / 6; x++) { var at = (y * image.Width + x) * 4; if (image.Rgba[at + 3] > 200) lightest = Math.Max(lightest, Light(image.Rgba[at] / 255d, image.Rgba[at + 1] / 255d, image.Rgba[at + 2] / 255d)); }
                Assert.IsGreaterThanOrEqualTo(asked, (lightest + .05) / (well + .05), $"{theme}: {part}");
            }
            foreach (var (kind, ink, asked) in new[] { ("field", "text", 4.5), ("field", "off", 3), ("box", "text", 4.5), ("box", "dim", 4.5) }) Assert.IsGreaterThanOrEqualTo(asked, Contrast(kit, kind, "", kit.Ink(ink), "page"), $"{theme}: {ink} on {kind}");
        }
    }

    [TestMethod]
    public void On_the_sign_of_the_cross_the_arm_that_is_meant_is_light_and_the_others_are_dark()
    {
        (string Label, int X, int Y)[] arms = [("D-pad Up", 20, 7), ("D-pad Right", 33, 20), ("D-pad Down", 20, 33), ("D-pad Left", 7, 20)];
        foreach (var theme in PadThemes.All)
        {
            var kit = Kit(theme);
            // The light of the middle of an arm, 6 × 6 units.
            double[] Arms(string kind, string state)
            {
                var part = kit.For(kind, state)!.Single().Part;
                var image = HdPng.Decode(kit.Picture(part)!, 1 << 24).Image!;
                return [.. arms.Select(arm => (from y in Enumerable.Range(arm.Y * 2 - 6, 12) from x in Enumerable.Range(arm.X * 2 - 6, 12) let at = (y * image.Width + x) * 4 select Light(image.Rgba[at] / 255d, image.Rgba[at + 1] / 255d, image.Rgba[at + 2] / 255d)).Average())];
            }
            for (var meant = 0; meant < arms.Length; meant++)
            {
                var kind = PadSigns.Cross(PadSigns.Of(arms[meant].Label))!;
                var (usual, off) = (Arms(kind, ""), Arms(kind, ".grey"));
                for (var other = 0; other < arms.Length; other++) if (other != meant)
                {
                    Assert.IsGreaterThan(4.5, (usual[meant] + .05) / (usual[other] + .05), $"{theme} {kind}");
                    Assert.IsInRange(1.5, 4, (off[meant] + .05) / (off[other] + .05), $"{theme} {kind}, off");
                }
            }
            var all = Arms(PadSigns.Cross(PadSigns.Of("D-pad"))!, "");
            Assert.IsGreaterThan(.3, all.Min(), theme);
        }
        Assert.IsNull(PadSigns.Cross(PadSign.Cross));
    }

    // ---- The signs of every pad

    [TestMethod]
    public void Every_family_has_its_signs_as_shapes_or_letters_and_none_as_a_word()
    {
        string Signs(GlyphFamily family) => string.Join(" ", new[] { A, B, X, Y, LB, RB, L3, R3, View, Menu }.Select(button => ControllerGlyphs.Label(family, button)).Select(label => PadSigns.Of(label) is var sign && sign != PadSign.Letters ? $"<{sign}>" : label));
        Assert.AreEqual("A B X Y LB RB L3 R3 <View> <Menu>", Signs(GlyphFamily.Xbox));
        Assert.AreEqual("<Cross> <Circle> <Square> <Triangle> L1 R1 L3 R3 <Create> <Menu>", Signs(GlyphFamily.PlayStation));
        Assert.AreEqual("B A Y X L R L3 R3 <Minus> <Plus>", Signs(GlyphFamily.Nintendo));
        Assert.AreEqual("A B X Y L1 R1 L3 R3 <View> <Menu>", Signs(GlyphFamily.SteamDeck));
        CollectionAssert.AreEqual(new[] { "LT RT", "L2 R2", "ZL ZR", "L2 R2" }, Families.Select(family => ControllerGlyphs.Trigger(family, false) + " " + ControllerGlyphs.Trigger(family, true)).ToArray());
    }

    [TestMethod]
    public void No_page_names_a_button_by_the_word_of_another_pad_and_rows_keep_their_places()
    {
        var (seen, signs) = (0, 0);
        foreach (var kit in new[] { null, Everywhere(PadThemes.Glass) }) foreach (var open in Scenes())
        {
            PadBox[]? rows = null;
            foreach (var family in Families) TestLook.On(family, () =>
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(PadLook.Usual, Measure, family);
                scene.Pad.Wait(.1);
                if (stack.Top.Layer.OriginalWindow) return;
                seen++;
                string[] own = [.. Enum.GetValues<ControllerButtons>().Select(button => ControllerGlyphs.Label(family, button)).Append(ControllerGlyphs.Trigger(family, false)).Append(ControllerGlyphs.Trigger(family, true))];
                var marks = PadPicture.Draw(stack, family, PadHoldMode.Hold, Measure, kit);
                foreach (var mark in marks.Where(mark => mark.Kind == PadMarkKind.Sign)) { signs++; Assert.Contains(mark.Text, own, $"{family} {scene.Name}"); }
                var text = string.Join("\n", marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text).Concat(stack.Elements(stack.Top).SelectMany(element => new[] { element.Text, element.Detail })).Append(stack.Notice?.Invoke() ?? ""));
                foreach (Match word in Regex.Matches(text, @"\b(LB|RB|LT|RT|LS|RS|L1|R1|L2|R2|ZL|ZR|D-pad \w+)\b|(?<=\b(?:press|hold|held|with|and|on) )[ABXY]\b(?! \w+ly)", RegexOptions.None))
                    Assert.Contains(word.Value, own, $"{family} {scene.Name}: {text}");
                PadBox[] now = [.. stack.Elements(stack.Top).Where(element => element.Kind is PadElementKind.Entry or PadElementKind.Thing or PadElementKind.Panel && element.Strip is null).Select(element => element.Box)];
                if (rows is null) rows = now; else CollectionAssert.AreEqual(rows, now, $"{family} {scene.Name}: the rows moved");
                foreach (var (sign, width) in marks.Where(mark => mark.Kind == PadMarkKind.Sign).Select(mark => (mark, Measure(mark.Text, mark.Size, true))))
                    if (PadSigns.Of(sign.Text) == PadSign.Letters) Assert.IsTrue(sign.Text.Length == 1 || width <= sign.Box.Width - 16, $"{family}: {sign.Text} has room on its plate");
                var pills = PadPicture.Pills(stack.Prompts(family), Measure);
                Assert.IsTrue(pills.Count == 0 || pills[0].Box.X >= 96, $"{family} {scene.Name}: the prompts have room");
            });
        }
        Assert.IsGreaterThan(400, seen);
        Assert.IsGreaterThan(1000, signs);
    }
}
