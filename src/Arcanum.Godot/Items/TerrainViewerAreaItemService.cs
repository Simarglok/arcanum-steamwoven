using Arcanum.Data.Combat;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-1731, ARC-UI-1765: the item identify window (the dialog reply `ii`) and the item repair window (`ri`) of the session's hero in the area (exterior, cave and map mode; contract
// docs/world/item-service-runtime.md). The reply ends the talk (ledger WN1, WN2) and the window opens with the speaker as the service's NPC once nothing else owns input, as the barter
// window does: the inventory window's modes 5 and 6 on the interface mode stack, in the original look, with a diagnostic list behind the switch and when the art does not read. The resting
// pointer and the clicks run through the model (AreaItemService); Escape, a controller cancel or the button closes it, and the talk does not resume.
public partial class TerrainViewerApp
{
    private protected AreaItemServicePanel? _servicePanel;
    private AreaItemService? _itemService;
    private ObjectMark? _serviceSession;
    private InterfaceMode? _serviceMode;
    private long _serviceRevision = -1;
    private protected string? _serviceStatus;
    // The session and talk host whose ii or ri reply asked for the window, the window kind and the speaker (entity, index); a replaced session drops it.
    private (ObjectMark Session, AreaConversationHost Host, DialogWindowKind Window, string Entity, int Speaker)? _servicePending;
    private protected bool ItemServiceOpen => WindowOpen(InterfaceMode.InventoryKind5) || WindowOpen(InterfaceMode.InventoryKind6);
    private bool ItemServiceActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    private static InterfaceMode ServiceMode(ItemServiceKind kind) => kind == ItemServiceKind.Identify ? InterfaceMode.InventoryKind5 : InterfaceMode.InventoryKind6;

    /// <summary>An `ii` or `ri` reply ended the conversation (<see cref="DialogEndKind.ItemIdentifyWindow"/>, <see cref="DialogEndKind.ItemRepairWindow"/>): the
    /// window opens with the speaker once nothing else owns input.</summary>
    private protected void QueueDialogItemService(AreaConversationHost host, (DialogWindowKind Window, string Entity, int Speaker) request)
    {
        GD.Print($"ARC-UI-1731 dialog item service window={request.Window} speaker={request.Entity}");
        _servicePending = (ObjectMark.Of(_areaSession!), host, request.Window, request.Entity, request.Speaker);
    }

