using System.Diagnostics;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-RENDER-3095 (stage "direct-warm", only when named, --hero, the main map, ARC_HD_PACK): with the HD interface on at a fractional device scale the copies of the direct frames are made ahead,
    /// so the first opening of the inventory and of the world map, and an opening after a change of the scale, draw no mip chain in a copy's place and decode no pack frame on the main thread.
    /// ARC_HD_DIRECT_LOG=1 names each decoded frame. With ARC_DIRECT_WARMUP=0 the same steps only report their numbers (the state before the warm-up).
    /// </summary>
    private async Task RunDirectWarmSmokeAsync()
    {
        void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-3095 direct-warm smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DIRECT_WARM_SMOKE_FAILED");
        }
        if (_canvas?.HdSource?.Pack is null) { GD.Print("ARC-RENDER-3095 native-smoke direct-warm SKIP (needs ARC_HD_PACK)"); return; }
        var off = System.Environment.GetEnvironmentVariable("ARC_DIRECT_WARMUP") == "0";
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var saved = _gameSettings;
        var size = SmokeViewportSize();
        var townGate = _worldMapTownGateOffForSmoke;
        long peak = 0;
        void Memory() { using var process = Process.GetCurrentProcess(); peak = Math.Max(peak, process.WorkingSet64); }
        // One opening: the time of the call and of the frame after it, and what the main thread did instead of drawing copies.
        async Task Step(string name, Action open, Func<bool> isOpen, Action close)
        {
            var (chains, decodes) = (InterfaceHd.DirectChainDraws, InterfaceHd.DirectMainDecodes);
            var clock = Stopwatch.GetTimestamp();
            open();
            await Frames(2);
            var milliseconds = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
            Require(isOpen(), name + " opens");
            await Frames(20);
            Memory();
            (chains, decodes) = (InterfaceHd.DirectChainDraws - chains, InterfaceHd.DirectMainDecodes - decodes);
            GD.Print($"ARC-RENDER-3095 direct-warm {name} chain-draws={chains} main-decodes={decodes} open-ms={milliseconds:F1}");
            await InterfaceHdSmokeWaits.WaitDirectDrawnAsync(Frames);
            close();
            await Frames(3);
            Require(off || chains == 0 && decodes == 0, $"{name}: {chains} draws of a mip chain and {decodes} main-thread decodes in place of ready copies");
        }
        async Task Warmed(string at)
        {
            var clock = Stopwatch.GetTimestamp();
            for (long until = 0; SmokeWaiting(ref until);)
            {
                await Frames(1);
                Memory();
                if (DirectWarmSettled) break;
            }
            GD.Print($"ARC-RENDER-3095 direct-warm ready {at} scale={DirectWarmScale(InterfaceHd.Pack)} frames={DirectFrameWarm.Warmed} left-out={DirectFrameWarm.OverBudget} ahead={DirectFrameWarm.AheadBytes >> 20}MiB "
                + $"wait-ms={Stopwatch.GetElapsedTime(clock).TotalMilliseconds:F0} video={Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / (1 << 20):F0}MiB");
            Require(off || DirectFrameWarm.Idle && DirectFrameWarm.Warmed > 0 && DirectFrameWarm.AheadBytes <= DirectFrameWarm.BudgetBytes, "the copies are made ahead within the budget");
        }
        try
        {
            GetWindow().Borderless = true;
            await SetSmokeWindowSizeAsync(new Vector2I(1280, 800));
            _gameSettings = _gameSettings with { HdInterface = true };
            SyncInterfaceHd();
            _worldMapTownGateOffForSmoke = true;
            // ARC_DIRECT_WARM_WINDOW=WxH measures one other size, where the screen allows it.
            var asked = System.Environment.GetEnvironmentVariable("ARC_DIRECT_WARM_WINDOW")?.Split('x');
            Vector2I[] targets = asked is [var w, var h] ? [new(int.Parse(w), int.Parse(h))] : [new(1280, 800), new(1440, 810)];
            foreach (var target in targets)
            {
                await SetSmokeWindowSizeAsync(target);
                await Frames(3);
                await Warmed($"{target.X}x{target.Y}");
                await Step($"inventory {target.X}x{target.Y}", () => OpenInventory(), () => InventoryOpen, () => EndInventory());
                await Step($"worldmap {target.X}x{target.Y}", OpenWorldMap, () => WorldMapOpen, CloseWorldMapByPlayer);
            }
            GD.Print($"ARC-RENDER-3095 direct-warm totals copies={InterfaceHd.DirectTotals.Frames} copy-bytes={InterfaceHd.DirectTotals.Bytes >> 20}MiB ahead-peak={DirectFrameWarm.PeakAheadBytes >> 20}MiB working-set-peak={peak >> 20}MiB "
                + $"video={Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / (1 << 20):F0}MiB chain-draws={InterfaceHd.DirectChainDraws} main-decodes={InterfaceHd.DirectMainDecodes}");
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            if (WorldMapOpen) CloseWorldMapByPlayer();
            _worldMapTownGateOffForSmoke = townGate;
            _gameSettings = saved;
            SyncInterfaceHd();
            await SetSmokeWindowSizeAsync(size);
            await Frames(2);
        }
        GD.Print("ARC-RENDER-3095 native-smoke direct-warm PASS warm=" + (off ? "off" : "on"));
    }
}
