using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // As many frames as the sweep of the copies of earlier sizes waits at rest, and some more (HdFramePlaces).
    private const int ItemCopySweepFrames = 40;

    /// <summary>With the inventory open the window goes twice through four sizes, then through one a frame as under a dragged edge, the window opened anew on the way: no item picture may show the original while the HD
    /// one for the new size is made, and a size met again at rest keeps no more bytes than the first time. (ARC-UI-6513)</summary>
    private async Task CheckItemPicturesOverSizesAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        Vector2I[] sizes = [new(2560, 1440), new(1920, 1080), new(1600, 1200), new(1024, 768)];
        var saved = (Vector2I)window.GetVisibleRect().Size;
        await EnterSteamwovenSizeAsync(panel, window, sizes[^1], frames, require);
        OpenInventory();
        await frames(6);
        await WaitFramesResampledAsync(frames);
        await frames(ItemCopySweepFrames);
        require(InventoryOpen, "the inventory is open for the change of the size");
        var originals = ItemPictures.OriginalDraws;
        var kept = new Dictionary<Vector2I, long>();
        for (var round = 0; round < 2; round++)
            foreach (var size in sizes)
            {
                await EnterSteamwovenSizeAsync(panel, window, size, frames, require);
                await frames(ItemCopySweepFrames);
                var bytes = ItemPictures.Bytes;
                GD.Print($"ARC-UI-6513 item pictures to {size.X}x{size.Y}: {ItemPictures.OriginalDraws - originals} draws of the original, kept {bytes / 1024} KB");
                require(ItemPictures.OriginalDraws == originals, $"to {size}: {ItemPictures.OriginalDraws - originals} draws of an original picture while its HD one was made");
                require(kept.TryAdd(size, bytes) || bytes <= kept[size], $"at {size} {bytes} bytes of item pictures are kept, {kept[size]} the first time");
            }
        for (var width = 2560; width >= 1024; width -= 96)
        {
            window.ContentScaleSize = window.Size = new(width, width * 9 / 16);
            if (width / 96 % 4 == 0) { EndInventory(); OpenInventory(); }
            await frames(1);
        }
        await WaitFramesResampledAsync(frames);
        await frames(ItemCopySweepFrames);
        GD.Print($"ARC-UI-6513 item pictures after a drag: {ItemPictures.OriginalDraws - originals} draws of the original, kept {ItemPictures.Bytes / 1024} KB");
        require(ItemPictures.OriginalDraws == originals, $"a dragged edge: {ItemPictures.OriginalDraws - originals} draws of an original picture while its HD one was made");
        EndInventory();
        await EnterSteamwovenSizeAsync(panel, window, saved, frames, require);
    }
}
