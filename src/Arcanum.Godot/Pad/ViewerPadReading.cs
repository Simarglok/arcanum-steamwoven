using System.Globalization;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The open document for its page on the pad. Every order goes to the window of the reading, as a click on its buttons does.</summary>
internal sealed class ViewerPadReading(ViewerPad pad, IViewerPadPagesHost client) : IPadReadingPort
{
    private const string Picture = "writing:";

    /// <summary>The picture a name of <see cref="PictureOf"/> stands for; null for every other name.</summary>
    public static Texture2D? Pictured(string name, AreaReadingPanel? panel) =>
        name.StartsWith(Picture, StringComparison.Ordinal) ? panel?.ArtView.Picture?.Invoke(int.Parse(name.AsSpan(Picture.Length), CultureInfo.InvariantCulture))?.FirstOrDefault() : null;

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
    public string? PictureOf(int art) => Open?.ArtView.Picture?.Invoke(art) is { Length: > 0 } ? Picture + art.ToString(CultureInfo.InvariantCulture) : null;
    public double Measure(string text, double size, PadLetter letter) => pad.EnsureCanvas().MeasureLetters(text, size, letter);
    public double Seconds => pad.ControllerNow;
    // One choice for all that moves in the interface of the pad.
    public FightMarksMotion Motion => pad.Hud.Marks().Motion;
    public PadLook Look => pad.Look;
}
