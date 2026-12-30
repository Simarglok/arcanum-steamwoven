using Arcanum.Presentation;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-UI-3740 (ledger IB7, IB9-IB11): while F10 has hidden the interface bar, a message the log draws goes to the compact popup
// (AreaMessagePopup holds when; AreaMessagePopupView draws it).
public partial class TerrainViewerApp
{
    private protected readonly AreaMessagePopup _messagePopup = new();
    private protected AreaMessagePopupView? _messagePopupView;
    private AreaGameBarContent? _messagePopupArt;

    /// <summary>The bar is hidden by F10 in an area session with no screen of its own over it (the main menu shows the bar, 0x541590).</summary>
    private bool MessagePopupBarHidden => _areaSession is not null && _readyMode == TerrainViewerMode.Area && _interfaceWindows.Bar.Hidden && !_pad.Hud.HasScreen
        && !MainMenuOpen && !SaveListOpen && !PaletteOpen && (!ViewerAutomatedStorage.Automated || _gameBarForSelfTest);

    /// <summary>An entry the log has just drawn: over a hidden bar it goes to the popup.</summary>
    private protected void DrawMessagePopup(AreaMessageEntry entry)
    {
        _messagePopup.Draw(entry, MessageLogNow, MessagePopupBarHidden, ConversationOpen);
        RenderMessagePopup();
    }

    /// <summary>ARC-UI-3912: a pane's hover text the log has just taken: over a hidden bar it goes to the popup.</summary>
    private void DrawMessagePopupPane()
    {
        if (_messageLog.PaneName is not { } pane) return;
        _messagePopup.DrawPaneName(pane, MessageLogNow, MessagePopupBarHidden, ConversationOpen);
        RenderMessagePopup();
    }

    private void RenderMessagePopup()
    {
        if (!_messagePopup.Up) { SyncMessagePopup(); return; }
        var popup = EnsureMessagePopupView();
        if (!ReferenceEquals(_messagePopupArt, _gameBarContent) || _messagePopupArt is null)
        {
            _messagePopupArt = _gameBarContent;
            popup.Message.Bind(_messageLog, _gameBarContent is { } content ? GameBarTextures(content) : new Dictionary<int, Godot.Texture2D[]>());
        }
        popup.Message.SetFonts(TextFonts());
        popup.Bars.SetFont(TextFonts()?.Text);
        popup.Redraw(_messagePopup.Entry);
        popup.Visible = true;
    }

    private AreaMessagePopupView EnsureMessagePopupView()
    {
        if (_messagePopupView is null) { _messagePopupView = new AreaMessagePopupView(); AddChild(_messagePopupView); }
        return _messagePopupView;
    }

    /// <summary>ARC-UI-3912 (ledger IB17): the visible popup takes the pointer over its rectangle, so a pointer there leaves the hover as it
    /// was.</summary>
    private bool MessagePopupCovers(Godot.Vector2 screen) => MessagePopupBarHidden && _messagePopup.Up
        && _messagePopupView is { Visible: true } popup && popup.RectForSelfTest.HasPoint(screen);

    /// <summary>Per frame, and at F10: takes the popup away when its time is up, the bar is back or a dialog runs.</summary>
    private protected void SyncMessagePopup()
    {
        _messagePopup.Step(_messageLog.Shown, MessageLogNow, MessagePopupBarHidden, ConversationOpen, _messageLog.PaneName);
        if (!_messagePopup.Up && _messagePopupView is { Visible: true } view) view.Visible = false;
    }
}
