using System.Reflection;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-5598 (ledger CHW29, ALP16): the schematic window, the save list, the scheme list and the quantity pane act on the press and again at each repeat of a held button, through the views' own GUI input: the press, the repeat
    /// past 250 ms, the pointer off the button and back, the release, the focus-out, a hidden view, the ends, and the held scroll track in both rule modes.</summary>
    private static async Task AssertWindowHeldPressAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-5598 window held press self-test: " + why); }
        static void Button(Control view, Vector2 at, bool pressed) => view._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
        static void Move(Control view, Vector2 at) => view._GuiInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        static void Give(Control view, string field, object value) => view.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(view, value);
        static Vector2 In((int X, int Y) place) => new(place.X + 3, place.Y + 3);
        static ImageTexture Blank(int width, int height) => ImageTexture.CreateFromImage(Image.CreateEmpty(width, height, false, Image.Format.Rgba8));
        const int FocusOut = (int)Node.NotificationWMWindowFocusOut;
        var nowhere = new Vector2(-50, -50);
        // The views' clock is the engine's: a far later time makes a repeat due, and the frames of this test never do.
        long later = 0;
        long Due() => (long)Time.GetTicksMsec() + (later += 1000);
        var glyph = new AreaInterfaceFrame(5, 8, Enumerable.Repeat((byte)255, 5 * 8 * 4).ToArray(), 6);
        var font = new AreaArtFontFace(Enumerable.Repeat(glyph, 225).ToArray());
        var layer = new CanvasLayer();
        host.AddChild(layer);
        try
        {
            // The schematic window: the arrows turn a page on the press and at each repeat, up to the end, where the arrow is hidden.
            var schematic = new AreaSchematicWindowView();
            layer.AddChild(schematic);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var blank = Blank(16, 16);
            schematic.SetArt(Enumerable.Range(0, 900).ToDictionary(number => number, _ => new Texture2D[] { blank }), new(font, font, font, font));
            var (page, tab, discipline, assembled, closes) = (0, AreaSchematicTab.Learned, 0, 0, 0);
            var turns = new List<int>();
            var sounds = new List<int>();
            void Show() => schematic.Render(new(tab, discipline, "", page, 4, 0, false, "", "", null, null, null, 1, AssemblyButton.CanAssemble, null, "", 0, null));
            schematic.PageRequested += by => { turns.Add(by); page += by; Show(); };
            schematic.TabRequested += chosen => { tab = chosen; Show(); };
            schematic.DisciplineRequested += chosen => { discipline = chosen; page = 0; Show(); };
            schematic.AssembleRequested += () => assembled++;
            schematic.CloseRequested += () => closes++;
            schematic.SoundRequested += sounds.Add;
            Show();
            var next = In(AreaSchematicWindowLayout.Next);
            var previous = In(AreaSchematicWindowLayout.Previous);
            Button(schematic, next, true);
            schematic.PollHeld((long)Time.GetTicksMsec());
            Require(page == 1 && sounds.SequenceEqual([3000]), "a page arrow turns one page on the press, with no repeat before 251 ms");
            Move(schematic, nowhere);
            schematic.PollHeld(Due());
            Move(schematic, previous);
            schematic.PollHeld(Due());
            Require(page == 1 && sounds.Count == 1, "off the arrow nothing is pressed, the other arrow included");
            Move(schematic, next);
            schematic.PollHeld(Due());
            Require(page == 2, "back over the arrow the next due repeat turns another page");
            Button(schematic, next, false);
            schematic.PollHeld(Due());
            Require(page == 2 && sounds.SequenceEqual([3000, 3000, 3001]), "the release turns no page and ends the hold");
            Button(schematic, next, true);
            schematic.PollHeld(Due());
            schematic.PollHeld(Due());
            Button(schematic, next, false);
            Require(page == 3 && sounds.Count == 4 && closes == 0, "on the last page the hidden arrow turns nothing and is silent, its release too");
            Button(schematic, previous, true);
            foreach (var _ in Enumerable.Range(0, 5)) schematic.PollHeld(Due());
            Button(schematic, previous, false);
            Require(page == 0 && turns.SequenceEqual([1, 1, 1, -1, -1, -1]), "a held previous arrow stops on the first page");
            sounds.Clear();
            var found = In(AreaSchematicWindowLayout.ListTab(true));
            Button(schematic, found, true);
            Require(tab == AreaSchematicTab.Found, "the found tab shows its list on the press");
            Button(schematic, found, false);
            var other = In(AreaSchematicWindowLayout.DisciplineTab(3));
            Button(schematic, other, true);
            Require(discipline == 3, "a discipline tab shows on the press");
            schematic.PollHeld(Due());
            Button(schematic, other, false);
            Require(sounds.SequenceEqual([3000, 3001, 3000]), "the chosen discipline ignores the repeat, a radio member has no release sound");
            var combine = In(AreaSchematicWindowLayout.Assemble);
            Button(schematic, combine, true);
            schematic.PollHeld(Due());
            Require(assembled == 0, "Combine does not act on the press or the repeat");
            Button(schematic, combine, false);
            Require(assembled == 1, "Combine acts once, on the release");
            Button(schematic, next, true);
            schematic._Notification(FocusOut);
            schematic.PollHeld(Due());
            Button(schematic, next, false);
            Require(page == 1, "the focus-out ends the hold");
            Button(schematic, next, true);
            schematic.Visible = false;
            schematic.PollHeld(Due());
            schematic.Visible = true;
            schematic.PollHeld(Due());
            Require(page == 2, "a hidden window ends the hold");
            schematic.CloseView();

            // The save list: 40 rows, 29 steps of the bar.
            var save = new AreaSaveListArtView();
            layer.AddChild(save);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var arrow = Blank(11, 15);
            var saveArt = AreaSaveListArtLayout.ArtNumbers.Where(number => number != AreaSaveListArtLayout.FontArt)
                .ToDictionary(number => number, number => new Texture2D[] { number is AreaSaveListArtLayout.UpArrowArt or AreaSaveListArtLayout.DownArrowArt ? arrow : blank });
            save.SetArt(saveArt, font, AreaSaveInfoMessages.Project, AreaSaveDateOrder.DayMonthYear);
            var original = false;
            save.HeldListPressRepeats = () => original;
            var (picked, acted) = (new List<int>(), 0);
            sounds = [];
            save.SoundRequested += sounds.Add;
            save.RowPressed += picked.Add;
            save.ButtonPressed += _ => acted++;
            save.Render(AreaSaveListMode.Load, [.. Enumerable.Range(0, 40).Select(row => "save " + row)], -1, null, false);

            // The scheme list: the installed 59 names, 44 steps.
            var schemes = new AreaCharacterSheetSchemesView();
            layer.AddChild(schemes);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            Give(schemes, "_art", saveArt);
            schemes.HeldListPressRepeats = () => original;
            schemes.Render(new([.. Enumerable.Range(0, 59).Select(number => new AreaSchemeEntry(number, "scheme " + number))], 0, "scheme 0"));
            schemes.ShowPage();
            schemes.SoundRequested += sounds.Add;
            var chosen = new List<int>();
            schemes.SchemeChosen += chosen.Add;

            foreach (var (name, view, poll, bar, top) in new (string, Control, Action<long>, Func<AreaSheetScrollBar>, Func<int>)[]
            {
                ("save list", save, save.PollHeld, () => save._bar!, () => save._top), ("scheme list", schemes, schemes.PollHeld, () => schemes._bar!, () => schemes._scroll),
            })
            {
                sounds.Clear();
                var (down, up, maximum) = (In(bar().DownArrow), In(bar().UpArrow), bar().Maximum);
                Button(view, down, true);
                poll((long)Time.GetTicksMsec());
                Require(top() == 1 && sounds.SequenceEqual([3014]), $"{name}: an arrow steps on the press, with no repeat before 251 ms");
                poll(Due());
                Require(top() == 2 && sounds.SequenceEqual([3014, 3014]), $"{name}: a due repeat steps once more with its sound");
                Move(view, nowhere);
                poll(Due());
                Move(view, up);
                poll(Due());
                Require(top() == 2 && sounds.Count == 2, $"{name}: off the arrow nothing is pressed, the other arrow included");
                Move(view, down);
                poll(Due());
                Button(view, down, false);
                poll(Due());
                Require(top() == 3 && sounds.SequenceEqual([3014, 3014, 3014, 3015]), $"{name}: back over the arrow it goes on, and the release steps no more");
                Button(view, up, true);
                foreach (var _ in Enumerable.Range(0, 5)) poll(Due());
                Button(view, nowhere, false);
                Require(top() == 0 && sounds.Count == 10, $"{name}: at the end a held arrow moves nothing and sounds again; the release off it is silent");
                Button(view, down, true);
                view._Notification(FocusOut);
                poll(Due());
                Button(view, down, false);
                Require(top() == 1, $"{name}: the focus-out ends the hold");
                Button(view, up, true);
                view.Visible = false;
                poll(Due());
                view.Visible = true;
                poll(Due());
                Require(top() == 0, $"{name}: a hidden view ends the hold");
                sounds.Clear();

                // The track. A place the pages pass: below the thumb of 5 and above that of 10.
                int ThumbTop(int value) { var b = bar(); return (int)(b.Unit * value) + b.Y + b.Arrows.TopHeight; }
                Vector2 At(int y) => new(bar().X + bar().Width / 2, y);
                var passed = At((ThumbTop(5) + bar().ThumbLength + ThumbTop(10)) / 2);
                foreach (var mode in new[] { false, true })
                {
                    original = mode;
                    var seen = new List<int>();
                    Button(view, passed, true);
                    seen.Add(top());
                    foreach (var _ in Enumerable.Range(0, 3)) { poll(Due()); seen.Add(top()); }
                    var before = top();
                    Button(view, passed, false);
                    poll(Due());
                    Require(seen.SequenceEqual(mode ? [5, 10, 5, 10] : [5, 10, 10, 10]) && top() == before, $"{name}: a held track with the thumb passing the pointer, Original={mode}: {string.Join(",", seen)}, the release takes nothing");
                    // Back to the top, then a place the thumb reaches: it is grabbed and follows the pointer.
                    Button(view, up, true);
                    foreach (var _ in Enumerable.Range(0, 12)) poll(Due());
                    Button(view, up, false);
                    Require(top() == 0, $"{name}: back at the top");
                    var reached = At(ThumbTop(10) + 4);
                    Button(view, reached, true);
                    poll(Due());
                    Require(top() == 10 && !bar().Dragging, $"{name}: two pages reach the pointer");
                    poll(Due());
                    poll(Due());
                    Require(top() == 10 && bar().Dragging, $"{name}: the next repeat grabs the thumb, a later one does nothing");
                    Move(view, reached + new Vector2(0, 4 * (float)bar().Unit));
                    Require(top() > 10, $"{name}: the grabbed thumb follows the pointer");
                    before = top();
                    Button(view, reached + new Vector2(0, 4 * (float)bar().Unit), false);
                    Require(top() == before && !bar().Dragging, $"{name}: the release ends the drag where it is");
                    Button(view, up, true);
                    foreach (var _ in Enumerable.Range(0, 20)) poll(Due());
                    Button(view, up, false);
                }
                // A held arrow moved to the track: the raw record pages, the arrow gives nothing.
                original = false;
                Button(view, down, true);
                Move(view, At(ThumbTop(maximum - 1)));
                sounds.Clear();
                poll(Due());
                Button(view, nowhere, false);
                Require(sounds.Count == 0 && top() > 0, $"{name}: a held arrow dragged to the track pages in silence");
                Button(view, up, true);
                foreach (var _ in Enumerable.Range(0, maximum)) poll(Due());
                Button(view, up, false);
            }
            // A thumb drag alone ends with the focus, a release that never came and, in the save list, an open question; so does a held arrow.
            Vector2 Thumb(AreaSheetScrollBar bar) => new(bar.X + bar.Width / 2, bar.ThumbTop + 3);
            foreach (var (view, bar) in new (Control, Func<AreaSheetScrollBar>)[] { (save, () => save._bar!), (schemes, () => schemes._bar!) })
            {
                Button(view, Thumb(bar()), true);
                Require(bar().Dragging, "a press on the thumb starts a drag");
                view._Notification(FocusOut);
                Require(!bar().Dragging, "the focus-out ends the thumb drag");
                Button(view, Thumb(bar()), true);
                AreaHeldButton.DownForSelfTest = false;
                try { view._Process(0); } finally { AreaHeldButton.DownForSelfTest = null; }
                Require(!bar().Dragging, "a button that is up ends the thumb drag");
            }
            void ShowSaves(bool blocked) => save.Render(AreaSaveListMode.Load, [.. Enumerable.Range(0, 40).Select(row => "save " + row)], -1, null, blocked);
            Button(save, In(save._bar!.DownArrow), true);
            ShowSaves(blocked: true);
            save.PollHeld(Due());
            ShowSaves(blocked: false);
            save.PollHeld(Due());
            Require(save._top == 1, "an open question ends the hold");
            Button(save, In(save._bar!.UpArrow), true); Button(save, In(save._bar!.UpArrow), false);

            // A thumb drag that strays onto a row or a button: Steamwoven presses nothing, the original presses it at the next repeat.
            var strayRow = new Vector2(AreaCharacterSheetSchemesLayout.Row(4).X + 3, AreaCharacterSheetSchemesLayout.Row(4).Y + 3);
            var (_, strayX, strayY) = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Confirm);
            foreach (var mode in new[] { false, true })
            {
                original = mode;
                acted = 0; chosen.Clear();
                Button(schemes, Thumb(schemes._bar!), true); Move(schemes, strayRow); schemes.PollHeld(Due()); Button(schemes, strayRow, false);
                Button(save, Thumb(save._bar!), true); Move(save, In((strayX, strayY))); save.PollHeld(Due()); Button(save, In((strayX, strayY)), false);
                Require(chosen.Count == (mode ? 1 : 0) && acted == (mode ? 1 : 0), $"a thumb drag strayed onto a row and a button, Original={mode}: {chosen.Count} {acted}");
                foreach (var (view, bar, poll) in new (Control, Func<AreaSheetScrollBar>, Action<long>)[] { (save, () => save._bar!, save.PollHeld), (schemes, () => schemes._bar!, schemes.PollHeld) })
                {
                    Button(view, In(bar().UpArrow), true);
                    foreach (var _ in Enumerable.Range(0, 45)) poll(Due());
                    Button(view, In(bar().UpArrow), false);
                }
            }
            Require(picked.Count == 0, "the bars picked no save row");
            // Load, Delete and Back dragged onto from a save row, an empty place and the track; and from one button to another, which presses nothing in both modes.
            var actions = new List<AreaSaveListArtButton>();
            save.ButtonPressed += actions.Add;
            var buttons = Enum.GetValues<AreaSaveListArtButton>();
            Vector2 Place(AreaSaveListArtButton button) { var (_, x, y) = AreaSaveListArtLayout.Button(button); return In((x, y)); }
            void Drag(Vector2 from, Vector2 to) { Button(save, from, true); Move(save, to); save.PollHeld(Due()); save.PollHeld(Due()); Button(save, to, false); }
            var saveRow = AreaSaveListArtLayout.Row(2);
            foreach (var mode in new[] { false, true })
                foreach (var button in buttons)
                {
                    original = mode;
                    foreach (var from in new[] { new Vector2(saveRow.X + 3, saveRow.Y + 3), new Vector2(400, 5) })
                    {
                        actions.Clear();
                        Drag(from, Place(button));
                        Require(actions.SequenceEqual(mode ? [button] : []), $"a press from {from} dragged onto {button}, Original={mode}: {string.Join(",", actions)}");
                    }
                    foreach (var began in buttons.Where(b => b != button))
                    {
                        actions.Clear();
                        sounds.Clear();
                        Drag(Place(began), Place(button));
                        Require(actions.Count == 0 && sounds.SequenceEqual([3000]), $"a press on {began} dragged onto {button} activates neither, Original={mode}");
                    }
                    actions.Clear();
                    Button(save, Place(button), true); save.PollHeld(Due()); Move(save, nowhere); save.PollHeld(Due()); Move(save, Place(button)); save.PollHeld(Due());
                    Button(save, Place(button), false);
                    Require(actions.SequenceEqual([button]), $"a press on {button} that leaves and comes back acts once on the release, Original={mode}");
                }
            Require(picked.Count == 2 * buttons.Length, "a press on a save row picks it once");
            foreach (var mode in new[] { false, true })
            {
                original = mode;
                actions.Clear();
                var track = new Vector2(save._bar!.X + save._bar.Width / 2, save._bar.Y + save._bar.Height - save._bar.Arrows.BottomHeight - 2);
                var before = save._top;
                Drag(track, Place(AreaSaveListArtButton.Confirm));
                Require(save._top == before + AreaSheetScrollBar.DefaultPage && actions.SequenceEqual(mode ? [AreaSaveListArtButton.Confirm] : []), $"a press on the track dragged onto Load, Original={mode}: top {before} to {save._top}, {string.Join(",", actions)}");
            }
            Button(save, In(save._bar!.UpArrow), true);
            foreach (var _ in Enumerable.Range(0, 45)) save.PollHeld(Due());
            Button(save, In(save._bar!.UpArrow), false);
            picked.Clear();
            (original, acted) = (false, 0);
            chosen.Clear();

            // The save window's own buttons and rows are as before: a row on its press, a button on its release.
            var (rowX, rowY, _, _) = AreaSaveListArtLayout.Row(2);
            Button(save, new Vector2(rowX + 3, rowY + 3), true);
            save.PollHeld(Due());
            Button(save, new Vector2(rowX + 3, rowY + 3), false);
            var (_, confirmX, confirmY) = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Confirm);
            Button(save, In((confirmX, confirmY)), true);
            save.PollHeld(Due());
            Require(picked.SequenceEqual([2]) && acted == 0, "a row is picked once on the press; a button does not act on the press");
            Button(save, In((confirmX, confirmY)), false);
            Require(acted == 1, "a button acts once, on the release");

            // The scheme rows: set on the press, never on the release; the wheel during the hold.
            var (schemeX, schemeY, _, _) = AreaCharacterSheetSchemesLayout.Row(2);
            var rowAt = new Vector2(schemeX + 3, schemeY + 3);
            foreach (var mode in new[] { false, true })
            {
                original = mode;
                chosen.Clear(); sounds.Clear();
                Button(schemes, rowAt, true);
                Require(chosen.SequenceEqual([2]), "a scheme row is set on the press");
                schemes._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = rowAt, GlobalPosition = rowAt });
                schemes.PollHeld(Due());
                Button(schemes, rowAt, false);
                Require(chosen.SequenceEqual(mode ? [2, 5] : [2]) && sounds.Count == 0, $"a held row after a wheel turn, Original={mode}: {string.Join(",", chosen)}; the row is silent and its release sets nothing");
                schemes._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = rowAt, GlobalPosition = rowAt });
            }
            chosen.Clear();
            Button(schemes, rowAt, true);
            Move(schemes, rowAt + new Vector2(0, 2 * AreaCharacterSheetSchemesLayout.Row(1).Y - 2 * AreaCharacterSheetSchemesLayout.Row(0).Y));
            schemes.PollHeld(Due());
            Require(chosen.SequenceEqual([2]), "a held row dragged onto another sets nothing more");
            schemes._Notification(FocusOut);
            schemes.CloseView();
            save.CloseView();

            // The quantity pane: up and down at each press record, the rest on the release.
            var pane = new AreaQuantityPaneView();
            layer.AddChild(pane);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            pane.Bind(new(null, [.. QuantityPaneRules.Buttons.Select(_ => new Texture2D[] { Blank(13, 10) })], null));
            var presses = new List<QuantityPaneAction>();
            var releases = new List<(QuantityPaneAction Action, bool Over)>();
            pane.ButtonPressed += presses.Add;
            pane.ButtonReleased += (action, over) => releases.Add((action, over));
            Control Rect(QuantityPaneAction action) => pane._buttons[(int)action];
            void PaneButton(QuantityPaneAction on, Vector2 at, bool pressed) => Rect(on).EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at });
            void PaneMove(QuantityPaneAction on, Vector2 at) => Rect(on).EmitSignal(Control.SignalName.GuiInput, new InputEventMouseMotion { Position = at });
            var inside = new Vector2(3, 3);
            PaneButton(QuantityPaneAction.Up, inside, true);
            pane.PollHeld((long)Time.GetTicksMsec());
            Require(presses.SequenceEqual([QuantityPaneAction.Up]), "the up button is pressed once before 251 ms");
            pane.PollHeld(Due());
            PaneMove(QuantityPaneAction.Up, inside + Rect(QuantityPaneAction.Down).Position - Rect(QuantityPaneAction.Up).Position);
            pane.PollHeld(Due());
            Require(presses.Count == 2, "dragged onto the down button nothing is pressed");
            PaneMove(QuantityPaneAction.Up, inside);
            pane.PollHeld(Due());
            PaneButton(QuantityPaneAction.Up, inside, false);
            pane.PollHeld(Due());
            Require(presses.SequenceEqual([QuantityPaneAction.Up, QuantityPaneAction.Up, QuantityPaneAction.Up]) && releases.SequenceEqual([(QuantityPaneAction.Up, true)]), "back over it the repeat comes, and the release ends the hold");
            PaneButton(QuantityPaneAction.Down, inside, true);
            pane._Notification(FocusOut);
            pane.PollHeld(Due());
            Require(presses.Count == 4 && releases[^1] == (QuantityPaneAction.Down, false), "the focus-out ends the hold over nothing");
            PaneButton(QuantityPaneAction.Down, inside, true);
            pane.Visible = false;
            pane.Visible = true;
            pane.PollHeld(Due());
            Require(presses.Count == 5, "a hidden pane ends the hold");
        }
        finally { layer.QueueFree(); }
    }
}
