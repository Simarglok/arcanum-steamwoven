using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-1884: the original's quantity pane (bar mode 9, ledger QW3, QW3a) in the bottom strip while the quantity window asks (interface mode 13, ARC-UI-029): the
// mode's background art 298, the five buttons (All, up, down, Accept, Cancel), the kind's icon (an item art of place 2) and the count in the roller font. The
// window's logic is the inventory panel's (QuantityBar, Accept, Cancel); the pane shows its count; up and down act on the press and its repeats (ARC-UI-5598), the rest on a release over the button.
// Without the pane's art the diagnostic row of the inventory panel stays the question, on the bottom strip's message window (ARC-UI-2615); without the bars it stays above the window's frame.
public partial class TerrainViewerApp
{
    /// <summary>ARC-UI-3343: both windows that can hold the question; the asking one shows the pane.</summary>
    private IEnumerable<IAreaQuantityHost> QuantityHosts => new IAreaQuantityHost?[] { _inventoryPanel, _barterPanel }.OfType<IAreaQuantityHost>();

    private protected AreaQuantityPaneView? _quantityPaneView;
    private (object? Art, object? Font)? _quantityPaneShown;
    private (object? Move, object? Icons)? _quantityIconKey;
    private Texture2D? _quantityIcon;
    private protected bool _quantityPaneHiddenForCapture;
    private protected PanelContainer? _quantityRowHost;
    private protected int _quantityPanePressesForSelfTest;

    /// <summary>Per frame while the bars show (after the hotkey bar, whose art the pane shares): the pane over the bottom strip while the quantity window asks and its
    /// background art read; it follows the window's count.</summary>
    private void SyncQuantityPane()
    {
        if (_gameBarPanel is null) return;
        if (_quantityPaneView is null)
        {
            _quantityPaneView = new AreaQuantityPaneView { Visible = false };
            // Over the message window and the other parts of the strip: the original's mode draws its background over the window's place.
            _gameBarPanel.AddPart(AreaBarStrip.Bottom, _quantityPaneView);
            _quantityPaneView.ButtonPressed += QuantityPanePressed;
            _quantityPaneView.ButtonReleased += QuantityPaneReleased;
        }
        // The pane takes the question from the diagnostic row only when all of it can be drawn and clicked: the background, the five buttons and the count's font.
        var font = TextFonts()?.Roller;
        var asking = AskingQuantityHost;
        var shown = asking is { Quantity: not null } && font is not null && Art(QuantityPaneRules.BackgroundArt) is not null
            && QuantityPaneRules.Buttons.All(button => Art(button.Art) is { Length: > 0 }) && !_quantityPaneHiddenForCapture;
        if (_quantityPaneView.Visible != shown) _quantityPaneView.Visible = shown;
        SyncQuantityRowHost(shown);
        foreach (var host in QuantityHosts) host.HideQuantityRow(shown && ReferenceEquals(host, asking));
        if (!shown || asking?.Quantity is not { } bar) return;
        var stamp = ((object?)_hotkeyBarArt, (object?)font);
        if (_quantityPaneShown != stamp)
        {
            _quantityPaneShown = stamp;
            _quantityPaneView.Bind(new(First(Art(QuantityPaneRules.BackgroundArt)), [.. QuantityPaneRules.Buttons.Select(button => Art(button.Art))], font));
        }
        _quantityPaneView.SetState(bar.Count, QuantityIcon());
    }

