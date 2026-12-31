using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-1112 native observation (a step of the bar smoke, ARC_AREA_MAP_SMOKE_ONLY=bar): after a new game as the first pre-made hero the Fate Points
    // button opens the window at (0, 41) of the original's screen; a press on a button arms its kind (a point is spent, sound 3000), the next press undoes
    // it (the point back, 3001), a press with no point left pops back, the full heal pops up at once, a kind an event used pops up, Space closes the
    // window and the key F toggles it.
    // With ARC_AREA_BAR_CAPTURE=PREFIX the smoke saves the whole view before the window opens (PREFIX-fate-before.png) and with two kinds armed
    // (PREFIX-fate-after.png): ignored local files, original-derived, for the graphics report; never committed.
    private void CaptureFate(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is not { Length: > 0 } capture) return;
        var path = System.IO.Path.GetFullPath(capture) + $"-fate-{name}.png";
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var image = GetViewport().GetTexture().GetImage();
        if (image is null || image.SavePng(path) != Error.Ok) throw new InvalidOperationException("ARC-UI-1112 fate capture not saved: " + path);
        GD.Print($"ARC-UI-1112 fate capture {name} {image.GetWidth()}x{image.GetHeight()}");
    }

    private async Task RunAreaFateSmokeAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<Vector2> move, Func<Vector2, Task> tap,
        Action<Key> key, Func<AreaBarButton, Task> click)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-1112 fate smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-1112 fate smoke: " + why); } }
        var session = _areaSession ?? throw new InvalidOperationException("ARC-UI-1112 fate smoke: no session");
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        Require(!FateOpen, "the window starts closed");
        // Assumptions: the world has the focus (the bar smoke simulates it) and the hero starts with no fate points beyond the three granted here.
        for (var i = 0; i < 3; i++) Require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, "a point was granted");
        int Points() => session.QueryHeroFate()?.Points ?? -1;
        var start = Points();
        Require(start >= 3, "the hero has points: " + start);

        move(Vector2.Zero);
        await frames(2);
        CaptureFate("before");
        await click(AreaBarButton.FatePoints);
        await frames(2);
        Require(FateOpen && FateViewForSelfTest is { ArtSet: true }, "the Fate Points button opened the window: " + _gameBarNotice);
        var view = FateViewForSelfTest!;
        var rect = view.WindowRectForSelfTest();
        Require(Math.Abs(rect.Position.X - AreaGameBarPanel.ScreenLeft(GetViewport().GetVisibleRect().Size, panel.Factor)) < 1
            && Math.Abs(rect.Position.Y - AreaFateLayout.ScreenY * panel.Factor) < 1 && rect.Size.X > 0 && rect.Size.Y > 0, "the window stands at (0, 41) of the screen: " + rect);
        Require(Enumerable.Range(0, AreaFateLayout.Kinds).All(kind => view.FrameForSelfTest(kind) == 0 && !view.DownForSelfTest(kind)), "every button starts idle");
        // ARC-UI-1200: the opt-in window-art part (ARC_AREA_WINDOW_ART): the window art and the button art (every frame) draw as the mode under test says, at the window's own device scale.
        if (WindowArtSmokeRequested)
        {
            var found = view.TexturesForSelfTest([AreaFateLayout.BackgroundArt, AreaFateLayout.ButtonArt]);
            await WindowArtSmokeAsync("fate", () => found.Select(pair => pair.Texture).ToArray(), found.Select(pair => pair.Art).ToArray(), () => view.ArtSet); // the bars' whole factor steps to 2 only from 1200 high
            await frames(3);
        }
        var sounds = () => _gameBarSoundsForSelfTest.Count(sound => sound.Id == AreaGameBarLayout.PressSound && sound.Started);
        var releases = () => _gameBarSoundsForSelfTest.Count(sound => sound.Id == AreaGameBarLayout.ReleaseSound && sound.Started);

        async Task Press(int kind)
        {
            var at = view.ButtonCentreForSelfTest(kind);
            await FreeVoicesAsync(4);
            move(at); await tap(at);
        }

        var hover = view.ButtonCentreForSelfTest((int)FateKind.CriticalHit);
        move(hover);
        Require(view.HoveredForSelfTest() == (int)FateKind.CriticalHit, "the pointer over a button lights it");
        var logBefore = FateLogForSelfTest.Count;
        var pressBefore = sounds();

        await Press((int)FateKind.CriticalHit);
        Require(session.HeroFateArmed(FateKind.CriticalHit) && Points() == start - 1 && view.DownForSelfTest((int)FateKind.CriticalHit), "a press armed critical hit and spent a point");
        Require(FateLogForSelfTest.Count == logBefore + 1 && FateLogForSelfTest[^1] == ((int)FateKind.CriticalHit, true, GameSessionDisposition.Changed, GameSessionFailure.None),
            "the press ran one arm: " + string.Join(";", FateLogForSelfTest.Skip(logBefore)));
        Require(sounds() == pressBefore + 1, "turning a button on played 3000");
        Require(view.FrameForSelfTest((int)FateKind.CriticalHit) != 0, "an armed button shows another frame than idle");

        await Press((int)FateKind.Gambling);
        Require(session.HeroFateArmed(FateKind.Gambling) && Points() == start - 2, "a second kind armed");
        move(view.ButtonCentreForSelfTest((int)FateKind.CriticalMiss));
        await frames(2);
        CaptureFate("after");

        var releaseBefore = releases();
        await Press((int)FateKind.FullHeal);
        Require(Points() == start - 3 && !view.DownForSelfTest((int)FateKind.FullHeal) && !session.HeroFateArmed(FateKind.FullHeal), "the full heal was used at once and its button popped up");

        // Spend what is left, then a press with no point refuses and pops back.
        // frames: counts attempts: one press per fate kind, each press its own input
        for (var kind = (int)FateKind.Heal; kind < AreaFateLayout.Kinds && Points() > 0; kind++) await Press(kind);
        Require(Points() == 0, "the points ran out");
        var refusedBefore = FateLogForSelfTest.Count;
        await Press((int)FateKind.ForceGoodReaction);
        var refused = FateLogForSelfTest[^1];
        Require(FateLogForSelfTest.Count == refusedBefore + 1 && refused.Arm && refused.Disposition == GameSessionDisposition.Rejected && refused.Failure == GameSessionFailure.FateRefused,
            "a press with no point left was refused: " + refused);
        Require(!view.DownForSelfTest((int)FateKind.ForceGoodReaction) && !session.HeroFateArmed(FateKind.ForceGoodReaction) && Points() == 0, "the refused button popped back and nothing was spent");

        await Press((int)FateKind.CriticalHit);
        Require(!session.HeroFateArmed(FateKind.CriticalHit) && Points() == 1 && !view.DownForSelfTest((int)FateKind.CriticalHit), "a second press undid critical hit and gave its point back");
        Require(FateLogForSelfTest[^1] == ((int)FateKind.CriticalHit, false, GameSessionDisposition.Changed, GameSessionFailure.None), "the press ran one undo");
        Require(releases() > releaseBefore, "turning a button off played 3001");

        // An event that uses an armed kind pops its button.
        Require(session.HeroFateArmed(FateKind.Gambling), "gambling is still armed");
        Require(session.UseHeroFate(session.Version, FateKind.Gambling).Disposition == GameSessionDisposition.Changed, "an event used gambling");
        await frames(2);
        Require(!view.DownForSelfTest((int)FateKind.Gambling) && Points() == 1, "the used kind's button popped up, no point back");

        // One point is left: arm the heal fate, close with Space and open with F: the kind armed at opening shows down.
        await Press((int)FateKind.Heal);
        Require(session.HeroFateArmed(FateKind.Heal) && Points() == 0 && view.DownForSelfTest((int)FateKind.Heal), "the last point armed the heal fate");
        key(Godot.Key.Space);
        await frames(1);
        Require(!FateOpen, "Space closed the window");

        key(Godot.Key.F);
        await frames(1);
        Require(FateOpen && view.DownForSelfTest((int)FateKind.Heal) && session.HeroFateArmed(FateKind.Heal), "the key F opened the window with the armed kind down: " + _gameBarNotice);
        key(Godot.Key.F);
        await frames(1);
        Require(!FateOpen, "the key F closed it");

        await click(AreaBarButton.FatePoints);
        await frames(1);
        Require(FateOpen, "the button opened it again");
        await click(AreaBarButton.FatePoints);
        await frames(1);
        Require(!FateOpen, "a second press closed it");
        await RunFateStaysOpenSmokeAsync(frames, click, Require);
        move(Vector2.Zero);
        GD.Print($"ARC-UI-1112 native-smoke fate PASS points={start}->{Points()} arms={FateLogForSelfTest.Count(entry => entry.Arm)} undos={FateLogForSelfTest.Count(entry => !entry.Arm)}");
    }

    /// <summary>Stage "talk-teleport" (ledger FW5): the open window with an armed kind stays over a change to another map, on the new map with the same kind down, and still answers.</summary>
    private async Task<object> RunFateOverMapChangeAsync(Func<Task<object>> change, Action<bool, string> require)
    {
        for (long until = 0; AdoptFateContent() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var session = _areaSession!;
        require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, "a fate point was granted");
        var kind = Enum.GetValues<FateKind>().First(k => k != FateKind.FullHeal && !session.HeroFateArmed(k));
        require(session.ArmHeroFate(session.Version, kind).Disposition == GameSessionDisposition.Changed, "a fate kind was armed: " + kind);
        ToggleFate("smoke");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(FateOpen && FateViewForSelfTest!.DownForSelfTest((int)kind), "the Fate window opened with the armed kind down: " + _gameBarNotice);
        await CaptureAsync("map-change-before");
        var changed = await change();
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await CaptureAsync("map-change-after");
        require(FateOpen, "the Fate window stays open over the change to another map");
        require(ReferenceEquals(_areaSession, session) && session.HeroFateArmed(kind) && FateViewForSelfTest!.DownForSelfTest((int)kind), "the window on the new map shows the armed kind: " + kind);
        ToggleFate("smoke");
        require(!FateOpen, "the window closes on the new map as before");
        require(session.UndoHeroFate(session.Version, kind).Disposition == GameSessionDisposition.Changed, "the armed kind was undone");
        return changed;

        // The pictures show the window without the diagnostic palette over it.
        async Task CaptureAsync(string name)
        {
            var shown = _hud is { Visible: true };
            if (shown) _hud!.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            CaptureFate(name);
            if (shown) _hud!.Visible = true;
        }
    }

    // ARC-UI-5101 (ledger FW5): the window stays across the other windows, the Esc menu and the stacking, and closes on the Options window, the Load and Save screens.
    private async Task RunFateStaysOpenSmokeAsync(Func<int, Task> frames, Func<AreaBarButton, Task> click, Action<bool, string> require)
    {
        await click(AreaBarButton.FatePoints);
        await frames(2);
        require(FateOpen, "5101: the button opened the window");
        // Another interface window opens: the Fate window stays, under it (the window opened last is on top).
        OpenInventory();
        await frames(3);
        require(InventoryOpen && FateOpen, "5101: the inventory opened and the Fate window stayed");
        require(!_fateOnTop && FateViewForSelfTest!.GetParent<CanvasLayer>().Layer == 3, "5101: the window opened after the Fate window covers it");
        CaptureFate("stays-over-inventory-fate-below");
        _fateOnTop = true; ApplyFateStacking(); await frames(2); // alternative A, for the owner composite only
        CaptureFate("stays-over-inventory-fate-above");
        _fateOnTop = false; ApplyFateStacking(); await frames(1); // back to the window's own state: the next check is the real return to the top
        EndInventory();
        await frames(3);
        require(FateOpen && _fateOnTop && FateViewForSelfTest!.GetParent<CanvasLayer>().Layer == 4, "5101: closing the inventory left the Fate window on top again");
        OpenSheet();
        await frames(3);
        require(SheetOpen && FateOpen, "5101: the sheet opened and the Fate window stayed");
        EndSheet();
        await frames(2);
        // The Esc menu does not close it.
        OpenInPlayMenuOverWindows(optionsWindow: false);
        await frames(3);
        require(MainMenuOpen && FateOpen, "5101: the Esc menu opened and the Fate window stayed");
        require(!_fateOnTop, "5101: the Esc menu opened after the Fate window covers it");
        // ARC-UI-5327 (AC1, AC2): with the diagnostic palette up and the Esc menu open the lens capture holds the world only (a headless run cannot read the frame). A marker colour is put over the
        // viewport on the palette layer and one on the Esc menu's layer: no marker pixel may be in the picture, and both layers are back after the capture.
        if (DisplayServer.GetName() != "headless")
        {
            var paletteWas = _hud!.PanelShown; _hud.ShowPanel("5327 lens capture");
            var marker = new Color(1, 0, 1);
            var hudMark = new ColorRect { Color = marker, Position = Vector2.Zero, Size = GetViewport().GetVisibleRect().Size, MouseFilter = Control.MouseFilterEnum.Ignore };
            _hud.AddChild(hudMark);
            // A second marker on the Esc menu's own layer, over its content: the menu covers the palette layer's marker.
            var menuMark = new ColorRect { Color = marker, Position = Vector2.Zero, Size = hudMark.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
            _mainMenuPanel!.AddChild(menuMark);
            await frames(2);
            var shownInProbe = true;
            CaptureHidingProbe = () => shownInProbe = _hud.Visible || _mainMenuPanel!.Visible;
            var lensTexture = CaptureSaveLens();
            CaptureHidingProbe = null;
            var lensImage = lensTexture?.GetImage();
            var markerPixels = 0;
            if (lensImage is not null)
                for (var py = 0; py < lensImage.GetHeight(); py++)
                    for (var px = 0; px < lensImage.GetWidth(); px++)
                    {
                        var c = lensImage.GetPixel(px, py);
                        if (c.A > .5f && c.R > .9f && c.G < .1f && c.B > .9f) markerPixels++;
                    }
            hudMark.QueueFree(); menuMark.QueueFree();
            require(lensImage is not null && !shownInProbe && markerPixels == 0, $"ARC-UI-5327: the lens picture holds no palette or menu pixel (picture={lensImage is not null} stillShown={shownInProbe} markerPixels={markerPixels})");
            require(_hud.Visible && _mainMenuPanel!.Visible, "ARC-UI-5327: the palette layer and the Esc menu are back after the capture");
            if (!paletteWas) _hud.TogglePanel();
        }
        EndMainMenu("fate smoke");
        await frames(3);
        require(FateOpen && _fateOnTop, "5101: closing the Esc menu left the Fate window on top again");
        // The Options window closes it.
        OpenInPlayMenuOverWindows(optionsWindow: true);
        await frames(3);
        require(MainMenuOpen && !FateOpen, "5101: the Options window closed the Fate window");
        EndMainMenu("fate smoke");
        await frames(3);
        // The Load and the Save screens close it.
        foreach (var mode in new[] { AreaSaveListMode.Load, AreaSaveListMode.Save })
        {
            await click(AreaBarButton.FatePoints);
            await frames(2);
            require(FateOpen, "5101: reopened for " + mode);
            OpenSaveList(mode);
            await frames(3);
            require(SaveListOpen && !FateOpen, "5101: the " + mode + " screen closed the Fate window");
            // ARC-UI-3510 (AC1, AC3, MW34): from play both windows show the world around the hero in the lens (a headless run cannot read the frame).
            var lens = _saveListPanel!._art.LensForSelfTest();
            require(!lens.Black && (lens.World || DisplayServer.GetName() == "headless"), "ARC-UI-3510: the " + mode + " window's lens shows the world from play: " + lens);
            // ARC_SAVE_LENS_CAPTURE=PREFIX saves the window as it is and without the lens picture (the owner composite's before and after).
            if (System.Environment.GetEnvironmentVariable("ARC_SAVE_LENS_CAPTURE") is { Length: > 0 } prefix && DisplayServer.GetName() != "headless")
            {
                var art = _saveListPanel._art;
                var view = art.LensView;
                await frames(3);
                GetViewport().GetTexture().GetImage().SavePng($"{prefix}-{mode}-after.png");
                art.LensView = null; await frames(3);
                GetViewport().GetTexture().GetImage().SavePng($"{prefix}-{mode}-before.png");
                art.LensView = view; await frames(2);
            }
            EndSaveList(finished: true);
            await frames(3);
        }
    }
}
