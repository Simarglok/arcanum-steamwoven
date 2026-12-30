using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-101: the loot window on a container (the inventory open 0x572240 in loot mode 2, contract docs/world/barter-runtime.md). A
// left press on a standing container walks within reach 1 and charges the use's 2 action points in a turn-based round, as a body's loot
// does; then the window's admission runs (the player's open attempt; a locked, jammed or magically held container plays its locked sound
// and stays shut), a closed container opens with its open sound, a container with flag 0x200 is generated once (GenerateContainerOnce),
// and the window opens, which schedules the container's restock. Closing the window closes a container on frame 1 with its close sound.
public partial class TerrainViewerApp
{
    // The session whose container the loot window shows (its close runs against that session only).
    private ObjectMark? _containerLootSession;
    // The runtime map of that container (its close finds it there after a map change).
    private int _containerLootMap;

    /// <summary>The last container open's result, for the smoke.</summary>
    private protected AreaContainerOpen? _lastContainerOpen;

    // ARC-RES-1327 (ledger XR3, XR16): the container whose See Contents window (inventory window mode 4) is open or about to open; null when the open window is no such one.
    private protected string? _contentsHolder;
    /// <summary>The open inventory window is the See Contents window of a container: it moves nothing (no take, put, drop, use or wear; the arrange button still lays the hero's grid out).</summary>
    private protected bool ContentsWindow => _contentsHolder is not null && InventoryOpen;

    /// <summary>
    /// ARC-RES-1327 (E8-g, ledger XR3, LW1–LW3, XR16): the Identify component on a container (<see cref="SpellCastEventKind.IdentifyContainer"/>) opens the inventory window on it in mode 4: no open attempt
    /// (a locked container shows its items), no use script, no open frame or sound, a container with flag 0x200 generated first, the window is the loot window's frame (interface mode 10) with nothing to
    /// move, and its close runs the junk-pile check without closing the lid (<see cref="CloseContainer"/>).
    /// </summary>
    private protected void OpenContainerContents(AreaInventoryTarget target)
    {
        _lastContainerOpen = null;
        if (!InventoryActive || InventoryOpen || !WindowCanOpen(InterfaceMode.Loot) || _inventoryHost!.Map(CurrentAreaMap) is not { } map)
        {
            GD.Print($"ARC-RES-1327 contents entity={target.Entity} not opened (no inventory or another window up)");
            return;
        }
        var open = AreaContainerLoot.Contents(_areaSession!, map, target.Entity, AreaEvents);
        _lastContainerOpen = open;
        GD.Print($"ARC-RES-1327 contents entity={target.Entity} outcome={open.Outcome} {open.Detail}");
        if (open.Outcome != AreaContainerOpenOutcome.Opened)
        {
            _inventoryStatus = $"{_inventoryHost.Name(_areaSession!, target.Entity, _hoverNames?.Catalog)}: {Refusal(open.Outcome)}";
            RefreshAreaStatus();
            return;
        }
        if (open.Generation?.Disposition == GameSessionDisposition.Changed) SyncAreaInventory();
        _containerLootSession = ObjectMark.Of(_areaSession);
        _containerLootMap = map.RuntimeMap;
        _contentsHolder = target.Entity;
        OpenInventory(target.Entity);
    }

    private protected void OpenContainer(AreaInventoryTarget target)
    {
        _lastContainerOpen = null;
        // ARC-DEV-109: another window on the stack refuses the open before the session part below runs (the container would stay open there).
        if (!InventoryActive || InventoryOpen || !WindowCanOpen(InterfaceMode.Loot) || _inventoryHost!.Map(CurrentAreaMap) is not { } map) return;
        var open = AreaContainerOpening.Open(new ViewerContainerOpeningLive(this), map, target); // ARC-DEV-4417: the same call as the quest kit's
        _lastContainerOpen = open;
        var done = open.Generation?.Regeneration;
        NoteLootUseScript("container", open.UseScript);
        if (open.UnlockScript is { Run: not null } unlocked)
        {
            GD.Print($"ARC-SCRIPT-2860 container unlock script outcome={unlocked.Outcome} run={unlocked.Run.Outcome} lines={unlocked.Lines.Count} detail={unlocked.Detail}");
            foreach (var line in ScriptLineEntries(unlocked.Printed)) PostMessage(line, "unlock script line");
        }
        GD.Print($"ARC-WORLD-101 container open entity={target.Entity} outcome={open.Outcome} {open.Detail} " +
            $"removed={done?.Removed ?? 0} coins={done?.Coins ?? 0} created={done?.Created.Count ?? 0} refused={done?.Refused ?? 0} skipped={done?.Skipped ?? 0}");
        if (open.LockedSound) PlayContainerSound(target.Row, OpenableSoundAction.Locked);
        if (open.Outcome != AreaContainerOpenOutcome.Opened) { ShowLootRefusal(target.Entity, open); return; }
        if (open.Opening) PlayContainerSound(target.Row, OpenableSoundAction.Open);
        if (open.Generation?.Disposition == GameSessionDisposition.Changed) SyncAreaInventory();
        _containerLootSession = ObjectMark.Of(_areaSession);
        _containerLootMap = map.RuntimeMap;
        OpenInventory(target.Entity);
    }

