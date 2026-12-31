using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-3364: up to <paramref name="count"/> free living speakers of the shown map join the hero; the caller sends them away with <see cref="LeaveSheetCycleParty"/>.</summary>
    private List<string> JoinSheetCycleParty(GameSessionOwner session, int count, Action<bool, string> require)
    {
        var joined = new List<string>();
        foreach (var template in _companionTemplates.Where(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free).ToArray())
        {
            if (joined.Count == count) break;
            if (session.ForceJoinParty(session.Version, template.Entity).Disposition == GameSessionDisposition.Rejected) continue;
            BindAreaCompanions();
            OpenFollowerSheet(template.Entity);
            if (SheetOpen && _sheetNpc?.Entity == template.Entity) { EndSheet(); joined.Add(template.Entity); continue; }
            require(session.LeaveParty(session.Version, template.Entity, new PartyLeave(Force: true)).Disposition != GameSessionDisposition.Rejected, "a speaker without a sheet leaves again");
        }
        BindAreaCompanions();
        return joined;
    }

    private void LeaveSheetCycleParty(GameSessionOwner session, IEnumerable<string> joined)
    {
        if (SheetOpen) EndSheet();
        foreach (var entity in joined) session.LeaveParty(session.Version, entity, new PartyLeave(Force: true));
        BindAreaCompanions();
        PublishWorldSelection();
    }

    /// <summary>
    /// ARC-UI-3364 (ledger CHW28) native observation, the stage "sheet-cycle" (only when named): the follower arrows of the NPC sheet with one, two and three speakers in the party: shown by the original's rule, a release
    /// opens the sheet of the previous or next follower of the party's order, wrapping, on the skills page, without a sound; none on the hero's, a stranger's or a waiting follower's sheet.
    /// </summary>
    private async Task RunAreaSheetCycleSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-3364 sheet-cycle smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SHEET_CYCLE_SMOKE_FAILED");
        }
        Require(_areaSession is not null && _conversationHost is { PartyWired: true }, "the stage needs --hero, an area session and the session party");
        var session = _areaSession!;
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        var sounds = 0;
        void Heard(int _) => sounds++;
        var joined = new List<string>();
        AreaCharacterSheetArtView? art = null;
        try
        {
            // The descriptions load beside the map; a sheet opened before they are there has no name to check.
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) await Frames(1);
            joined = JoinSheetCycleParty(session, 4, Require);
            Require(joined.Count >= 3, $"three speakers of the shown map with a sheet joined (got {joined.Count} of {_companionTemplates.Count} templates)");
            // A fourth one, or the third again, is the stranger.
            var stranger = joined[^1];
            var strangerSpeaker = SheetFollower(stranger)!;
            Require(session.LeaveParty(session.Version, stranger, new PartyLeave(Force: true)).Disposition != GameSessionDisposition.Rejected, "the last speaker left");
            joined.Remove(stranger);
            BindAreaCompanions();
            var order = session.QueryParty().Followers.Select(follower => follower.Entity).ToArray();
            Require(order.SequenceEqual(joined), "the party's order is the order of joining");

            // The gold line is the NPC's own description (field 0x17), met or not (0x55A240).
            var renamed = new HashSet<string>();
            void RequireOwnName(string entity, AreaSpeaker speaker)
            {
                var catalog = _hoverNames?.Catalog;
                Require(catalog is not null, "the description catalogue is loaded");
                string? Description(int slot) => speaker.Row.EffectiveFields.SingleOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number is { } number
                    && catalog!.Find((int)number) is { Message: { } message } ? MesText.Decode(message, AreaHoverIndex.TextProfile).Text : null;
                var (own, unknown) = (Description(ObjectDisplayName.DescriptionSlot), Description(ObjectDisplayName.CritterUnknownDescriptionSlot));
                Require(own is { Length: > 0 } && _sheetNpc!.View.Name == own, $"the sheet of {entity} prints its own name: {_sheetNpc!.View.Name}");
                if (own != unknown) renamed.Add(entity);
            }

            async Task<bool> OpenAsync(string entity)
            {
                if (SheetOpen) EndSheet();
                OpenFollowerSheet(entity);
                await Frames(2);
                Require(SheetOpen && _sheetNpc?.Entity == entity && _sheetPanel!.ArtMode, "the follower's sheet opened in the original's look");
                RequireOwnName(entity, SheetFollower(entity)!);
                if (art is null) { art = _sheetPanel!._artView!; art.SoundRequested += Heard; }
                return art.CycleShown;
            }
            // The shown sheet and the doll read the same worn items: 0x43D6D0 in its display form.
            bool ReadsAsTheDoll(SessionDollRatings? doll) => doll?.Detail is { } rated
                && art!.ViewForSelfTest()!.Resistances.Select(line => line.Value).SequenceEqual([rated.Normal, rated.Magic, rated.Fire, rated.Poison, rated.Electrical]);
            Vector2 At(bool next) { var (_, x, y) = AreaCharacterSheetArtLayout.Cycle(next); return art!.PointForSelfTest(x + 6, y + 9.5); }
            // ARC-DEV-3746: no frame between the press and the release, so no press is held in the GUI across a frame.
            async Task ClickAsync(Vector2 press, Vector2 release)
            {
                foreach (var (at, pressed) in new[] { (press, true), (release, false) })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, true);
                await Frames(2);
            }

            // 1. Every follower's sheet has the arrows, and both directions walk the party's order and wrap.
            Require(order.Any(entity => _combatHost!.Worn(session, entity)!.Any(item => item.Fields.Armor is { } armor && armor.ResistanceAdjustment.Any(value => value != 0))), "a follower wears armour with a resistance");
            foreach (var entity in order)
            {
                await OpenAsync(entity);
                Require(ReadsAsTheDoll(_combatHost!.DollRatings(session, entity)), $"the resistances of {entity}'s sheet are its doll's: {string.Join(' ', art!.ViewForSelfTest()!.Resistances)}");
            }
            Require(await OpenAsync(order[0]), "a follower with another one has the arrows");
            var visited = 0;
            foreach (var next in new[] { true, false })
                for (var step = 0; step < order.Length + 1; step++)
                {
                    var from = _sheetNpc!.Entity;
                    var expected = order[(Array.IndexOf(order, from) + (next ? 1 : order.Length - 1)) % order.Length];
                    _sheetPanel!.SelectTabForSelfTest(AreaSheetTab.Spells);
                    await Frames(1);
                    var before = sounds;
                    await ClickAsync(At(next), At(next));
                    Require(SheetOpen && _sheetNpc?.Entity == expected && art!.ReadOnly && art.CycleShown, $"the {(next ? "right" : "left")} arrow of {from} opens the sheet of {expected} (got {_sheetNpc?.Entity ?? "none"})");
                    RequireOwnName(expected, SheetFollower(expected)!);
                    Require(art!.Tab == AreaSheetTab.Skills, "the switched sheet opens on the skills page: " + art.Tab);
                    Require(sounds == before, "the arrows are silent");
                    Require(art!.PointerArtsForSelfTest() == (null, null), "the new sheet's arrow is idle until the pointer moves");
                    visited++;
                }
            // A press dragged off, and a release that saw no press, switch nothing.
            var stays = _sheetNpc!.Entity;
            await ClickAsync(At(true), art!.PointForSelfTest(300, 200));
            Require(_sheetNpc?.Entity == stays, "a release beside the arrow switches nothing");
            foreach (var next in new[] { false, true })
            {
                var (number, _, _) = AreaCharacterSheetArtLayout.Cycle(next);
                GetViewport().PushInput(new InputEventMouseMotion { Position = At(next), GlobalPosition = At(next) }, true);
                Require(art!.PointerArtsForSelfTest().Hovered == number && art!.RegionForSelfTest is null, $"the pointer lights art {number} and writes no text");
            }

            await PadSheetCycleAsync(order, Require);

            // The open interrupts the shown follower (0x5597C0): one ordered to a tile stops, from the menu and from an arrow.
            void Send(string entity)
            {
                var companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
                var (follow, at) = (companion.Follow, companion.Grid.State);
                var given = Enumerable.Range(3, 6).SelectMany(d => new CellCoord[] { new(at.CommittedCell.X + d, at.CommittedCell.Y), new(at.CommittedCell.X - d, at.CommittedCell.Y) }).Any(cell => follow.WalkTo(cell, at.Time));
                Require(given && follow is { Ordered: true, Route.Status: RouteFollowStatus.Following }, $"{entity} is on its way: {follow.Route.Status}");
            }
            bool Ordered(string entity) => _areaCompanions!.Companions.Single(c => c.Entity == entity).Follow.Ordered;
            var aiBefore = _aiForSmoke;
            try
            {
                // Without an AI host the open ends the companion's walk itself; with one, as in play, the host does.
                foreach (var ai in new[] { false, true })
                {
                    _aiForSmoke = ai;
                    if (SheetOpen) EndSheet();
                    Require(AreaAiHostNow() is not null == ai, $"the AI host is {(ai ? "there" : "off")}");
                    Send(order[0]); Send(order[1]);
                    OpenFollowerSheet(order[0]);
                    Require(SheetOpen && !Ordered(order[0]), $"the follower whose sheet opened stops, AI host {ai}");
                    Require(Ordered(order[1]), $"the other one walks on, AI host {ai}");
                    Send(order[1]);
                    await ClickAsync(At(true), At(true));
                    Require(_sheetNpc?.Entity == order[1] && !Ordered(order[1]), $"the follower the arrow leads to stops, AI host {ai}");
                }
            }
            finally { _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; } }

            // 2. A waiting follower is outside the array: no arrows on its sheet, and the others do not come to it.
            Require(session.WaitParty(session.Version, order[1]).Disposition == GameSessionDisposition.Changed, "the second follower waits");
            BindAreaCompanions();
            if (order.Length > 2)
            {
                Require(await OpenAsync(order[0]), "two followers are left in the array");
                await ClickAsync(At(true), At(true));
                Require(_sheetNpc?.Entity == order[2], "the waiting follower is passed by: " + _sheetNpc?.Entity);
            }
            if (SheetFollower(order[1]) is not null) Require(!await OpenAsync(order[1]), "a waiting follower's sheet has no arrows");

            // 3. One follower in the array: no arrows, and a click there does nothing.
            foreach (var entity in order.Skip(2)) Require(session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition != GameSessionDisposition.Rejected, "a follower left");
            BindAreaCompanions();
            Require(!await OpenAsync(order[0]), "a lone follower's sheet has no arrows");
            await ClickAsync(At(true), At(true));
            Require(SheetOpen && _sheetNpc?.Entity == order[0], "a click where the arrow would be does nothing");

            // 4. A stranger's sheet and the hero's have none.
            EndSheet();
            OpenNpcSheet(() => BuildNpcSheet(strangerSpeaker.Row, stranger), stranger);
            Require(SheetOpen && _sheetNpc?.Entity == stranger && !art!.CycleShown, "a stranger's sheet has no arrows");
            RequireOwnName(stranger, strangerSpeaker);
            EndSheet();
            OpenSheet();
            Require(SheetOpen && _sheetNpc is null && !art!.CycleShown && !art.ReadOnly, "the hero's sheet has no arrows");
            await Frames(1);
            Require(ReadsAsTheDoll(_combatHost!.HeroDollRatings(session)), "the resistances of the hero's sheet are its doll's");
            EndSheet();
            Require(renamed.Count > 0, "a speaker whose own name differs from its unknown description was shown");
            GD.Print("ARC-UI-3364 native-smoke sheet-cycle PASS " + System.Text.Json.JsonSerializer.Serialize(new { Followers = order.Length, Switches = visited, OwnNameDiffers = renamed.Count }));
        }
        finally
        {
            if (art is not null) art.SoundRequested -= Heard;
            LeaveSheetCycleParty(session, joined);
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }

    /// <summary>ARC-UI-3364: the variant "sheetcycle" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): both arrows of a follower's sheet at each size of ARC_STEAMWOVEN_SIZES, in the three looks and states of
    /// <see cref="CaptureBigButtonStatesAsync"/> ("now": the sheet without arrows) and the whole window, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE.
    /// ARC-UI-5500: then the eight plain domes of its skills page (<c>sheetdome-row0-minus</c> and so on).</summary>
    private async Task CaptureSheetCycleLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant sheetcycle needs ARC_STEAMWOVEN_BIGBUTTONS=1 and a session");
        var session = _areaSession!;
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        var joined = new List<string>();
        try
        {
            joined = JoinSheetCycleParty(session, 2, require);
            // The start map has one speaker with a sheet: the pictures then show the arrows as a second follower would (the show rule is the stage "sheet-cycle"'s).
            require(joined.Count > 0, "a speaker with a sheet joined");
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                OpenFollowerSheet(joined[0]);
                await frames(4);
                require(SheetOpen && _sheetPanel!.CycleShown == (joined.Count > 1), "the follower's sheet opened");
                var view = _sheetPanel!._artView!;
                foreach (var next in new[] { false, true })
                {
                    var (art, x, y) = AreaCharacterSheetArtLayout.Cycle(next);
                    // The capture gives the pointer in the window's units.
                    var target = new BigButtonTarget("sheetcycle", next ? "right" : "left", art, new Rect2(x, y, 12, 19), point => view.GetGlobalTransformWithCanvas() * point,
                        at => view._GuiInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }),
                        (at, pressed) =>
                        {
                            view._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
                            if (pressed && view.CycleShown) require(view.PointerArtsForSelfTest() == (art, art), $"the press holds art {art}: {view.PointerArtsForSelfTest()}");
                        },
                        () => { view.CycleShown = !AreaKitFlatFaces.SuppressedForSelfTest.Contains(art); view.Place(); view.QueueRedraw(); });
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, target, frames, require, whole: !next);
                    view.CycleShown = true;
                }
                // ARC-UI-5500: the plain domes in the places of the absent + and − ("now": the black sockets of the kit's page sheet), every row at rest; the whole window in the first one's look.
                view.CycleShown = joined.Count > 1; view.Place(); view.QueueRedraw();
                foreach (var row in Enumerable.Range(0, AreaCharacterSheetPagesLayout.GroupRows))
                    foreach (var plus in new[] { false, true })
                    {
                        var (x, y) = plus ? AreaCharacterSheetPagesLayout.SkillPlus(row) : AreaCharacterSheetPagesLayout.SkillMinus(row);
                        var pages = view.Pages;
                        var target = new BigButtonTarget("sheetdome", $"row{row}-{(plus ? "plus" : "minus")}", AreaCharacterSheetPagesLayout.SkillsBackgroundArt, new Rect2(x, y, 29, 30), point => pages.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, pages.QueueRedraw);
                        await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, target, frames, require, ["idle"], whole: row == 0 && !plus);
                        require(pages._round._shown.Count(art => art == AreaCharacterSheetPagesLayout.SkillsBackgroundArt) == 8, "the read-only skills page has its eight plain domes");
                    }
                EndSheet();
                await frames(2);
            }
        }
        finally
        {
            LeaveSheetCycleParty(session, joined);
            if (_hud is not null) _hud.Visible = hudWasShown;
        }
    }
}
