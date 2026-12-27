using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The day of the pictures has a full moon at its midnight (moon art 212); the hours: the middles of day and night and both joins (03:30 and 21:30, when the seam stands under the needle).
    private static readonly (string Name, int Hour, int Minute)[] ClockLookTimes = [("night", 0, 30), ("join-morning", 3, 30), ("morning", 7, 0), ("day", 12, 30), ("evening", 19, 0), ("join-evening", 21, 30)];

    /// <summary>
    /// The pictures of the details of the strips (the variant "strips" with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE, at each size of ARC_STEAMWOVEN_SIZES), in the looks "original" (HD off) and "after" (the kit the run was given): the top strip
    /// whole and its four rivets, the message window with each icon 438 to 444, the magick weapon button 563 in the real strip with a magick weapon in the hero's hand, the clock at <see cref="ClockLookTimes"/> and under each of the eight moons. It draws
    /// only through what the views had before the change, so the same file takes the picture of an older version. (ARC-UI-5885, ARC-UI-6148, ARC-UI-5339)
    /// </summary>
    private async Task CaptureStripPlacesAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && SteamwovenKitStore.Root is not null, "the variant strips needs ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and a kit");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        var session = _areaSession!;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                var tag = $"kit-{size.X}x{size.Y}";
                Task Top(string name, int art, Rect2 units, int margin) => CaptureBigButtonStatesAsync(tag, size, panel, StripTarget(panel, AreaBarStrip.Top, name, art, units, margin), frames, require, ["idle"]);
                await Top("top", AreaGameBarLayout.TopArt, new Rect2(0, 0, AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.TopHeight), 0);
                foreach (var (name, x, y) in new[] { ("rivet-left", 240, 4), ("rivet-shade", 222, 33), ("rivet-right", 557, 4), ("rivet-full", 574, 35) })
                    await Top(name, AreaGameBarLayout.TopArt, new Rect2(x - 5, y - 4, 10, 10), 3);
                await CaptureMessageIconsAsync(tag, size, panel, frames, require);
                await CaptureSheetTabPlacesAsync(tag, size, panel, frames, require);
                await CaptureWieldedWeaponButtonAsync(tag, size, panel, session, frames, require);
                foreach (var (name, hour, minute) in ClockLookTimes)
                {
                    await JumpToAsync(session, hour, minute, AreaClockLayout.FirstMoonArt + 4, frames);
                    await Top("clock-" + name, AreaClockLayout.StripArt, new Rect2(AreaClockLayout.WindowX, AreaClockLayout.WindowY, AreaClockLayout.WindowWidth, AreaClockLayout.WindowHeight), 4);
                }
                if (size == SteamwovenSizes()[0])
                    for (var moon = 0; moon < AreaClockLayout.MoonArtCount; moon++)
                    {
                        await JumpToAsync(session, 0, 30, AreaClockLayout.FirstMoonArt + moon, frames);
                        await Top($"clock-moon{moon + 1}", AreaClockLayout.FirstMoonArt + moon, new Rect2(AreaClockLayout.WindowX, AreaClockLayout.WindowY, AreaClockLayout.WindowWidth, AreaClockLayout.WindowHeight), 4);
                    }
                GD.Print($"ARC-UI-5885 strip-places PASS {tag}");
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    private static BigButtonTarget StripTarget(AreaGameBarPanel panel, AreaBarStrip strip, string name, int art, Rect2 units, int margin) =>
        new("strip", name, art, units, point => panel._strips[strip].GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, () => { }) { Looks = ["original", "after"], Margin = margin };

    // On to the next time of that hour whose night has that moon.
    private static async Task JumpToAsync(GameSessionOwner session, int hour, int minute, int moonArt, Func<int, Task> frames)
    {
        const long day = 86_400_000;
        var (now, wanted) = (session.QueryClockSnapshot().GameTimestampMs, (hour * 60L + minute) * 60_000);
        var at = now + ((wanted - now % day) % day + day) % day;
        while (at == now || AreaClockLayout.MoonArt(at) != moonArt) at += day;
        session.JumpClocks(session.QueryClockSnapshot().Token, at - now);
        await frames(4);
    }

    // The character sheet's three tabs in their rings, each at rest, under the pointer and held down; the whole frame at rest is what tab_render_check.py reads.
    private async Task CaptureSheetTabPlacesAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        OpenSheet(); await frames(5);
        require(SheetOpen && _sheetPanel is not null, $"[{tag}] the sheet opens");
        try
        {
            var sheet = _sheetPanel!._artView!;
            _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes);   // none of the three is the page on show
            await frames(4);
            foreach (var tab in new[] { AreaSheetTab.Skills, AreaSheetTab.Tech, AreaSheetTab.Spells })
            {
                var (art, x, y, _) = AreaCharacterSheetArtLayout.Tab(tab);
                var target = new BigButtonTarget("sheet", "tab" + art, art, new Rect2(x, y, 39, 39), point => sheet.GetGlobalTransformWithCanvas() * point, at => sheet._GuiInput(BigMotion(at)),
                    (at, on) => { sheet._GuiInput(BigClick(at, on)); if (!on) _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes); }, sheet.QueueRedraw) { Looks = ["original", "after"], Margin = 10 };
                await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: tab == AreaSheetTab.Skills);
            }
        }
        finally { EndSheet(); await frames(3); }
    }

    // Each icon of the message window by an entry of its kind; the log is left as it was.
    private async Task CaptureMessageIconsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var log = panel.MessageLog;
        var restore = _messageLog.Keep();
        try
        {
            foreach (var kind in new[] { AreaMessageKind.LevelUp, AreaMessageKind.PoisonAbsorbed, AreaMessageKind.Curse, AreaMessageKind.Blessing, AreaMessageKind.Message, AreaMessageKind.Plain, AreaMessageKind.Hover })
            {
                var icon = AreaMessageLayout.Icon(kind);
                _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
                // A level-up and a poison notice have lines of their own, which AreaMessageEntry.Text refuses.
                _messageLog.Post(new AreaMessageEntry(kind, "Icon " + icon), MessageLogNow);
                log.Render();
                await frames(3);
                require(log.IconForSelfTest() == icon, $"[{tag}] the message window shows icon {icon} (got {log.IconForSelfTest()})");
                var target = new BigButtonTarget("message", "icon" + icon, icon, new Rect2(log._icon.Position, new Vector2(64, 64)), point => log.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, log.Render) { Looks = ["original", "after"], Margin = 6 };
                await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"]);
            }
        }
        finally { restore(); log.Render(); await frames(2); }
    }

    // The game's own weapon bar: the hero wields a weapon with a magick weapon's facts, so the strip shows the button by the original's rule.
    private async Task CaptureWieldedWeaponButtonAsync(string tag, Vector2I size, AreaGameBarPanel panel, GameSessionOwner session, Func<int, Task> frames, Action<bool, string> require)
    {
        var wielded = session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon);
        require(wielded is { Item.Weapon: not null } && _spellRecords is not null, $"[{tag}] the hero wields a weapon and the spells are read");
        var records = _spellRecords!;
        var lent = LentWeaponSpells(wielded!.Entity, value => value is >= 0 and < SpellRecord.Count && records[value] is { } record && !record.Data.IsTechnology && record.Data.ItemTriggers == 0 && record.Data.Enabled && record.Areas.Length > 0);
        require(lent is not null, $"[{tag}] a prototype of a magick weapon: {_lentItemSpellsDetail}");
        _lentItemSpellsForSelfTest = lent; _weaponPaneCache = null;
        try
        {
            await frames(4);
            var view = _weaponBarView;
            require(view is { Visible: true } && view.ButtonArtForSelfTest() is not null, $"[{tag}] the strip shows the magick weapon button while the hero wields the weapon ({_lentItemSpellsDetail})");
            var (hover, held) = (false, false);
            var units = new Rect2(MagickWeaponPaneRules.ButtonX, MagickWeaponPaneRules.ButtonY - AreaGameBarLayout.BottomTop, 35, 36);
            var target = new BigButtonTarget("strip", "wielded", MagickWeaponPaneRules.ButtonArt, units, point => view!.GetGlobalTransformWithCanvas() * point,
                at => { hover = units.HasPoint(at); view!.SetButtonStateForSelfTest(hover, held); }, (at, on) => { held = on && units.HasPoint(at); view!.SetButtonStateForSelfTest(hover, held); }, () => view!.QueueRedraw()) { Looks = ["original", "after"], Margin = 24 };
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require);
        }
        finally { _lentItemSpellsForSelfTest = null; _weaponPaneCache = null; await frames(3); }
    }

    /// <summary>The strips of the menu screens (the new character screen), whole, and their two round buttons in each state, in the looks "original" and "after". (ARC-UI-5880, ARC-UI-6168)</summary>
    private async Task CaptureMenuStripPlacesAsync(Vector2I size, AreaNewCharacterArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        var tag = $"kit-{size.X}x{size.Y}";
        BigButtonTarget Target(string name, int art, Rect2 units, int margin) => new("menu", name, art, units, point => view.GetGlobalTransformWithCanvas() * point,
            at => view._GuiInput(BigMotion(at)), (at, on) => view._GuiInput(BigClick(at, on)), () => { view.Place(); view.QueueRedraw(); }) { Looks = ["original", "after"], Margin = margin };
        await CaptureBigButtonStatesAsync(tag, size, null, Target("top", AreaPremadeBrowserArtLayout.TopStripArt, new Rect2(0, 0, 800, 41), 0), frames, require, ["idle"]);
        foreach (var button in new[] { AreaNewCharacterArtButton.Cancel, AreaNewCharacterArtButton.Accept })
        {
            var (art, x, y) = AreaNewCharacterArtLayout.Button(button);
            await CaptureBigButtonStatesAsync(tag, size, null, Target(button == AreaNewCharacterArtButton.Cancel ? "back" : "next", art, new Rect2(x, y, 61, 61), 8), frames, require);
        }
    }
}