    private protected void TakeDialogItemService()
    {
        if (_servicePending is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession)) || !ItemServiceActive) { _servicePending = null; return; }
        if (ItemServiceOpen || WorldModal) return;
        AdoptBarterData();
        if (_barterData is null) { _serviceStatus = "item service data loading"; return; }
        _servicePending = null;
        OpenItemService(pending.Host, pending.Window == DialogWindowKind.ItemIdentify ? ItemServiceKind.Identify : ItemServiceKind.Repair, pending.Entity, pending.Speaker);
    }

    private protected void OpenItemService(AreaConversationHost host, ItemServiceKind kind, string entity, int speaker)
    {
        var (barter, refusal) = BarterModel(host, entity, speaker, substitute: false, "ARC-UI-1731 item service");
        if (barter is null) { _serviceStatus = refusal; RefreshAreaStatus(); return; }
        var session = _areaSession!;
        var row = host.Speakers[speaker].Row;
        // The NPC's Repair skill: its levelled sheet from the stored fields, as the NPC sheet reads it (ARC-MAGIC-1475).
        Func<(Arcanum.Session.SessionNpcAdvancement, Arcanum.Simulation.Character.AdvancementModifiers)?> npc = () =>
            _areaEffectRules is { } effects && CombatFieldReader.Read(row).Fields is { } fields && AreaAdvancement.Npc(session, entity, fields, effects) is { } loaded ? loaded : null;
        // ARC-UI-1765 (0x5786C0, 0x578760, 0x413910): the quote lines are the speaker's generated lines of the quote's range (the price in a quote's %d) and the "no money" class line.
        var talker = host.Speakers[speaker];
        OpenItemServiceWindow(new AreaItemService(barter, kind, npc, (first, last, price) => host.PickLine(talker, new(first, last), price),
            group => host.PickClassLine(talker, group)));
    }

    /// <summary>Shows the window over the area session for <paramref name="service"/> (the dialog path above, or a self-test's model); another window
    /// on the stack or a hero the mode refuses shows none.</summary>
    private protected void OpenItemServiceWindow(AreaItemService service)
    {
        var mode = ServiceMode(service.Kind);
        if (!WindowCanOpen(mode)) return;
        _servicePanel ??= CreateServicePanel();
        QuarantineWorld(); _quickKeys.Reset();
        var session = _areaSession!;
        _itemService = service; _serviceSession = ObjectMark.Of(session); _serviceMode = mode; _serviceStatus = null;
        // ARC-DEV-339: the arrange button's layout flag is cleared at every open (ledger IW37).
        _arrangeLayout = InventoryArrangeLayout.Horizontal;
        // ARC-UI-1765: the window shows the original look when the game's art read; the open centres the game view on the PC (0x5732D5 → 0x4B8CE0, IW33) at the current zoom, as the inventory window's.
        _servicePanel.SetArtLook(InventoryArtLook());
        if (_camera is not null)
        {
            var zoom = _worldFitView ? _worldPreferredZoom : _camera.State.Zoom;
            _worldFitView = false; _camera.ResetWorld(WorldAnchor, WorldViewport, zoom);
        }
        var view = service.View();
        var art = ServiceArt(view);
        if (!OpenWindowMode(mode, () => _servicePanel!.Open(view, art), () => _servicePanel!.CloseView()))
        {
            _itemService = null; _serviceSession = null; _serviceMode = null;
            return;
        }
        ClearItemStolenAtOpen();
        _serviceRevision = session.Version.Revision;
        GD.Print($"ARC-UI-1731 item service open kind={service.Kind} npc={service.Merchant.Entity} items={view.Items.Count} gold={view.HeroGold}");
        RefreshReadyStatus();
    }

    private AreaItemServicePanel CreateServicePanel()
    {
        var panel = new AreaItemServicePanel { InterfaceRules = () => _areaSession?.Rules.Interface }; AddChild(panel); panel.DiagnosticSwitch = DebugMode;
        panel.CloseRequested += EndItemService;
        panel.ItemClicked += (entity, ofReply) => ServiceItem(entity, service => service.Click(entity, ofReply));
        panel.ItemRested += entity => ServiceItem(entity, service => service.Rest(entity), describe: true);
        panel.ArrangeRequested += ServiceArrange;
        panel.StatRequested += ShowStatLines;
        panel.SoundRequested += id => PlayInterfaceSound(id, "item service arrange button");
        panel.HolderView = InventoryHolderView;
        panel.PortraitTextures = HolderPortraitTexture;
        return panel;
    }

    /// <summary>ARC-UI-1765: the original look's view of the window: the hero's own inventory view (grid, doll, counts), the NPC's image (the image rules of IW27 with the NPC as the other party), the window's last
    /// quote line and the item it remembers. Null without the inventory host or when the session is not the window's.</summary>
    private (AreaInventoryView Inventory, AreaServiceFrame Frame)? ServiceArt(AreaItemServiceView view)
    {
        if (_inventoryHost is null || _areaSession is not { } session || !ReferenceEquals(_serviceSession, ObjectMark.Of(session)) || _itemService is null) return null;
        return (InventoryView(null), new AreaServiceFrame(_inventoryHost.HolderImage(CurrentAreaMap, _itemService.Merchant.Entity), view.Message, view.Selected,
            _inventoryHost.HolderPortrait(session, CurrentAreaMap, _itemService.Merchant.Entity)));
    }

    /// <summary>ARC-UI-1765 (IW37, IW40): the arrange button of the window lays the hero's items out as the own window's does.</summary>
    private void ServiceArrange()
    {
        if (!ItemServiceOpen || _itemService is null || !ItemServiceActive || _areaSession is not { } session || !ReferenceEquals(_serviceSession, ObjectMark.Of(session))) return;
        ArrangeHero(session);
        SyncAreaItemService(force: true);
    }

    // A click on an item or a rest of the pointer (ledger R6387-1, R6387-2); a rest first describes the item in the message window (0x57CCF0).
    private void ServiceItem(string? entity, Func<AreaItemService, AreaItemServiceStep?> run, bool describe = false)
    {
        if (!ItemServiceOpen || _itemService is not { } service || !ItemServiceActive) return;
        if (describe && entity is not null) DescribeRestedItem(entity);
        if (run(service) is not { } step) return;
        if (step.Action == AreaItemServiceAction.Done) DescribeRestedItem(entity!); // R6387-5: a served item is described anew, an identified one by its true name.
        GD.Print($"ARC-UI-1731 item service {(describe ? "rest" : "click")} kind={service.Kind} item={entity ?? "-"} action={step.Action} quote={step.Quote?.Status.ToString() ?? "-"} price={step.Quote?.Price ?? 0} paid={step.Paid} text={step.Text}");
        SyncAreaItemService(force: true);
    }

    private protected void EndItemService()
    {
        if (_servicePanel is null || !ItemServiceOpen || _serviceMode is not { } mode) return;
        GD.Print("ARC-UI-1731 item service closed");
        CloseWindowMode(mode); _itemService = null; _serviceSession = null; _serviceMode = null; _serviceRevision = -1;
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>Per frame: a pending dialog open; while open, a changed session rebuilds the window and a replaced or inactive one (a quick load, a map
    /// change) or a dead hero closes it.</summary>
    private protected void SyncAreaItemService(bool force = false)
    {
        TakeDialogItemService();
        if (!ItemServiceOpen) return;
        if (!ItemServiceActive || _areaSession is not { } session || !ReferenceEquals(_serviceSession, ObjectMark.Of(session)) || !AreaItemService.HeroCanUse(session)) { EndItemService(); return; }
        var revision = session.Version.Revision;
        if (!force && revision == _serviceRevision) return;
        _serviceRevision = revision;
        var view = _itemService!.View();
        _servicePanel!.Render(view, ServiceArt(view));
    }

    private void HandleItemServicePulse(IntentFrame intent)
    {
        if (intent.Cancel) EndItemService();
        else if (intent.MenuPressedDirection != 0) _servicePanel!.Navigate(intent.MenuPressedDirection);
        else if (intent.Confirm) _servicePanel!.Confirm();
    }

    private string ItemServiceStatusText() => !ItemServiceActive ? "" : ItemServiceOpen ? " | item service open"
        : _serviceStatus is null ? "" : " | item service: " + _serviceStatus;
}
