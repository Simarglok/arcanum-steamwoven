using Arcanum.TerrainViewer.Core;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-UI-3740 (ledger IB7, IB9-IB11): while F10 has hidden the interface bar, a message the log draws goes to the compact popup
// (AreaMessagePopup holds when; AreaMessagePopupView draws it).
public partial class TerrainViewerApp
{
    private readonly AreaMessagePopup _messagePopup = new();
    private AreaMessagePopupView? _messagePopupView;
    private AreaGameBarContent? _messagePopupArt;

    /// <summary>The bar is hidden by F10 in an area session with no screen of its own over it (the main menu shows the bar, 0x541590).</summary>
    private bool MessagePopupBarHidden => _areaSession is not null && _readyMode == TerrainViewerMode.Area && _interfaceWindows.Bar.Hidden
        && !MainMenuOpen && !SaveListOpen && !PaletteOpen && (!ViewerAutomatedStorage.Automated || _gameBarForSelfTest);

    /// <summary>An entry the log has just drawn (0x5529C0 and the text draw 0x550A10 test the hidden bar and draw into the popup).</summary>
    private void DrawMessagePopup(AreaMessageEntry entry)
    {
        _messagePopup.Draw(entry, MessageLogNow, MessagePopupBarHidden, ConversationOpen);
        if (_messagePopup.Entry is null) { SyncMessagePopup(); return; }
        if (_messagePopupView is null) { _messagePopupView = new AreaMessagePopupView(); AddChild(_messagePopupView); }
        var view = _messagePopupView.Message;
        if (!ReferenceEquals(_messagePopupArt, _gameBarContent) || _messagePopupArt is null)
        {
            _messagePopupArt = _gameBarContent;
            view.Bind(_messageLog, _gameBarContent is { } content ? GameBarTextures(content) : new Dictionary<int, Godot.Texture2D[]>());
        }
        view.SetFonts(TextFonts());
        view.Render();
        _messagePopupView.Visible = true;
    }

    /// <summary>Per frame, and at F10: takes the popup away when its time is up, the bar is back or a dialog runs.</summary>
    private void SyncMessagePopup()
    {
        _messagePopup.Step(_messageLog.Shown, MessageLogNow, MessagePopupBarHidden, ConversationOpen);
        if (_messagePopup.Entry is null && _messagePopupView is { Visible: true } view) view.Visible = false;
    }
}
