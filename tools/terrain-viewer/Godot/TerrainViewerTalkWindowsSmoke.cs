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
    /// <summary>
    /// The part of the stage "altar" after Virgil's reply that opens the world map, with the pad in hand: no frame that is drawn shows a window in the look of the mouse or the map's plain panel. The map comes from the talk and
    /// by the pad's own way, with its art read, still being read and unreadable; then the other windows a talk opens. With the mouse the map comes in its final look too.
    /// </summary>
    private async Task TalkWindowsAsync(AreaConversationHost host, int talker, Action<bool, string> require)
    {
        var entity = AreaConversationState.EntityId(host.Speakers[talker].Row);
        var (bars, wrong, drawn, plain) = (_gameBarForSelfTest, new List<string>(), 0, false);
        // The engine tells of a new frame before the viewer works in it: the state then is what the last frame drew.
        void Drawn()
        {
            drawn++;
            if (WorldMapOpen && !_worldMapPanel!.ArtMode && !plain) wrong.Add($"frame {drawn}: the plain panel of the map");
            if (_pad.Plays && AnyWindowOpen && (_pad.Canvas is not { Visible: true } || _pad.Layers.LeavesInputToOriginal || _pad.Layers.Layers[0] is PadWorldPage))
                wrong.Add($"frame {drawn}: {StackText()} in the look of the mouse, the pad on {_pad.Layers.Layers[0].Layer.Id}");
        }
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Until(Func<bool> done) { for (long until = 0; !done() && SmokeWaiting(ref until);) await Frames(1); await Frames(3); }
        void Seen(string what)
        {
            require(wrong.Count == 0, $"{what}: {wrong.Count} of {drawn} drawn frames show the wrong window: {string.Join("; ", wrong.Take(3))}");
            GD.Print($"ARC-GPAD-7014 {what}: {drawn} frames, top {_pad.Layers.Top.Layer.Id}");
            drawn = 0;
        }
        void OnMapPage(string what) => require(WorldMapOpen && (!_pad.Plays || _pad.Layers.Top is PadLandMapPage or PadTownMapPage), $"{what}: the map is open: {StackText()} {_pad.Layers.Top.Layer.Id} {_worldMapStatus}");

        for (long until = 0; (_worldMapData is null || _worldMapArtTask is { IsCompleted: false } || AdoptTownMapSource() is null || _barterData is null) && SmokeWaiting(ref until);) { AdoptWorldMapData(); AdoptBarterData(); System.Threading.Thread.Sleep(20); }
        var read = _worldMapArtTask;
        require(read is { IsCompletedSuccessfully: true } && read.Result.Ready && _worldMapData?.Data is not null && _barterData is not null, "the files of the map and of the trade are read");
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
            await Frames(10);
            Seen(what + ", the art still read");
            require(!WorldMapOpen, $"{what}: the map waits for its art");
            held.SetResult(read!.Result);
            await Until(() => WorldMapOpen);
            Seen(what + ", the art read late"); OnMapPage(what);
            EndWorldMap(); await Frames(2);
        }

        GetTree().ProcessFrame += Drawn;
        try
        {
            _gameBarForSelfTest = true;
            await Late("the reply of the talk", () => { });
            require(!ConversationOpen, "the world map reply closed the talk");
            QueueDialogWorldMap();
            await Until(() => WorldMapOpen);
            Seen("the talk, the art read before"); OnMapPage("the talk"); EndWorldMap(); await Frames(2);
            await Late("the pad's own way", () => ((IViewerPadPagesHost)this).PressButton(AreaBarButton.Map));
            ((IViewerPadPagesHost)this).PressButton(AreaBarButton.Map);
            await Until(() => WorldMapOpen);
            Seen("the pad's own way, the art read before"); OnMapPage("the pad's own way"); EndWorldMap(); await Frames(2);

            // Another window opened meanwhile drops the request; art that cannot be read does not hold the map back.
            var unread = Hold();
            QueueDialogWorldMap(); await Frames(3);
            OpenInventory(); await Frames(3);
            EndInventory(); await Frames(2);
            unread.SetException(new InvalidDataException("smoke"));
            await Frames(5);
            require(!WorldMapOpen && _dialogWorldMapPending is null, "a window opened meanwhile drops the map of the talk");
            Seen("a window opened meanwhile");
            plain = true; QueueDialogWorldMap();
            await Until(() => WorldMapOpen);
            Seen("the talk, the art not readable"); OnMapPage("the map without art"); EndWorldMap(); await Frames(2);
            (plain, _worldMapArtTask, _worldMapArtAdopted) = (false, read, false);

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
                await Until(() => WindowOpen(mode));
                require(WindowOpen(mode), $"the window {mode} of the talk opened: {StackText()} {_barterStatus}");
                Seen($"the talk's window {mode}");
                end(); await Frames(2);
            }

            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers(); await Frames(2);
            require(!_pad.Plays, "the original's windows are chosen");
            await Late("the reply of the talk with the mouse", QueueDialogWorldMap);
        }
        finally
        {
            GetTree().ProcessFrame -= Drawn;
            if (WorldMapOpen) EndWorldMap();
            (_worldMapArtTask, _worldMapArtAdopted, _gameBarForSelfTest) = (read, false, bars);
        }
    }
}
