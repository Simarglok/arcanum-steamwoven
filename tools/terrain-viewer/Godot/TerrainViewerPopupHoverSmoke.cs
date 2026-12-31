using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-3912, a part of the bar toggle smoke (the bar hidden by F10): hovering an object (item, container, portal or scenery)
    /// and a critter draws its window in the compact popup with no floating tooltip; the pointer on the popup changes nothing; it goes 3 s
    /// after the draw with the pointer still on the object and at once when the pointer leaves onto nothing; F10 with the pointer on the popup leaves no object window in the bar. The camera is restored.
    /// <paramref name="capture"/> prefixes the readbacks. No game text is printed.</summary>
    private async Task RunAreaPopupHoverSmokeAsync(Func<int, Task> frames, Func<Key, Task> toggle, string capture)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-3912 popup hover smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-3912 popup hover smoke: " + why); } }
        Require(_interfaceWindows.Bar.Hidden && _canvas is not null && _readyArea is not null, "a hidden bar over an area");
        var canvas = _canvas!;
        var kept = _messageLog.Keep();
        var shift = _messageClockShiftForSelfTest;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var view = _camera!.State;
        bool Up() => _messagePopupView is { Visible: true } && _messagePopup.Up;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await frames(1); AdoptHoverNames(); }
            var index = HoverIndex()!;
            Rect2 PopupRect()
            {
                var (origin, factor) = OriginalScreenForSmoke();
                var (x, y, width, height) = AreaMessagePopup.Window;
                return new(origin + new Vector2(x, y) * factor, new Vector2(width, height) * factor);
            }
            bool Free(Vector2 p) => !PopupRect().HasPoint(p) && !(_hud?.Rect.HasPoint(p) ?? false) && GetViewport().GetVisibleRect().HasPoint(p);
            async Task<List<Vector2>> PickPoints(AreaDrawCommand body)
            {
                PublishWorldSelection();
                _camera!.ResetWorld(new Vec2(body.Destination.X + body.Destination.Width / 2d, body.Destination.Y + body.Destination.Height / 2d), WorldViewport, 1);
                await frames(1);
                var found = new List<Vector2>();
                if (canvas.AreaBodyRect(body.Identity!.Value) is not { } rect) return found;
                var screenRect = (AreaDrawItem.RasterTransform(GetViewport()) * rect).Grow(2).Intersection(GetViewport().GetVisibleRect());
                for (var y = (int)screenRect.Position.Y; y < (int)screenRect.End.Y && found.Count < 100; y += 2)
                for (var x = (int)screenRect.Position.X; x < (int)screenRect.End.X && found.Count < 100; x += 2)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    if (Free(p) && AreaObjectAtScreen(p) == body.Identity) found.Add(p);
                }
                return found;
            }
            // A body whose examine script would answer skip default is never described: it is left (asked without running it).
            bool Described(AreaDrawCommand c) => _readyArea is { } ready && _areaSession is { } session
                && (UseScriptHost(ready.Snapshot)?.ProbeExamine(index.Row(c.Identity!.Value), session.Rules.Scripts) is not { } probe || probe.Choose(false) == AreaExamineChoice.Hover && !probe.Skips);
            async Task<(AreaObjectKey Key, Vector2 At, Vector2 Nothing)?> Find(Func<AreaHoverWindowKind, bool> wanted)
            {
                foreach (var candidate in index.Bodies.Where(c => c.Identity is { } id && wanted(AreaHoverWindow.Kind(index.Row(id).Type)) && !string.IsNullOrEmpty(index.Name(id))
                    && !AreaTakenByPc(c) && !canvas.AreaHiddenOf(c))
                    // A living critter first: its window has the bars.
                    .OrderBy(c => HoverLife(c.Identity!.Value) is { Life.Health: > 0 } ? 0 : 1).Where(Described).Take(6))
                {
                    HoverAtForSelfTest(null);
                    var points = await PickPoints(candidate);
                    if (points.Count == 0) continue;
                    var size = GetViewport().GetVisibleRect().Size;
                    for (var y = 60f; y < size.Y - 20; y += 24)
                    for (var x = 20f; x < size.X - 20; x += 24)
                        if (new Vector2(x, y) is var empty && Free(empty) && AreaObjectAtScreen(empty) is null) return (candidate.Identity!.Value, points[points.Count / 2], empty);
                }
                return null;
            }

            var seen = new List<string>();
            foreach (var (label, wanted) in new (string, Func<AreaHoverWindowKind, bool>)[]
            {
                ("object", kind => kind is AreaHoverWindowKind.Item or AreaHoverWindowKind.Container or AreaHoverWindowKind.Portal or AreaHoverWindowKind.Scenery),
                ("critter", kind => kind == AreaHoverWindowKind.Critter),
            })
            {
                ClearLevelMessages();
                if (await Find(wanted) is not var (key, at, nothing)) { seen.Add(label + "=none"); continue; }
                HoverAtForSelfTest(nothing);
                Require(!Up(), $"{label}: no popup over nothing");
                HoverAtForSelfTest(at);
                await frames(2);
                var window = _messagePopup.Entry;
                var drawn = _messagePopupView?._message;
                Require(HoverKeyForSelfTest == key && Up() && window is { Kind: AreaMessageKind.Item or AreaMessageKind.Object } && ReferenceEquals(window, HoverWindowForSelfTest)
                    && drawn!.ShownKindForSelfTest() == window.Kind && drawn!.ShownTextForSelfTest().Length > 0 && !drawn!.BackgroundShownForSelfTest(),
                    $"{label}: the window in the popup: up {Up()} {window?.Kind} drawn {drawn?.ShownKindForSelfTest()}");
                Require(HoverTextForSelfTest is null, $"{label}: no floating tooltip over the hidden bar");
                var portrait = _messagePopupView!.HoverPortraitForSelfTest();
                var bars = _messagePopupView!.Bars.ValuesForSelfTest();
                if (label == "critter")
                {
                    Require(window!.CombatPanel is not null || portrait.Image is not null || window.Icon is not null, "critter: an image or portrait");
                    Require(HoverLife(key) is not { Life.Health: > 0 } || bars is not null, "critter: a living critter's bars in the popup");
                    if (bars is not null && HoverLife(key) is { Life: var life })
                    {
                        var arts = _messagePopupView!.Bars.ArtsForSelfTest();
                        Require(arts.SequenceEqual(AreaWindowLifeBarsProbes.ArtsOf(life)), $"critter: the popup's bars are the original's arts: {string.Join(",", arts)} for {life}");
                    }
                }
                else Require(bars is null && portrait.Image is null, "object: no bars and no portrait");
                await CaptureHudAsync($"{capture}-{label}", frames);
                // The capture takes real time: a fresh draw starts the 3 s.
                HoverAtForSelfTest(nothing); HoverAtForSelfTest(at);
                HoverAtForSelfTest(PopupRect().GetCenter());
                Require(Up() && HoverKeyForSelfTest == key, $"{label}: the pointer on the popup leaves the hover and the popup");
                HoverAtForSelfTest(at);
                _messageClockShiftForSelfTest += AreaMessagePopup.DurationMilliseconds + 1;
                await frames(2);
                HoverAtForSelfTest(at);
                Require(!Up() && HoverKeyForSelfTest == key, $"{label}: gone after 3 s with the pointer still on the object");
                HoverAtForSelfTest(nothing); HoverAtForSelfTest(at);
                Require(Up(), $"{label}: hovering again draws it again");
                HoverAtForSelfTest(nothing);
                Require(!Up() && HoverKeyForSelfTest is null, $"{label}: leaving onto nothing hides the popup at once");
                // F10 with the pointer where the bar comes back (it was on the popup): the shown bar keeps no object window.
                HoverAtForSelfTest(at);
                HoverAtForSelfTest(PopupRect().GetCenter(), overGui: true);
                await toggle(Key.F10);
                Require(!_interfaceWindows.Bar.Hidden && HoverWindowForSelfTest is null && _messageLog.Shown is not { Kind: AreaMessageKind.Item or AreaMessageKind.Object },
                    $"{label}: the bar shown again over the pointer holds no object window: {_messageLog.Shown?.Kind}");
                HoverAtForSelfTest(nothing);
                await toggle(Key.F10);
                Require(_interfaceWindows.Bar.Hidden && !Up(), $"{label}: the bar hidden again");
                seen.Add($"{label}={index.Row(key).PrototypeNumber}:bars={bars is not null},portrait={portrait.Image is not null}");
            }
            Require(seen.Any(entry => !entry.EndsWith("=none", StringComparison.Ordinal)), "at least one body hovered: " + string.Join(" ", seen));
            GD.Print($"ARC-UI-3912 native-smoke popup-hover PASS {string.Join(" ", seen)} capture={capture}");
        }
        finally
        {
            HoverReleaseForSelfTest(); HoverAtForSelfTest(null); HoverReleaseForSelfTest();
            _camera!.ResetWorld(new Vec2(view.X, view.Y), WorldViewport, view.Zoom);
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            _messageClockShiftForSelfTest = shift;
            kept();
            _gameBarPanel?.MessageLog.Render();
            SyncMessagePopup();
        }
    }
}
