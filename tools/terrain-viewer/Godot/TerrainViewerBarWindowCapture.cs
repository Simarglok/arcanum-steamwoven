using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The pictures of a few windows without the rest of the bar stage (./arcanum smoke pr --stages bar --windows inventory,loot,barter): ARC_AREA_BAR_WINDOWS names them, and the run opens only those at each size, in the variants
// column, kit and legacy of ARC_STEAMWOVEN_VARIANTS, with the checks each window has there and the full stage's file names. It ends after them with a line of its own, never with the stage's PASS. (ARC-DEV-5929)
public partial class ViewerToolsApp
{
    private const string BarWindowsVariable = "ARC_AREA_BAR_WINDOWS";

    // tools/local_dev/bar_windows.py reads this list, so an unknown name is refused before the run waits for the queue.
    private static readonly string[] BarWindowNames = ["inventory", "loot", "barter", "sheet", "logbook", "map", "schematics", "reading", "items", "identify", "repair"];

    /// <summary>The windows a capture run names, null for the whole stage; an unknown name fails at once with the known ones.</summary>
    private static IReadOnlyList<string>? ChosenBarWindows()
    {
        if (System.Environment.GetEnvironmentVariable(BarWindowsVariable) is not { Length: > 0 } text) return null;
        var names = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
        var unknown = names.Except(BarWindowNames).ToArray();
        if (names.Length == 0 || unknown.Length > 0)
            throw new InvalidOperationException($"{BarWindowsVariable}: unknown window {(unknown.Length > 0 ? string.Join(", ", unknown) : $"'{text}'")} (known: {string.Join(", ", BarWindowNames)})");
        return names;
    }

    private static bool BarWindowWanted(string name) => ChosenBarWindows()?.Contains(name) ?? true;

    /// <summary>Checks the request before the menu is touched: what a capture run needs beside the names.</summary>
    private static bool BarWindowsRun(bool steamwoven, Action<bool, string> require)
    {
        if (ChosenBarWindows() is null) return false;
        require(steamwoven && System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 }, $"{BarWindowsVariable} needs ARC_AREA_BAR_STEAMWOVEN=1, ARC_AREA_BAR_CAPTURE=PREFIX and ARC_HD_PACK");
        var others = SteamwovenVariants().Select(variant => variant.Name).Where(name => name is not ("column" or "kit" or "legacy")).ToArray();
        require(others.Length == 0, $"{BarWindowsVariable} goes with the variants column, kit and legacy, not {string.Join(", ", others)} (they are captures of their own)");
        return true;
    }

    /// <summary>The kit variant's part of a capture run: the chosen windows over the kit that the full variant writes (ARC_STEAMWOVEN_KIT_LOOK lays the real parts in it).</summary>
    private async Task CaptureKitWindowsAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var root = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-windows-");
        var written = new HashSet<SteamwovenStep>();
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                var plan = SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted);
                require(plan is not null, $"[kit {size.X}x{size.Y}] the layout is supported");
                if (written.Add(plan!.Layout.Step)) WriteSyntheticKitSet(root, plan.Layout.Step);
                SteamwovenKitStore.UseRoot(root);
                await EnterSteamwovenSizeAsync(panel, window, size, frames, require);
                var tag = $"kit-{size.X}x{size.Y}";
                require(panel._plan is { } drawn && drawn.Layout == plan.Layout && panel.KitForSelfTest() is { Top: not null, Bottom: not null }, $"[{tag}] both strips are drawn from the kit by the column plan");
                if (!ChosenBarWindows()!.SequenceEqual(["items"])) await CheckKitWindowBackgroundsAsync(panel, panel._plan!, tag, frames, require, kit: true);
                if (BarWindowWanted("items")) await CaptureItemWindowsAsync(tag, frames, require);
                if (BarWindowWanted("loot")) await CheckKitLootWindowAsync(tag, panel, root, frames, require, size);
                if (BarWindowWanted("barter")) await CaptureKitBarterAsync(tag, size, panel, frames, require);
                if (BarWindowWanted("map")) await CheckKitWorldMapAsync(tag, panel._plan!, panel, frames, require, null, () => SteamwovenKitStore.UseRoot(root), size);
                if (BarWindowWanted("reading")) await CheckKitReadingAsync(panel, panel._plan!, tag, frames, require);
            }
            if (BarWindowWanted("items")) await CheckItemPicturesOverSizesAsync(panel, window, frames, require);
        }
        finally
        {
            SteamwovenKitStore.ClearOverride();
            panel.Relayout();
            await frames(3);
            try { System.IO.Directory.Delete(root, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-DEV-5929 synthetic kit not removed: " + root); }
        }
    }

    private async Task EnterSteamwovenSizeAsync(AreaGameBarPanel panel, Window window, Vector2I size, Func<int, Task> frames, Action<bool, string> require)
    {
        window.ContentScaleSize = size;
        await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
        for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
        require((Vector2I)window.GetVisibleRect().Size == size, $"the viewport is {size}, got {window.GetVisibleRect().Size}");
        panel.Relayout();
        await WaitFramesResampledAsync(frames);
        await frames(3);
    }

    private async Task CaptureKitBarterAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
        var barter = SteamwovenBarter();
        require(barter is not null, $"[{tag}] the map has a trading NPC for the barter window");
        OpenBarterWindow(barter!);
        await frames(6);
        await WaitFramesResampledAsync(frames);
        var frame = _barterPanel?._area;
        require(BarterOpen && _barterPanel is { KitState.InZone: true } && frame is { KitBackdrop: not null, BarterLook: true }, $"[{tag}] the open barter window takes the kit background");
        await CaptureHudAsync("steamwoven-" + tag + "-barter-window", frames);
        await CheckKitHeroDollAsync("barter", tag, frame!, frames, require);
        await CheckKitPartnerDollAsync("barter", barter: true, tag, frame!, frames, require);
        await CaptureBarterCycleStatesAsync(tag, frames, require);
        await CheckKitOvalBoxesAsync("barter", tag, size, panel, frame!, frames, require, kitFaces: true);
        CloseBarterByPlayer();
        await frames(3);
    }
}
