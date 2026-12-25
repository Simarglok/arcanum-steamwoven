using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-2930: the variant "logbook" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): the whole window with each of the logbook's seven tabs at each size of ARC_STEAMWOVEN_SIZES, in the looks of
    /// <see cref="CaptureBigButtonStatesAsync"/> (over the kit the run was given, and the original), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE. The crop of each picture is the lens.</summary>
    private async Task CaptureLogbookLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant logbook needs ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and a session");
        var session = _areaSession!;
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        var tab = _logbookTab;
        try
        {
            for (var rumor = 1100; rumor < 1170; rumor++) session.LearnRumor(session.Version, rumor);
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                OpenLogbook();
                await frames(6);
                require(LogbookOpen && _logbookPanel?._artView is { ArtSet: true, Visible: true }, $"the logbook opened in the original's look at {size}");
                var view = _logbookPanel!._artView!;
                foreach (var shown in Enum.GetValues<AreaLogbookTab>())
                {
                    SelectLogbookTab(shown);
                    await frames(4);
                    var lens = AreaLogbookArtLayout.Lens;
                    var target = new BigButtonTarget("logbook", shown.ToString().ToLowerInvariant(), AreaLogbookArtLayout.LensArt, new Rect2(lens.X, lens.Y, lens.Side, lens.Side),
                        point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, view.QueueRedraw);
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, target, frames, require, ["idle"], whole: true);
                    require(LogbookOpen && _logbookPanel._view?.Tab == shown, $"the {shown} tab stays open through its looks");
                }
                CloseLogbookByPlayer();
                await frames(2);
            }
        }
        finally
        {
            if (LogbookOpen) EndLogbook();
            _logbookTab = tab;
            if (_hud is not null) _hud.Visible = hudWasShown;
        }
    }
}