    /// <summary>The use script (point 1) of a loot open, a container's or a body's, through the shown map's use-script host, the PC as the
    /// triggerer; a teleport it asks for is refused (the run is then not applied).</summary>
    private AreaScriptedUse LootUseScript(AreaObjectRecord row) => AreaContainerOpening.LootUseScript(new ViewerContainerOpeningLive(this), row);

    /// <summary>ARC-DEV-4417: the viewer's side of <see cref="IContainerOpeningLive"/>: the shown map's use-script host, the awards a run takes, the art's frame count.</summary>
    private sealed class ViewerContainerOpeningLive(TerrainViewerApp app) : IContainerOpeningLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public AreaUseScriptHost? Use => app._readyArea is { } area ? app.UseScriptHost(area.Snapshot) : null;
        public AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran) => app.Awarded(host, ran);
        public int ContainerFrameCount(AreaObjectRecord row) => app.ContainerFrameCount(row);
        public ISessionRestockWorld Events => app.AreaEvents;
    }

    /// <summary>ARC-SCRIPT-4205: the loot window of a dead NPC: its admission (<see cref="AreaContainerLoot.Body"/>, the body's use script when it holds items), then the window; a refused open has no sound.</summary>
    private void OpenBody(AreaInventoryTarget target, Func<bool>? seen = null)
    {
        _lastContainerOpen = null;
        _containerLootSession = null;
        _emptyBodyLine = null;
        if (!InventoryActive || InventoryOpen || !WindowCanOpen(InterfaceMode.Loot)) return;
        var open = AreaContainerLoot.Body(_areaSession!, CurrentAreaMap, target.Entity, target.Row, LootUseScript,
            stoned: _aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) && ai.Stoned(target.Entity), seen: seen);
        _lastContainerOpen = open;
        NoteLootUseScript("body", open.UseScript);
        GD.Print($"ARC-SCRIPT-4205 body open entity={target.Entity} outcome={open.Outcome} {open.Detail}");
        // ARC-UI-4260 (BU1, 0x57CB10): an empty body opens no window; line 2000 goes to the message bar (text kind 6, 0x557670). A stoned one gets nothing.
        if (open.Outcome == AreaContainerOpenOutcome.EmptyBody) { ShowEmptyBodyMessage(); return; }
        if (open.Outcome == AreaContainerOpenOutcome.StonedBody) { _emptyBodyLine = null; return; }
        if (open.Outcome != AreaContainerOpenOutcome.Opened) { ShowLootRefusal(target.Entity, open); return; }
        OpenInventory(target.Entity);
    }

    /// <summary>The last line 2000 shown for an empty body (the smoke reads it: a hover-kind entry is not stored in the log); null after a stoned body or a window that opened.</summary>
    private protected string? _emptyBodyLine;

    private void ShowEmptyBodyMessage()
    {
        var line = (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).Text(AreaGameBarTexts.EmptyBodyMessage);
        _emptyBodyLine = line;
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, line), "empty body");
        GD.Print($"ARC-UI-4260 empty body no window line=\"{line}\"");
        RefreshAreaStatus();
    }

    /// <summary>What a loot use script leaves behind: its conversation, its log line and a trap it met.</summary>
    private void NoteLootUseScript(string of, AreaScriptedUse? script)
    {
        if (script is not { } ran) return;
        DialogFlow.AskTalk(ran);
        GD.Print($"ARC-WORLD-101 {of} use script outcome={ran.Outcome} run={ran.Run?.Outcome.ToString() ?? "-"} lines={ran.Lines.Count} detail={ran.Detail}");
        if (ran.Trap is { } met) NoteTrapMeeting(met);
    }

    private void ShowLootRefusal(string entity, AreaContainerOpen open)
    {
        _inventoryStatus = $"{_inventoryHost!.Name(_areaSession!, entity, _hoverNames?.Catalog)}: {Refusal(open.Outcome)}" +
            (open.UseScript is { Lines.Count: > 0 } said ? " — \"" + string.Join(" / ", said.Lines) + "\"" : "") +
            (open.UseScript?.Trap is { } trap ? $" ({trap.Describe()})" : "");
        RefreshAreaStatus();
    }

    /// <summary>The close of a container's window (0x573440): a container on frame 1 closes with its close sound.</summary>
    private void CloseContainer(string? holder)
    {
        var opened = _containerLootSession;
        _containerLootSession = null;
        // ARC-RES-1327 (LW3): the See Contents window (mode 4) closes no lid: only the loot counter and the junk-pile check follow.
        var contents = holder is not null && holder == _contentsHolder;
        _contentsHolder = null;
        if (holder is null || _areaSession is not { } session || !ReferenceEquals(opened, ObjectMark.Of(session)) || _inventoryHost?.Map(_containerLootMap) is not { } map) return;
        var closed = !contents && AreaContainerLoot.Close(session, map, holder);
        GD.Print($"ARC-WORLD-101 container close entity={holder} closed={closed}{(contents ? " contents" : "")}");
        if (closed && map.TryGetRow(holder, out var row)) PlayContainerSound(row, OpenableSoundAction.Close);
        // ARC-DEV-310 (B04, JP4, JP5): after the lid, the close runs the dissolve check; a junk pile of the map's data (the Crash Site cave's)
        // left with no item goes, one left with one item goes and drops it again, as a pile the session made does (EndInventory).
        if (AreaContainerLoot.DissolveJunkPile(session, map, holder) is { } dissolved)
        {
            GD.Print($"ARC-DEV-310 map-pile close entity={holder} disposition={dissolved.Disposition} failure={dissolved.Failure} piles={session.QueryJunkPiles().Count}");
            if (dissolved.Disposition == GameSessionDisposition.Changed) SyncAreaInventory();
        }
    }

    /// <summary>Whether the loot window shows a container of the map (an item's decay then waits, ledger ID6).</summary>
    private protected bool ContainerLootOpen => InventoryOpen && _containerLootSession is not null && ReferenceEquals(_containerLootSession, ObjectMark.Of(_areaSession));

    /// <summary>The loot window shows a container: a container of the map (also the See Contents window) or a junk pile the session made. The original's pickup switch (0x5E8800) is lowered while it
    /// does (0x5727B0, 0x573440): an item's decay waits (ID6) and no NPC starts a pickup (ARC-AI-1486).</summary>
    private bool LootWindowOnContainer => InventoryOpen && _inventoryPanel is { } panel && SessionJunkPile.Number(panel.Holder) is not null || ContainerLootOpen;

    private void PlayContainerSound(AreaObjectRecord row, OpenableSoundAction action)
    {
        if (row is not { WorldX: { } x, WorldY: { } y } || ObjectSoundReader.Read(row).Fields is not { } fields) return;
        if (SoundCueRules.Container(fields.Type, fields.SoundEffect, action) is { } cue) PlayCueAt(cue, x, y, PositionalSize.Large, "container");
    }

    private static string Refusal(AreaContainerOpenOutcome outcome) => outcome switch
    {
        AreaContainerOpenOutcome.Locked => "locked",
        AreaContainerOpenOutcome.Jammed => "jammed", AreaContainerOpenOutcome.UnseenBody => "not seen, nothing happens",
        AreaContainerOpenOutcome.MagicallyHeld => "magically held",
        AreaContainerOpenOutcome.UnlockScriptUnsupported => "not opened: its unlock script cannot run here",
        AreaContainerOpenOutcome.UnlockScriptRefused => "its unlock script kept it shut",
        AreaContainerOpenOutcome.UseScriptStopped => "its use script kept it shut",
        AreaContainerOpenOutcome.TrapScriptUnsupported => "not opened: it is trapped (no cast host to set its trap off)",
        AreaContainerOpenOutcome.TrapSpotted => "not opened: you spotted a trap on it",
        AreaContainerOpenOutcome.TrapFired => "a trap went off",
        AreaContainerOpenOutcome.TrapRefused => "not opened: the session refused its trap",
        AreaContainerOpenOutcome.UseScriptUnsupported => "not opened: its use script cannot run here",
        AreaContainerOpenOutcome.GenerationRefused => "not opened: its goods cannot be generated yet",
        _ => "not opened",
    };
}
