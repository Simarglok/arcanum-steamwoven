using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>Every frame that is drawn while it watches: none may show a window in the look of the mouse while the pad plays, or the map's plain panel.</summary>
    private sealed class DrawnWindows : IDisposable
    {
        private readonly ViewerToolsApp _app;
        private readonly Action<bool, string> _require;
        private readonly List<string> _wrong = [];
        private int _drawn;
        private bool _saved;

        public DrawnWindows(ViewerToolsApp app, Action<bool, string> require) { (_app, _require) = (app, require); app.GetTree().ProcessFrame += Drawn; }

        /// <summary>The map's art cannot be read, so the plain panel is all there is.</summary>
        public bool Plain { get; set; }

        public void Dispose() => _app.GetTree().ProcessFrame -= Drawn;

        // The engine tells of a new frame before the viewer works in it: the state then is what the last frame drew.
        private void Drawn()
        {
            _drawn++;
            if (_app.WorldMapOpen && !_saved && System.Environment.GetEnvironmentVariable("ARC_TALK_MAP_CAPTURE") is { Length: > 0 } path)
            {
                _saved = true;
                using var image = _app.GetViewport().GetTexture().GetImage();
                GD.Print($"ARC-GPAD-7014 capture of the first frame with the map {path} {image.SavePng(path)}");
            }
            var pad = _app._pad;
            if (_app.WorldMapOpen && !_app._worldMapPanel!.ArtMode && !Plain) _wrong.Add($"frame {_drawn}: the plain panel of the map");
            if (pad.Plays && _app.AnyWindowOpen && (pad.Canvas is not { Visible: true } || pad.Layers.LeavesInputToOriginal || pad.Layers.Layers[0] is PadWorldPage))
                _wrong.Add($"frame {_drawn}: {_app.StackText()} in the look of the mouse, the pad on {pad.Layers.Layers[0].Layer.Id}");
        }

        public void Seen(string what)
        {
            _require(_wrong.Count == 0, $"{what}: in {_drawn} drawn frames a wrong window stood: {string.Join("; ", _wrong.Take(3))}");
            GD.Print($"ARC-GPAD-7014 {what}: {_drawn} frames, top {_app._pad.Layers.Top.Layer.Id}");
            _drawn = 0;
        }

        /// <summary>The frames until the window is open, and three more.</summary>
        public async Task Until(InterfaceMode mode)
        {
            for (long until = 0; !_app.WindowOpen(mode) && SmokeWaiting(ref until, 10_000);) await Frames(1);
            await Frames(3);
        }

        public async Task Frames(int count) { for (var i = 0; i < count; i++) await _app.ToSignal(_app.GetTree(), SceneTree.SignalName.ProcessFrame); }
    }

    /// <summary>The part of the stage "pad" for the other windows a talk opens: trade, a person's sheet, schematics, and the two services.</summary>
    private async Task PadTalkWindowsAsync(Action<bool, string> require)
    {
        for (long until = 0; _barterData is null && SmokeWaiting(ref until, 10_000);) { AdoptBarterData(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var (host, (_, entity, talker)) = (_conversationHost!, PadMerchant(require));
        using var watch = new DrawnWindows(this, require);
        foreach (var (mode, ask, end) in new (InterfaceMode, Action, Action)[]
        {
            (InterfaceMode.Barter, () => QueueDialogBarter(host, (entity, talker)), EndBarter),
            (InterfaceMode.Character, () => QueueDialogNpcSheet(host, (entity, talker)), EndSheet),
            (InterfaceMode.Schematic, () => QueueDialogSchematics(entity), EndSchematics),
            (InterfaceMode.InventoryKind5, () => QueueDialogItemService(host, (DialogWindowKind.ItemIdentify, entity, talker)), EndItemService),
            (InterfaceMode.InventoryKind6, () => QueueDialogItemService(host, (DialogWindowKind.ItemRepair, entity, talker)), EndItemService),
        })
        {
            ask();
            await watch.Until(mode);
            require(WindowOpen(mode), $"the window {mode} of a talk opened: {StackText()} {_barterStatus}");
            watch.Seen($"a talk's window {mode}");
            end(); await watch.Frames(2);
        }
    }

    /// <summary>
    /// The part of the stage "altar" after Virgil's reply that opens the world map, with the pad in hand. ARC_TALK_MAP_CAPTURE=PATH (with a window) saves the first frame that shows it. The map comes from the talk and by the pad's own way, with its art read, still being read and unreadable. With the mouse
    /// it comes in its final look too.
    /// </summary>
    private async Task TalkMapAsync(Action<bool, string> require)
    {
        var bars = _gameBarForSelfTest;
        void OnMapPage(string what) => require(WorldMapOpen && (!_pad.Plays || _pad.Layers.Top is PadLandMapPage or PadTownMapPage), $"{what}: the map is open: {StackText()} {_pad.Layers.Top.Layer.Id} {_worldMapStatus}");

        for (long until = 0; (_worldMapData is null || _worldMapArtTask is { IsCompleted: false } || _townMapTask is { IsCompleted: false }) && SmokeWaiting(ref until);) { AdoptWorldMapData(); System.Threading.Thread.Sleep(20); }
        var read = _worldMapArtTask;
        require(read is { IsCompletedSuccessfully: true } && read.Result.Ready && _worldMapData?.Data is not null, "the files of the map are read");
        using var watch = new DrawnWindows(this, require);
        TaskCompletionSource<AreaWorldMapArtContent> Hold()
        {
            var held = new TaskCompletionSource<AreaWorldMapArtContent>();
            (_worldMapArtTask, _worldMapArtAdopted, _worldMapArtLook) = (held.Task, false, null);
            return held;
        }
        // The map is asked for while its art is read, and comes when that ends.
        async Task Late(string what, Action ask)
        {
            var held = Hold();
            ask();
            await watch.Frames(10);
            watch.Seen(what + ", the art still read");
            require(!WorldMapOpen, $"{what}: the map waits for its art");
            held.SetResult(read!.Result);
            await watch.Until(InterfaceMode.WorldMap);
            watch.Seen(what + ", the art read late"); OnMapPage(what);
            EndWorldMap(); await watch.Frames(2);
        }

        try
        {
            _gameBarForSelfTest = true;
            await Late("the reply of the talk", () => { });
            require(!ConversationOpen, "the world map reply closed the talk");
            QueueDialogWorldMap();
            await watch.Until(InterfaceMode.WorldMap);
            watch.Seen("the talk, the art read before"); OnMapPage("the talk"); EndWorldMap(); await watch.Frames(2);
            await Late("the pad's own way", () => ((IViewerPadPagesHost)this).PressButton(AreaBarButton.Map));
            ((IViewerPadPagesHost)this).PressButton(AreaBarButton.Map);
            await watch.Until(InterfaceMode.WorldMap);
            watch.Seen("the pad's own way, the art read before"); OnMapPage("the pad's own way"); EndWorldMap(); await watch.Frames(2);

            // Another window opened meanwhile drops the request; art that cannot be read does not hold the map back.
            var unread = Hold();
            QueueDialogWorldMap(); await watch.Frames(3);
            OpenInventory(); await watch.Frames(3);
            EndInventory(); await watch.Frames(2);
            unread.SetException(new InvalidDataException("smoke"));
            await watch.Frames(5);
            require(!WorldMapOpen && _dialogWorldMapPending is null, "a window opened meanwhile drops the map of the talk");
            watch.Seen("a window opened meanwhile");
            watch.Plain = true; QueueDialogWorldMap();
            await watch.Until(InterfaceMode.WorldMap);
            watch.Seen("the talk, the art not readable"); OnMapPage("the map without art"); EndWorldMap(); await watch.Frames(2);
            (watch.Plain, _worldMapArtTask, _worldMapArtAdopted) = (false, read, false);

            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers(); await watch.Frames(2);
            require(!_pad.Plays, "the original's windows are chosen");
            await Late("the reply of the talk with the mouse", QueueDialogWorldMap);
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            (_worldMapArtTask, _worldMapArtAdopted, _gameBarForSelfTest) = (read, false, bars);
        }
    }
}