    /// <summary>ARC-UI-2615: while the quantity window asks, the diagnostic row stands on the bottom strip's message window (made with the pane, so over it), on a black ground; under the original's pane it is
    /// kept, unseen, for the keyboard and the pad.</summary>
    private void SyncQuantityRowHost(bool paneShown)
    {
        if (_quantityRowHost is null)
        {
            var (x, y, width, height) = AreaMessageLayout.Window;
            _quantityRowHost = new PanelContainer { Name = "QuantityRowHost", Position = new(x, y - AreaGameBarLayout.BottomTop), Size = new(width, height), Visible = false };
            _quantityRowHost.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Colors.Black });
            _gameBarPanel!.AddPart(AreaBarStrip.Bottom, _quantityRowHost);
        }
        var holder = AskingQuantityHost is { IsOpen: true, Quantity: not null } open ? open : null;
        var asking = holder is not null;
        _quantityRowHost.Visible = asking;
        // Both rows wait here, hidden, from before the question: a row shown inside its window first moved the whole window for a frame.
        foreach (var host in QuantityHosts) host.HostQuantityRow(_quantityRowHost);
        // ARC-UI-3136: as the panel it left, the row is unseen in a player's run whose window could only draw the diagnostic look.
        var unseen = paneShown || holder is AreaInventoryPanel { ArtMode: false } or AreaBarterPanel { ArtMode: false } && !AreaFallbackLook.Allowed;
        _quantityRowHost.Modulate = unseen ? new Color(1, 1, 1, 0) : Colors.White;
        _quantityRowHost.MouseFilter = paneShown ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
    }

    /// <summary>The bars went away or the question ended: no pane is drawn and the diagnostic row is back in its window.</summary>
    private void HideQuantityPane()
    {
        if (_quantityPaneView is not null) _quantityPaneView.Visible = false;
        if (_quantityRowHost is not null)
        {
            foreach (var host in QuantityHosts) host.HostQuantityRow(null);
            _quantityRowHost.Visible = false;
        }
        foreach (var host in QuantityHosts) host.HideQuantityRow(false);
    }

    // The kind's icon (0x551210): gold, or an ammunition type 0..3 (the type of the stack's line); an item art of place 2 read through the content stack.
    private Texture2D? QuantityIcon()
    {
        if (_quantityMove is not { } move || _hotkeyItemIcons is not { } icons) return null;
        var key = ((object?)move, (object?)icons);
        if (_quantityIconKey == key) return _quantityIcon;
        _quantityIcon = null;
        uint? aid = null;
        if (move.Kind.Type == SessionItemType.Gold) aid = QuantityPaneRules.IconArtId(true, 0);
        else if (move.Kind.Type == SessionItemType.Ammo)
        {
            int? ammoType = move.AmmoType;
            if (move.BarterSell is null)
            {
                var view = InventoryView(move.Holder);
                var line = view.Loot.Concat(view.Pc).FirstOrDefault(l => l.Entity == move.Item);
                // A line that does not read yet is looked for again next frame; a type the pane leaves unset (4, 5) stays unset.
                if (line is null) return null;
                ammoType = line.StackAmmoType;
            }
            if (ammoType is { } type) aid = QuantityPaneRules.IconArtId(false, type);
        }
        _quantityIconKey = key;
        if (aid is { } id)
        {
            var (frame, detail) = icons.PaperFrame(id);
            GD.Print($"ARC-UI-1884 quantity icon aid=0x{id:X8} {(frame is null ? "not read" : $"{frame.Width}x{frame.Height}")} {detail}");
            if (frame is not null) _quantityIcon = ItemPictures.Texture(frame);
        }
        return _quantityIcon;
    }

    /// <summary>ARC-UI-5598 (ledger CHW29): a press on a button, and each repeat while it is held: the press sound, and up and down count by one (at 0 and at the largest count nothing changes).</summary>
    private protected void QuantityPanePressed(QuantityPaneAction action)
    {
        PlayBarSound(AreaGameBarLayout.PressSound, "quantity pane button");
        if (action is not (QuantityPaneAction.Up or QuantityPaneAction.Down) || AnotherHasTheTurn || AskingQuantityHost is not { Asking: true } panel) return;
        CountQuantityPanePress(action);
        panel.PressQuantity(action == QuantityPaneAction.Up ? QuantityAction.Up : QuantityAction.Down);
    }

    private void CountQuantityPanePress(QuantityPaneAction action)
    {
        _quantityPanePressesForSelfTest++;
        GD.Print($"ARC-UI-1884 quantity-pane button={action}");
    }

    /// <summary>A release over a button: All, Accept and Cancel act now, the same as the diagnostic row's button; up and down only sound.</summary>
    private protected void QuantityPaneReleased(QuantityPaneAction action, bool over)
    {
        if (!over || AskingQuantityHost is not { Asking: true } panel) return;
        PlayBarSound(AreaGameBarLayout.ReleaseSound, "quantity pane button");
        if (action is QuantityPaneAction.Up or QuantityPaneAction.Down || AnotherHasTheTurn) return; // GB12
        CountQuantityPanePress(action);
        switch (action)
        {
            case QuantityPaneAction.All: panel.PressQuantity(QuantityAction.All); break;
            case QuantityPaneAction.Accept: panel.AcceptQuantity(); break;
            case QuantityPaneAction.Cancel: panel.CancelQuantity(); break;
        }
    }
}
