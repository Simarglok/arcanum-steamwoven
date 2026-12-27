using Arcanum.Presentation;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// A refusal of the world map puts the player's own text of mes/WorldMap.mes into the message window, as a type 6 text. The stages that make a refusal ask
// this one check; it prints the number and the text's length only (ARC-UI-6312). ARC_WORLD_MAP_REFUSAL_CAPTURE=PREFIX (needs a window) saves PREFIX-NUMBER.png.
public partial class ViewerToolsApp
{
    /// <summary>Runs <paramref name="refuse"/> with the message window quiet and requires message <paramref name="number"/> in it, not stored.</summary>
    private void RequireWorldMapRefusal(int number, Action refuse)
    {
        void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"ARC-UI-6312 native-smoke map-refusal {number} FAIL {why}");
            throw new InvalidOperationException($"ARC-UI-6312 world map refusal {number}: {why}");
        }
        // The read is a worker's and needs no frame, so waiting for it here cannot lock.
        var expected = _worldMapArtTask is { } read && read.Wait(30_000) ? read.Result.Refusal(number) : null;
        Require(expected is not null, "the player's file has the text");
        Require(!_messageLog.PaneMode, "no pane owns the message window");
        var shift = _messageClockShiftForSelfTest;
        try
        {
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            _messageLog.ClearHover();
            var posts = _messageLog.Posts;
            refuse();
            Require(_messageLog.Shown == expected && _messageLog.Posts == posts, $"the message window shows the text and stores nothing: shown {_messageLog.Shown?.Kind} length {_messageLog.Shown?.Title.Length}, posts {posts}->{_messageLog.Posts}");
            GD.Print($"ARC-UI-6312 native-smoke map-refusal {number} PASS length={expected!.Title.Length}");
        }
        finally { _messageClockShiftForSelfTest = shift; }
    }

    /// <summary><see cref="RequireWorldMapRefusal"/> with the optional capture.</summary>
    private async Task WorldMapRefusalAsync(int number, Action refuse)
    {
        RequireWorldMapRefusal(number, refuse);
        if (System.Environment.GetEnvironmentVariable("ARC_WORLD_MAP_REFUSAL_CAPTURE") is { Length: > 0 } prefix) await CaptureWorldMapRefusalAsync($"{prefix}-{number}.png");
        _messageLog.ClearHover();
    }

    /// <summary>The opener in a sector a script has blocked: 605 and no map; the sector is freed again.</summary>
    private async Task RunBlockedSectorRefusalSmokeAsync()
    {
        var session = _areaSession!;
        var (map, at) = (new SessionMapId(CurrentAreaMap), PcCell());
        var (x, y) = ((int)(at.X / 64), (int)(at.Y / 64));
        if (session.SetSectorBlocked(session.Version, map, x, y, true).Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("ARC-UI-6312: the sector was not blocked");
        try { await WorldMapRefusalAsync(605, () => InventoryKey(Key.W)); if (WorldMapOpen) throw new InvalidOperationException("ARC-UI-6312: the map opened in a blocked sector"); }
        finally { session.SetSectorBlocked(session.Version, map, x, y, false); _worldMapStatus = null; }
    }

    /// <summary>An unconscious hero in a blocked sector: the opener refuses for the hero first, so the message window stays empty (WM3).</summary>
    private void RequireNoWorldMapWordForDownedHero()
    {
        var session = _areaSession!;
        var (map, at) = (new SessionMapId(CurrentAreaMap), PcCell());
        var (x, y) = ((int)(at.X / 64), (int)(at.Y / 64));
        if (session.SetSectorBlocked(session.Version, map, x, y, true).Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("ARC-UI-6312: the sector was not blocked");
        var shift = _messageClockShiftForSelfTest;
        try
        {
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            _messageLog.ClearHover(); _worldMapStatus = null;
            var shown = _messageLog.Shown;
            OpenWorldMap();
            if (WorldMapOpen || _worldMapStatus is not null || _messageLog.Shown != shown) throw new InvalidOperationException($"ARC-UI-6312: a downed hero's map press spoke: open={WorldMapOpen} status={_worldMapStatus} shown={_messageLog.Shown?.Kind}");
            GD.Print("ARC-UI-6312 native-smoke map-refusal downed-hero PASS");
        }
        finally { _messageClockShiftForSelfTest = shift; session.SetSectorBlocked(session.Version, map, x, y, false); }
    }

    // The interface bars are off in an automated run; the picture shows them, and the message window in them, as a player sees them.
    private async Task CaptureWorldMapRefusalAsync(string path)
    {
        var (simulated, focus, bars) = (_worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest);
        (_worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest) = (false, false, true);
        try
        {
            for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng(path) != Error.Ok) throw new InvalidOperationException("ARC-UI-6312: the capture was not saved");
        }
        finally { (_worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest) = (simulated, focus, bars); }
    }
}
