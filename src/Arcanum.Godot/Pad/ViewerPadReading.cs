using Arcanum.Presentation.Pad;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The open document for its page on the pad. Every order goes to the window of the reading, as a click on its buttons does.</summary>
internal sealed class ViewerPadReading(ViewerPad pad, IViewerPadPagesHost client) : IPadReadingPort
{
    private AreaReadingPanel? Open => client.Reading is { IsOpen: true } panel ? panel : null;

    public AreaReadingView? View => Open?.View;
    public object? Opened => Open?.Opened;
    // A thing without a name has a label of its type in brackets, which is no title.
    public string Title => Open is { ByScript: false } panel && !panel.Title.StartsWith('[') ? panel.Title : string.Empty;
    public bool FromBag => Open is { FromBag: true };
    public int Fillers => Open is { ArtMode: true } panel ? panel.ArtView.Fillers : AreaReading.NewspaperFillerShown;
    public bool CanTurn(int by) => Open is { } panel && (panel.ArtMode ? by < 0 ? panel.ArtView.HasPrevious : panel.ArtView.HasNext : panel.View is { } view && (by < 0 ? view.HasPrevious : view.HasNext));
    public void Turn(int by) => Open?.PressPage(by);
    public void Close() => Open?.PressClose();
    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
}
