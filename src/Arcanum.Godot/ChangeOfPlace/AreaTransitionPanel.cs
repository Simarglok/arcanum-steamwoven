using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-DEV-204 (B16): the black veil and the load indicator of a change of place over the whole screen (<see cref="AreaTransitionScreen"/>).
/// The veil is black at the screen's alpha; the indicator is the original's clock (<c>loadindicator.art</c>) in the top-right corner of the
/// game view window while a map loads. It takes the mouse while it shows: the original's change is modal.
/// </summary>
public partial class AreaTransitionPanel : CanvasLayer
{
    private ColorRect _veil = null!;
    internal TextureRect _clock = null!;
    private AreaSaveLoadingTextView _loadingText = null!;
    private TextureRect _still = null!;
    private Texture2D[] _frames = [];
    private Texture2D? _watch;
    private AtlasTexture[] _watchFrames = [];
    internal int _framesPerSecond;
    private (Vector2 Size, bool Steamwoven, int Width, int Height) _clockPlace;

    /// <summary>The veil's alpha as drawn (for the self-test).</summary>
    public float VeilAlpha => _veil.Color.A;

    /// <summary>The clock frame drawn, or -1 when the clock is not shown.</summary>
    public int ClockFrame { get; private set; } = -1;

    /// <summary>True when the clock art was read (its frames are drawn).</summary>
    public bool HasClockArt => _frames.Length > 0;

    /// <summary>ARC-UI-3503: the saved game's loading line (for the self-test).</summary>
    public AreaSaveLoadingTextView LoadingText => _loadingText;

    /// <summary>ARC-UI-3503: true while the standing frame of a load window shows (for the self-test).</summary>
    public bool StillShown => _still.Visible;

    public override void _Ready()
    {
        Layer = 8;
        Visible = false;
        _veil = new ColorRect { Name = "TransitionVeil", Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        _veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_veil);
        _still = new TextureRect
        {
            Name = "LoadWindowStill", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        _still.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_still);
        _clock = new TextureRect
        {
            Name = "LoadIndicator", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        AddChild(_clock);
        _loadingText = new AreaSaveLoadingTextView { Name = "SaveLoadingText", Visible = false };
        AddChild(_loadingText);
    }

    /// <summary>ARC-UI-3503: the frame that stands while a load window's save loads; null (a headless run) leaves the screen black.</summary>
    public void SetStill(Image? frame) => ReplaceStill(frame is null || frame.IsEmpty() ? null : ImageTexture.CreateFromImage(frame));

    // A window-sized texture: freed at once, the garbage collector does not see its native size.
    private void ReplaceStill(Texture2D? next)
    {
        var old = _still.Texture;
        _still.Texture = next;
        old?.Dispose();
    }

    /// <summary>ARC-UI-3503: gives the panel the saved game's loading line and its font (null: no line is drawn).</summary>
    public void SetLoadingText(AreaArtFontFace? face, string text) => _loadingText.SetContent(face, text);

    /// <summary>Gives the panel the clock's frames (art 601; with the Steamwoven look on the kit's watch is drawn for them, <see cref="KitGauges.WatchArt"/>) and their rate; none draws a black screen without the clock.</summary>
    public void SetClock(IReadOnlyList<AreaInterfaceFrame> frames, int framesPerSecond)
    {
        _framesPerSecond = framesPerSecond;
        _frames = [.. frames.Where(frame => frame.Width > 0 && frame.Height > 0 && frame.Rgba.Length == frame.Width * frame.Height * 4)
            .Select(InterfaceHd.Texture)];
    }

    /// <summary>Draws <paramref name="screen"/>: the veil at its alpha, the clock at its frame in the top-right corner of the game view window.</summary>
    public void Apply(AreaTransitionScreen screen)
    {
        Visible = screen.Covering;
        _veil.Color = new Color(0, 0, 0, (float)screen.Alpha);
        var still = screen.Picture == AreaLoadPicture.FrozenWindow && _still.Texture is not null;
        _still.Visible = still;
        // The standing frame is let go with the load window's load.
        if (screen.Picture != AreaLoadPicture.FrozenWindow && _still.Texture is not null) ReplaceStill(null);
        var text = screen.Picture == AreaLoadPicture.SavedGameText;
        // Fitted on every draw: the window may change size while the load runs.
        if (text) _loadingText.Fit(GetViewport().GetVisibleRect().Size);
        _loadingText.Visible = text;
        var clockShown = screen.IndicatorShown && _frames.Length > 0;
        _clock.Visible = clockShown;
        ClockFrame = -1;
        if (!clockShown)
        {
            // The kit's sheet is let go with the clock.
            (_clock.Texture, _watch, _watchFrames) = (null, null, []);
            return;
        }
        ClockFrame = screen.IndicatorFrame(_frames.Length, _framesPerSecond);
        var texture = _frames[ClockFrame];
        _clock.Texture = WatchFrame(ClockFrame) ?? texture;
        PlaceClock(GetViewport().GetVisibleRect().Size, texture.GetWidth(), texture.GetHeight());
    }

    // The kit's picture of the frame: its cell of the one part that holds them all.
    private AtlasTexture? WatchFrame(int frame)
    {
        if (_frames.Length != KitGauges.WatchFrames || AreaKitGauges.Texture(KitGauges.WatchArt, GetViewport().GetVisibleRect().Size) is not { } watch) return null;
        if (watch != _watch)
        {
            _watch = watch;
            var cell = watch.GetSize() / new Vector2(KitGauges.WatchColumns, KitGauges.WatchFrames / KitGauges.WatchColumns);
            _watchFrames = [.. Enumerable.Range(0, KitGauges.WatchFrames).Select(n => new AtlasTexture { Atlas = watch, Region = new Rect2(new Vector2(n % KitGauges.WatchColumns, n / KitGauges.WatchColumns) * cell, cell), FilterClip = true })];
        }
        return _watchFrames[frame];
    }

    // ARC-UI-3504: the original's place in the top-right corner of the game view window, under the top strip, at the interface's scale. The
    // original 800 × 600 screen is the one the bars stand on (the Steamwoven strips' screen, else the centred whole-factor screen), whether
    // or not the bars show. Worked out again only when the window, the look or the art's size changes.
    private void PlaceClock(Vector2 size, int artWidth, int artHeight)
    {
        var steamwoven = AreaGameBarPanel.SteamwovenOn;
        if (_clockPlace == (size, steamwoven, artWidth, artHeight)) return;
        _clockPlace = (size, steamwoven, artWidth, artHeight);
        var factor = AreaGameBarPanel.ScreenFactor(size);
        var (left, top, scale) = steamwoven && SteamwovenHud.Plan((int)size.X, (int)size.Y) is { } plan
            ? (plan.StripLeft, plan.TopStripY, plan.StripScale)
            : ((double)AreaGameBarPanel.ScreenLeft(size, factor), 0d, (double)factor);
        var rect = AreaTransitionScreen.IndicatorRect(left, top, scale, artWidth, artHeight);
        _clock.TextureFilter = steamwoven ? CanvasItem.TextureFilterEnum.Linear : CanvasItem.TextureFilterEnum.Nearest;
        _clock.Position = new Vector2((float)rect.X, (float)rect.Y);
        _clock.Size = new Vector2((float)rect.Width, (float)rect.Height);
    }
}
