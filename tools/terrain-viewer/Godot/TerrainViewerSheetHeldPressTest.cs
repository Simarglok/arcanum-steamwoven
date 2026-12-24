using System.Reflection;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-5430 (ledger CHW29): the sheet's + and − act on the press and again at each repeat of a held button, through the views' own GUI input: the press, the repeat past 250 ms, the pointer off the button and
    /// back, the release, the focus-out, a hidden view, and on the technology and spells pages one step for a press (Steamwoven) or the alternation (Original).</summary>
    private static async Task AssertSheetHeldPressAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-5430 sheet held press self-test: " + why); }
        static void Button(Control view, Vector2 at, bool pressed) => view._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
        static void Move(Control view, Vector2 at) => view._GuiInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        static void Give(Control view, string field, object value) => view.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(view, value);
        static Vector2 In((int X, int Y) place) => new(place.X + 3, place.Y + 3);
        var blank = ImageTexture.CreateFromImage(Image.CreateEmpty(16, 16, false, Image.Format.Rgba8));
        IReadOnlyDictionary<int, Texture2D[]> art = Enumerable.Range(0, 900).ToDictionary(number => number, _ => new Texture2D[] { blank });
        var nowhere = new Vector2(-50, -50);
        // The views' clock is the engine's: a far later time makes a repeat due, and the frames of this test never do.
        long later = 0;
        long Due() => (long)Time.GetTicksMsec() + (later += 1000);
        var layer = new CanvasLayer();
        host.AddChild(layer);
        try
        {
            // The stats: + takes a point at the press, one more at each due repeat over it, none off it, none at the release.
            var sheet = new AreaCharacterSheetArtView();
            layer.AddChild(sheet);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            sheet._art = art;
            sheet.Visible = true;
            var steps = new List<(int Row, bool Plus)>();
            var sounds = new List<int>();
            var (tabs, cycles, closes) = (0, 0, 0);
            sheet.StatPressed += (row, plus) => steps.Add((row, plus));
            sheet.SoundRequested += sounds.Add;
            sheet.TabSelected += _ => tabs++;
            sheet.CycleRequested += _ => cycles++;
            sheet.CloseRequested += () => closes++;
            var plusAt = In(AreaCharacterSheetArtLayout.Plus(2));
            var minusAt = In(AreaCharacterSheetArtLayout.Minus(3));
            Button(sheet, plusAt, true);
            Require(steps.SequenceEqual([(2, true)]) && sounds.SequenceEqual([3000]), "a stat's + acts on the press");
            sheet.PollHeld((long)Time.GetTicksMsec());
            Require(steps.Count == 1, "no repeat before 251 ms");
            sheet.PollHeld(Due());
            sheet.PollHeld(Due());
            Require(steps.Count == 3 && steps.All(step => step == (2, true)) && sounds.SequenceEqual([3000, 3000, 3000]), "each due repeat takes one more point with the press sound");
            Move(sheet, nowhere);
            sheet.PollHeld(Due());
            Move(sheet, minusAt);
            sheet.PollHeld(Due());
            Require(steps.Count == 3 && sounds.Count == 3, "off the button nothing is pressed, another button included");
            Move(sheet, plusAt);
            Require(steps.Count == 3, "the pointer coming back presses nothing by itself");
            sheet.PollHeld(Due());
            Require(steps.Count == 4, "back over the held button the next due repeat presses it");
            Button(sheet, plusAt, false);
            sheet.PollHeld(Due());
            Require(steps.Count == 4 && sounds[^1] == 3001 && sounds.Count == 5 && closes == 0, "the release takes nothing, sounds once and ends the hold");
            Button(sheet, minusAt, true);
            Move(sheet, nowhere);
            Button(sheet, nowhere, false);
            Require(steps.Count == 5 && steps[^1] == (3, false) && sounds.Count == 6, "a − acts on the press; a release off it is silent");
            // A press on nothing dragged onto a button: the next due repeat presses it.
            Button(sheet, nowhere, true);
            Move(sheet, plusAt);
            Require(steps.Count == 5, "a drag onto a button presses nothing by itself");
            sheet.PollHeld(Due());
            Require(steps.Count == 6, "the next due repeat presses the button dragged onto");
            sheet._Notification((int)Node.NotificationWMWindowFocusOut);
            sheet.PollHeld(Due());
            Button(sheet, plusAt, false);
            Require(steps.Count == 6 && sounds.Count == 7, "the focus-out ends the hold: no repeat, and the release does nothing");
            Button(sheet, plusAt, true);
            sheet.Visible = false;
            sheet.PollHeld(Due());
            sheet.Visible = true;
            sheet.PollHeld(Due());
            Require(steps.Count == 7, "a hidden sheet ends the hold");
            // A tab shows its page on the press once; a follower arrow acts on the release and never repeats.
            var (_, tabX, tabY, _) = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Spells);
            Button(sheet, In((tabX, tabY)), true);
            sheet.PollHeld(Due());
            Button(sheet, In((tabX, tabY)), false);
            Require(tabs == 1 && sheet.Tab == AreaSheetTab.Spells, "a tab shows its page on the press");
            (sheet.ReadOnly, sheet.CycleShown) = (true, true);
            var (_, cycleX, cycleY) = AreaCharacterSheetArtLayout.Cycle(true);
            Button(sheet, In((cycleX, cycleY)), true);
            sheet.PollHeld(Due());
            Require(cycles == 0, "a follower arrow does not act on the press");
            Button(sheet, In((cycleX, cycleY)), false);
            Require(cycles == 1, "a follower arrow acts on the release");

            // The skills: a held + goes on; a group tab changes on the press.
            var page = new AreaCharacterSheetPageView();
            layer.AddChild(page);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            Give(page, "_art", art);
            page.Render(new AreaSkillsPageView([], 0, true), null);
            page.ShowPage(skills: true);
            var skillSteps = new List<(int Row, bool Plus)>();
            page.SkillPressed += (row, plus) => skillSteps.Add((row, plus));
            Button(page, In(AreaCharacterSheetPagesLayout.GroupTab(3)), true);
            Require(page.Group == 3, "a group tab shows its group on the press");
            Button(page, In(AreaCharacterSheetPagesLayout.GroupTab(3)), false);
            Button(page, In(AreaCharacterSheetPagesLayout.SkillPlus(1)), true);
            page.PollHeld(Due());
            Button(page, In(AreaCharacterSheetPagesLayout.SkillPlus(1)), false);
            Button(page, In(AreaCharacterSheetPagesLayout.SkillMinus(1)), true);
            page.PollHeld(Due());
            page._Notification((int)Node.NotificationWMWindowFocusOut);
            page.PollHeld(Due());
            Require(skillSteps.SequenceEqual([(13, true), (13, true), (13, false), (13, false)]), "a skill's + and − act on the press and at the repeat");

            // The degrees and the spells: the step moves both buttons, so the opposite one comes under the pointer.
            var original = false;
            var refuse = false;
            var degree = 2;
            var degreeSteps = new List<bool>();
            AreaTechPageView Tech() => new([.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Disciplines).Select(d => new AreaTechRow(d, d == 0 ? degree : 0, 0, 0, 0))], true);
            page.HeldStepAlternates = () => original;
            page.TechPressed += (_, plus) => { degreeSteps.Add(plus); if (!refuse) degree += plus ? 1 : -1; page.Render(null, Tech()); };
            page.Render(null, Tech());
            page.ShowPage(skills: false);
            var spells = new AreaCharacterSheetSpellsView();
            layer.AddChild(spells);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            Give(spells, "_art", art);
            var rank = 2;
            var rankSteps = new List<bool>();
            AreaSpellsPageView Spells() => new([], 0, [], rank, 0, 5, true);
            spells.HeldStepAlternates = () => original;
            spells.SpellPressed += (_, learn) => { rankSteps.Add(learn); if (!refuse) rank += learn ? 1 : -1; spells.Render(Spells()); };
            spells.Render(Spells());
            spells.ShowPage();
            foreach (var (name, view, poll, taken, slot, value) in new (string, Control, Action<long>, List<bool>, Func<int, (int X, int Y)>, Func<int>)[]
            {
                ("degree", page, page.PollHeld, degreeSteps, AreaCharacterSheetPagesLayout.DegreeSlot, () => degree), ("spell", spells, spells.PollHeld, rankSteps, AreaCharacterSheetSpellsLayout.Icon, () => rank),
            })
            {
                foreach (var plus in new[] { true, false })
                {
                    var from = value();
                    var at = In(slot(plus ? from : from - 1));
                    (original, refuse) = (false, false);
                    taken.Clear();
                    Button(view, at, true);
                    poll(Due());
                    poll(Due());
                    Button(view, at, false);
                    Require(taken.SequenceEqual([plus]) && value() == from + (plus ? 1 : -1), $"Steamwoven: a held {name} {(plus ? "+" : "-")} takes one step and its release none (got {string.Join(",", taken)})");
                    // Back to the start with the opposite button, then the Original rules.
                    Button(view, at, true); Button(view, at, false);
                    Require(value() == from, $"the opposite {name} button stands in the pressed one's place");
                    original = true;
                    taken.Clear();
                    Button(view, at, true);
                    poll(Due());
                    poll(Due());
                    Button(view, at, false);
                    Require(taken.SequenceEqual([plus, !plus, plus]) && value() == from + (plus ? 1 : -1), $"Original: a held {name} {(plus ? "+" : "-")} steps back and forth and its release takes none (got {string.Join(",", taken)})");
                    Button(view, at, true); Button(view, at, false);
                    // A refused step moves nothing: the button stays held and the refusal comes at each repeat in both modes.
                    foreach (var mode in new[] { false, true })
                    {
                        (original, refuse) = (mode, true);
                        taken.Clear();
                        Button(view, at, true);
                        poll(Due());
                        Button(view, at, false);
                        Require(taken.SequenceEqual([plus, plus]) && value() == from, $"a refused {name} {(plus ? "+" : "-")} is refused again at the repeat");
                    }
                }
            }
        }
        finally { layer.QueueFree(); }
    }
}
