using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The line of prompts in the hero's turn beside health, fatigue and the panel of the points (ARC-GPAD-7111), laid with the widths the letters have in the font of the pad.</summary>
[TestClass]
public sealed class PadTurnPromptsTests
{
    private const double Smallest = 22, Apart = 14;
    private static readonly GlyphFamily[] Families = [GlyphFamily.Xbox, GlyphFamily.PlayStation, GlyphFamily.Nintendo, GlyphFamily.SteamDeck];
    // Every word A has in a turn while the menu of a target can be opened (PadTargetWords.Of, PadTurnWords.Word).
    private static readonly string[] Acts = ["Attack", "Throw", "Talk", "Take", "Search", "Open", "Close", "Use", PadTargetWords.GoThere, "Pull", PadTurnWords.GoNearer];

    // Alegreya at the weight of the prompts, in thousandths of the em. Pairs that stand closer are not counted: a line is a little shorter in the game.
    private static readonly Dictionary<char, int> Advances = Letters("a474 b510 c427 d537 e454 f335 g505 h538 i287 j260 k506 l253 m835 n554 o506 p532 q516 r396 s405 t331 u543 v455 w720 x484 y454 z459 "
        + "A603 B611 C621 D699 E593 F521 G661 H751 I363 J329 K641 L517 M844 N723 O684 P562 Q689 R625 S534 T556 U670 V616 W946 X667 Y564 Z573 1349 2479 3423 4461 5429 6464 7423 8483 9459 0519 ,282 :238");

    private static Dictionary<char, int> Letters(string table) => new(table.Split(' ').Select(one => KeyValuePair.Create(one[0], int.Parse(one.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture)))) { [' '] = 187 };

    // As PadCanvas measures: the size is made larger by the height of the letters and then a whole number of pixels.
    private static PadMeasure Font(double scale) => (text, size, heavy) => text.Sum(letter => Advances.GetValueOrDefault(letter, 1000)) / 1000d * (heavy ? 1.1 : 1) * Math.Ceiling(size * scale / .979 - .01) / scale;

    // The look's own scale, that of 1280x800 and of 3840x2160, and some windows between them where the text has just become a whole pixel larger: there it is the widest beside the panel, most of all in the smallest window.
    private static readonly double[] Scales = [1, 2 / 3d, 2, .. new[] { 15, 16, 18, 21, 26 }.Select(pixels => (pixels + .02) * .979 / Smallest)];

    private static IEnumerable<(PadLook Look, double Scale, GlyphFamily Family, PadHoldMode Holds)> Cases() =>
        from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } from scale in Scales from family in Families from holds in new[] { PadHoldMode.Hold, PadHoldMode.Toggle }
        select (new PadLook(size, television), scale, family, holds);

    // The prompts of the layer on top meet nothing of the HUD, stay as far from it as in the prototype and inside of their line, and their text is no smaller than the smallest.
    private static void Lay(PadStack stack, string what)
    {
        foreach (var (look, scale, family, holds) in Cases())
        {
            var hud = PadHud.Elements(PadHudTests.Calm with { Fights = true, Points = 8, Takes = 7 }, [], look.Widths(PadTextSizeTests.Measure), look);
            foreach (var id in new[] { "health", "fatigue", "turn" }) Assert.IsTrue(hud.Any(element => element.Id == id), id);
            (stack.LineFrom, stack.LineRaise, stack.Type) = (PadHud.PromptsFrom(hud, look), look.Raise, () => new(look, look.Widths(Font(scale)), family));
            var prompts = stack.Prompts(family, holds);
            var pills = PadPicture.Pills(prompts, Font(scale), look, stack.LineFrom, stack.LineRaise, stack.LineRoom);
            var (end, said) = (hud.Where(element => element.Id is "health" or "fatigue" or "turn").Max(element => element.Box.Right), $"{what}, {look}, {scale:0.##}, {family}, {holds}: {string.Join(" | ", pills.Select(pill => pill.Words))}");
            Assert.IsGreaterThanOrEqualTo(end + Apart - .01, pills[0].Box.X, said);
            Assert.IsLessThanOrEqualTo(PadPicture.PromptLine.Right + .01, pills[^1].Box.Right, said);
            var texts = PadPicture.Draw(stack, family, holds, Font(scale)).Where(mark => mark.Kind == PadMarkKind.Text && pills.Any(pill => pill.Words == mark.Text)).ToArray();
            Assert.IsTrue(texts.Length >= pills.Count && texts.All(mark => mark.Size >= Smallest), said);
        }
    }

    [TestMethod]
    public void The_longest_prompts_of_a_turn_keep_off_the_points()
    {
        foreach (var act in Acts)
        {
            var (world, turn, _, pad) = PadTurnPageTests.Opened();
            turn.View = PadTurnPageTests.Foe with { Word = new(act, true) };
            pad.Wait(PadTurnPage.Settles + .05);
            Assert.HasCount(PadStack.MostPrompts, pad.Stack.Prompts(GlyphFamily.Xbox), act);
            Lay(pad.Stack, act);
            world.HeroWalks = true;
            Lay(pad.Stack, act + " on the way");
        }
        var (_, rests, _, other) = PadTurnPageTests.Opened();
        rests.View = PadTurnPageTests.AtHero with { MayLeave = true };
        other.Wait(1);
        Lay(other.Stack, "at the hero");
    }

    [TestMethod]
    public void The_longest_prompts_of_a_choice_keep_off_the_points()
    {
        // Only a spell asks whom it spares; the other acts have the longer words.
        foreach (var (act, spares) in new (string, bool?)[] { ("Cast", true), ("Cast", false), ("Use", true), ("Pick the pocket", null), ("Pick the lock", null) })
        {
            var stack = PadChoicePageTests.Stack(act, spares);
            Assert.HasCount(spares is null ? 4 : 5, stack.Prompts(GlyphFamily.Xbox), act);
            Lay(stack, act);
        }
    }
}
