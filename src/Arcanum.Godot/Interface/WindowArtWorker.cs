// smoke zones: as src/Arcanum.Godot/Interface/TerrainViewerWindowArtWarm.cs
using System.Diagnostics;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What a worker thread reads of the windows' art ahead of their first opening, and which arts each window's look turns into textures.</summary>
internal static class WindowArtWorker
{
    /// <summary>The windows' art content of one module, each read once by whoever asks first (the warm-up's worker or the window's opening).</summary>
    internal sealed record Slots(string Module, Lazy<AreaInventoryArtContent> Inventory, Lazy<AreaCharacterSheetArtContent> Sheet, Lazy<AreaLogbookArtContent> Logbook);

    /// <summary>What a worker step did: the frames it prepared HD images for (to drop what no texture took) and its timings.</summary>
    internal sealed record Result(IReadOnlyList<AreaInterfaceFrame> Frames, double ContentMilliseconds, double HdMilliseconds, int HdPrepared);

    /// <summary>The arts the sheet look turns into textures: the window's own, without its bitmap fonts (those stay frames).</summary>
    internal static IEnumerable<AreaInterfaceArtLoad> SheetLoads(AreaCharacterSheetArtContent content) =>
        AreaCharacterSheetArtLayout.AllArtNumbers.Where(number => content.Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready
                && load.Frames.Count > 0 && number is not (AreaCharacterSheetArtLayout.LabelFontArt or AreaCharacterSheetArtLayout.FlareFontArt or AreaCharacterSheetArtLayout.CloisterFontArt
                    or AreaCharacterSheetPagesLayout.IconsFontArt or AreaCharacterSheetPagesLayout.NickFontArt or AreaCharacterSheetPagesLayout.GarmondFontArt
                    or AreaCharacterSheetSpellsLayout.LevelFontArt))
            .Select(number => content.Art[number]);

    /// <summary>The arts the inventory look turns into textures: those that read, each by its first frame (the buttons' by every frame, ARC-UI-3370).</summary>
    internal static IEnumerable<AreaInterfaceArtLoad> InventoryLoads(AreaInventoryArtContent content) =>
        content.Art.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready && load.Frames.Count > 0);

    /// <summary>The arts the logbook look turns into textures: those that read, every frame.</summary>
    internal static IEnumerable<AreaInterfaceArtLoad> LogbookLoads(AreaLogbookArtContent content) =>
        content.Art.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready && load.Frames.Count > 0);

    /// <summary>The worker side of a step: reads the window's art, then resolves its HD frames when <paramref name="hdPack"/> is given.</summary>
    internal static Result Read(Slots slots, int step, HdPack? hdPack)
    {
        var started = Stopwatch.GetTimestamp();
        IEnumerable<(AreaInterfaceFrame Frame, bool Premultiplied)> frames;
        switch (step)
        {
            case 0:
                var inventory = slots.Inventory.Value;
                frames = inventory.ArtReady ? InventoryLoads(inventory).SelectMany(load => (Arcanum.World.AreaArtButtonFrames.ButtonArts.Contains(load.Number) ? load.Frames : load.Frames.Take(1)).Select(frame => (frame, false))) : [];
                break;
            case 1:
                var sheet = slots.Sheet.Value;
                frames = sheet.ArtReady ? SheetLoads(sheet).SelectMany(load => load.Frames.Select(frame => (frame, true))) : [];
                break;
            default:
                var logbook = slots.Logbook.Value;
                frames = logbook.ArtReady ? LogbookLoads(logbook).SelectMany(load => load.Frames.Select(frame => (frame, true))) : [];
                break;
        }
        var list = frames.ToArray();
        var content = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var hdStarted = Stopwatch.GetTimestamp();
        var prepared = hdPack is null ? 0 : InterfaceHd.Prepare(list, hdPack, Math.Max(1, System.Environment.ProcessorCount / 2));
        return new([.. list.Select(entry => entry.Frame)], content, Stopwatch.GetElapsedTime(hdStarted).TotalMilliseconds, prepared);
    }
}
