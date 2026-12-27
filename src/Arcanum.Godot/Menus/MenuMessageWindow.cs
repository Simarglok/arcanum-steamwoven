using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The bottom message window under a menu window: the game bar's message view on the 800 × 600 screen of its parent, at the
/// bottom strip's origin, with the one rule of what it shows there (<see cref="AreaMenuMessages"/>). The parent's scale is its scale
/// (ARC-UI-6132).</summary>
internal sealed partial class MenuMessageWindow : Control
{
    private readonly AreaMenuMessages _messages = new();
    internal readonly AreaMessageLogView _view = new();
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaDeviceScale? _scale;
    private bool _claimed;

    public MenuMessageWindow()
    {
        Position = new Vector2(0, AreaGameBarLayout.BottomTop);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_view);
        _hole = new Control { Name = "PaneHole", Position = new(HoleLeft, 0), Size = new(HoleWidth, AreaGameBarLayout.BottomHeight), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_hole);
        PanePlace = new Control { Name = "PanePlace", Position = new(-HoleLeft, 0), Size = new(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight), MouseFilter = MouseFilterEnum.Ignore };
        _hole.AddChild(PanePlace);
        SetArt(_art);
    }

    // The menu's strips stand over the bar's bottom window and leave this hole in it (ledger MW32).
    private const int HoleLeft = 200, HoleWidth = 400;

    private readonly Control _hole;

    /// <summary>The bottom strip's own coordinates for a pane in the message window's place. Over the original's strips it is cut to their hole; the kit's strip is drawn for the whole pane.</summary>
    internal Control PanePlace { get; }

    /// <summary>The kit's bottom strip under the window holds the frame already, so the view draws none over it.</summary>
    public Func<bool>? KitFrame { get; init; }

    public AreaMessageLog Log => _messages.Log;

    /// <summary>The background and the entries' icons, by art number.</summary>
    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art)
    {
        Release();
        _art = art;
        _view.Bind(Log, art);
    }

    // With the HD layout the menu's plate has its own scale, not the game bar's: the frame and the icons are painted at it, or they are blurred.
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        var below = KitFrame?.Invoke() == true;
        _hole.ClipContents = !below;
        // The pane takes the bar's bottom window from the message: beside the hole nothing of the message shows.
        _view.Visible = below || !PanePlace.GetChildren().OfType<Control>().Any(pane => pane.Visible);
        if (_view._kit.FrameBelow != below) { _view._kit.FrameBelow = below; _view.Render(); }
        if (AreaGameBarPanel.TwoStripScreen(GetViewportRect().Size) is null) { Release(); return; }
        _scale ??= new(this);
        if (!_claimed) { _scale.Claim(_art.Values.SelectMany(frames => frames)); _claimed = true; }
        _scale.RedrawIfScaleChanged();
    }

    public override void _Draw()
    {
        _view._background.QueueRedraw();
        _view._icon.QueueRedraw();
    }

    public override void _ExitTree() => Release();

    private void Release()
    {
        if (!_claimed) return;
        _scale!.Release();
        _claimed = false;
        QueueRedraw();
    }

    public void SetFonts(AreaTextFonts? fonts) => _view.SetFonts(fonts);

    /// <summary>The menu window over it, null when it hides the message window.</summary>
    public void StandUnder(object? window) { Visible = window is not null; _messages.Show(window); _view.Render(); }

    public void Reset() { _messages.Reset(); _view.Render(); }

    public void Point(AreaMainMenuTexts texts, int? hint, long now) { if (_messages.Point(texts, hint, now)) _view.Render(); }

    public void Write(string text) { _messages.Write(text); _view.Render(); }

    /// <summary>Posts an entry of the editor or the shop; the sound its drawing plays, or null. Nothing while the window does not show.</summary>
    public int? Post(AreaMessageEntry entry, long now)
    {
        if (!IsVisibleInTree()) return null;
        var post = Log.Post(entry, now);
        _view.Render();
        return post.Sound;
    }

    /// <summary>The text area goes black and the history stays (ledger ML10).</summary>
    public void Blank() { Log.Blank(); _view.Render(); }
}
