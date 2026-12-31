using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Arcanum.Simulation.Travel;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-3095 (owner decision, #3045): the area copies of the pack frames the windows draw directly are made ahead for the device scale the Steamwoven layout draws every window at, once the pack
// and the art are read, and again when that scale changes (the open window's frames first), so their first draw needs neither the mip chain nor a decode on the main thread. The frames are those of the
// textures a window draws unpremultiplied at a scale it claims (HdInterfaceTexture.ScaleSource): the follower panel, the item windows and the world map. DirectFrameWarm bounds the memory.
// ARC_DIRECT_WARMUP=0 turns it off (for measuring the first draw without it).
public partial class TerrainViewerApp
{
    private static readonly bool DirectWarmDisabled = System.Environment.GetEnvironmentVariable("ARC_DIRECT_WARMUP") == "0";
    // A window being resized passes many scales: copies are made ahead only for one that stood this many frames (an open window's draw asks for its own at once).
    private const int DirectWarmSettleFrames = 10;

    private (string? Module, HdPack? Pack, double? Scale) _directWarmSeen, _directWarmTarget;
    private int _directWarmStood;
    // The world map whose tiles are named for the target.
    private WorldMapFrames? _directWarmMap;
    // The tiles the map would have opened on when they were named.
    private (int, int, int, int) _directWarmMapSeen;
    // What was named for the target already, by the content it came from.
    private readonly HashSet<object> _directWarmAdded = new(ReferenceEqualityComparer.Instance);
    private Task<AreaPortraitContent>? _panelArtTask;
    private string? _panelArtTaskModule;

    /// <summary>The scale the windows' direct frames are resampled to now, or null when they are drawn from the mip chain (or nothing is made ahead).</summary>
    private protected double? DirectWarmScale(HdPack? pack)
    {
        if (DirectWarmDisabled || pack is null || !InterfaceHd.Enabled || !AreaGameBarPanel.SteamwovenOn) return null;
        var size = GetViewport().GetVisibleRect().Size;
        return SteamwovenWindowZone.Body((int)size.X, (int)size.Y, AreaInventoryArtLayout.Width, AreaInventoryArtLayout.Height) is { } place
            ? InterfaceHd.DirectScale((float)place.Scale * GetViewport().GetStretchTransform().Scale.X, pack.Scale) : null;
    }

    /// <summary>True when the art of the item windows and the world map is read and every copy named for the scale now is made (with the warm-up off: when the art is read).</summary>
    private protected bool DirectWarmSettled => _warmStep >= WarmStepNames.Length && _worldMapArtTask is { IsCompleted: true } && _worldMapDataTask is (null or { IsCompleted: true })
        && (DirectWarmDisabled || _directWarmTarget.Scale is not null && _directWarmTarget == _directWarmSeen && _directWarmSeen.Scale == DirectWarmScale(InterfaceHd.Pack)
            && _directWarmStood >= DirectWarmSettleFrames && _worldMapFramesTask is { IsCompletedSuccessfully: true } map && _directWarmAdded.Contains(map.Result) && DirectFrameWarm.Idle);

    /// <summary>Per frame, after the interface HD switch is synced: names the frames of the art read so far and starts the next copies.</summary>
    private void TickDirectFrameWarm()
    {
        if (DirectWarmDisabled || SelfTestBootstrap || _arguments?.ModulePath is not { } module) return;
        var pack = InterfaceHd.Pack;
        var wanted = (module, pack, DirectWarmScale(pack));
        if (wanted != _directWarmSeen)
        {
            // The target is named anew even when the earlier one comes back: a switch of the HD setting dropped its copies meanwhile.
            (_directWarmSeen, _directWarmStood, _directWarmTarget) = (wanted, 0, default);
            DirectFrameWarm.Target(null, null);
            return;
        }
        if (_directWarmStood < DirectWarmSettleFrames) { _directWarmStood++; return; }
        if (wanted != _directWarmTarget)
        {
            _directWarmTarget = wanted;
            _directWarmAdded.Clear();
            _directWarmMap = null;
            DirectFrameWarm.Target(pack, wanted.Item3);
        }
        if (wanted.Item3 is null) return;
        ReadPanelArtAhead(module);
        if (WorldMapOpen) AddWorldMapFrames(pack!);
        if (_portraitContent is { } portraits && _portraitModule == module && _directWarmAdded.Add(portraits.Art))
            DirectFrameWarm.Add(portraits.Art.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready).SelectMany(load => load.Frames.Take(1)));
        // The item windows' art is read by the window art warm-up or by the window's opening.
        if (_inventoryArtContent is { ArtReady: true } items && _inventoryArtModule == module)
        {
            if (_directWarmAdded.Add(items)) DirectFrameWarm.Add(ItemWindowFrames(items));
            AddWorldMapFrames(pack!);
        }
        DirectFrameWarm.Pump();
        FollowHeroOnWorldMap();
    }

    // The frames InventoryArtLook makes textures of, the small ones (the buttons) first: the big ones are the backgrounds, which the interface kit may cover.
    private static IEnumerable<AreaInterfaceFrame> ItemWindowFrames(AreaInventoryArtContent content) => WindowArtWorker.InventoryLoads(content)
        .SelectMany(load => Arcanum.World.AreaArtButtonFrames.ButtonArts.Contains(load.Number) ? load.Frames : load.Frames.Take(1)).OrderBy(frame => frame.Width * frame.Height);

    // The world map's background and continent picture, then its tiles, those the window opens on first and the others outwards (only a full set of redraws is drawn at the window's scale, ARC-UI-3154).
    private void AddWorldMapFrames(HdPack pack)
    {
        if (_worldMapFramesTask is null && _worldMapArtTask is { IsCompletedSuccessfully: true } art) _worldMapFramesTask = WorldMapHd.DecodeFramesAsync(art.Result);
        if (_worldMapFramesTask is not { IsCompletedSuccessfully: true } task || !task.Result.Content.Ready || _worldMapData is null || !_directWarmAdded.Add(task.Result)) return;
        var frames = task.Result;
        if (frames.Content.Art.TryGetValue(AreaWorldMapArtLayout.BackgroundArt, out var background) && background.Status == AreaInterfaceArtStatus.Ready) DirectFrameWarm.Add(background.Frames);
        if (frames.Zoomed is { } zoomed) DirectFrameWarm.Add([zoomed]);
        if (!WorldMapHd.AllHaveEntries(frames.Tiles, pack)) return;
        NameWorldMapTiles(frames);
    }

    // The tiles the map opens on, then the others outwards.
    private void NameWorldMapTiles(WorldMapFrames frames)
    {
        const int size = AreaWorldMapArtLayout.TileSize, columns = AreaWorldMapArtLayout.TileColumns;
        var view = AreaWorldMapArtLayout.View;
        var offset = WorldMapOpeningOffset();
        // How far a tile lies outside the view (0: the view shows it).
        static int Outside(int tile, int from, int length) => Math.Max(0, Math.Max(from - (tile + 1) * size + 1, tile * size - (from + length - 1)));
        int Distance(int index) => Math.Max(Outside(index % columns, offset.X, view.Width), Outside(index / columns, offset.Y, view.Height));
        DirectFrameWarm.Add(Enumerable.Range(0, frames.Tiles.Count).OrderBy(Distance).Select(index => frames.Tiles[index]!));
        (_directWarmMap, _directWarmMapSeen) = (frames, AreaWorldMapArtLayout.VisibleTiles(offset));
    }

    // At a scale whose tiles do not all fit the budget, a hero who came to another part of the world opens the map on a tile that was left out: the tiles, and only they, are named again from there.
    private void FollowHeroOnWorldMap()
    {
        if (_directWarmMap is not { } frames || DirectFrameWarm.OverBudget == 0 || WorldMapOpen) return;
        var seen = AreaWorldMapArtLayout.VisibleTiles(WorldMapOpeningOffset());
        if (seen == _directWarmMapSeen) return;
        for (var row = seen.FirstRow; row <= seen.LastRow; row++)
            for (var column = seen.FirstColumn; column <= seen.LastColumn; column++)
                if (DirectFrameWarm.IsLeftOut(frames.Tiles[row * AreaWorldMapArtLayout.TileColumns + column]!))
                {
                    DirectFrameWarm.Remove([.. frames.Tiles.Select(tile => tile!)]);
                    NameWorldMapTiles(frames);
                    return;
                }
    }

    private (int X, int Y)? _worldMapOpeningOffset;

    // The picture offset the map opens at: centred on the hero while the start map is shown, where a cell is a place of the world; elsewhere the last one (the picture's middle before any).
    private (int X, int Y) WorldMapOpeningOffset()
    {
        const int picture = AreaWorldMapArtLayout.PictureSize;
        var max = AreaWorldMapArtLayout.MaxOffset(picture, picture);
        if (_worldMapData?.Data is { } data && _worldActor.Session is AreaGridSession && _readyArea?.Snapshot.RuntimeMap == data.StartRuntime)
        {
            var (x, y) = PcCell();
            var at = WorldTravelGeometry.Pixel(new(x, y), data.Width);
            _worldMapOpeningOffset = AreaWorldMapArtLayout.CentreOn(at.X, at.Y, max);
        }
        return _worldMapOpeningOffset ?? AreaWorldMapArtLayout.CentreOn(picture / 2, picture / 2, max);
    }

    // The follower panel draws its art in the frame it is read in: it is read ahead on a worker, as the hero's portrait is.
    private void ReadPanelArtAhead(string module)
    {
        if (_panelArtTaskModule != module)
        {
            _panelArtTaskModule = module;
            _panelArtTask = _portraitContent is not null && _portraitModule == module ? null : Task.Run(() => AreaPortraitContent.Load(module, []));
        }
        if (_panelArtTask is not { IsCompleted: true } task) return;
        _panelArtTask = null;
        if (!task.IsCompletedSuccessfully || _portraitContent is not null && _portraitModule == module) return;
        _portraitModule = module; _portraitTextures.Clear();
        _portraitContent = task.Result;
        BindPanelArt();
    }
}
