using Arcanum.Data.Written;
using Arcanum.Input;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-049: the reading window in crash-site-area (exterior, cave and map mode). A written item of the hero's inventory is used
// from the inventory window's Read button (the original's item use 0x462CC0 → the reading start 0x56BB60): the session decides
// (GameSessionOwner.UseWrittenItem): a schematic document registers (tech.mes 89 or 88 in the inventory message, the document
// destroyed when new), any other kind gives its document, and the window opens in place of the inventory (the original pops the
// current interface mode and pushes the reading mode). Script actions 64 (book), 65 (picture) and 114 (plaque) of the dialog, use,
// tile and sector scripts the viewer runs open the window for a PC viewer once no palette or other panel outside the stack owns input (an open window or dialog is replaced, ARC-UI-1467; PROJECT:
// the original changes the mode at once; a later request replaces a waiting one). The window is modal like the
// schematic window (gate closed, clock paused); Escape, a controller cancel or the close button close it (PROJECT keys: the
// original's window takes no keys and closes by its frame hotspot or any mode change). Sounds: open 3008, a book's page 3010, close
// 3009 (ledger WR rows). The texts load once per module in the background.
public partial class TerrainViewerApp
{
    private protected AreaReadingPanel? _readingPanel;
    private protected string? _readingStatus;
    private protected Task<AreaReadingDataLoad>? _readingDataTask;
    private string? _readingDataModule;
    private protected AreaReadingDataLoad? _readingData;
    // The open document, its title, the shown spread and the session it opened in (a replaced session closes the window).
    private (WrittenDocument Document, string Title, int Spread, ObjectMark Session)? _reading;
    // A script's reading request waiting for input to be free, and the session that asked; a replaced session drops it.
    private protected (ObjectMark Session, ScrReadingRequest Request)? _readingScriptOpen;
    // The window's sound requests, newest last (the self-test and the smoke read them; the audio may be absent).
    private protected readonly Queue<int> _readingSounds = new();
    private protected bool ReadingOpen => WindowOpen(InterfaceMode.Book);
    private bool ReadingActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Starts loading the written texts for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaReading(TerrainViewerArguments arguments)
    {
        if (_readingDataModule == arguments.ModulePath) return;
        _readingDataModule = arguments.ModulePath; _readingData = null;
        BindAreaReadingArt(arguments);
        var module = arguments.ModulePath;
        _readingDataTask = Task.Run(() => AreaReading.LoadData(module));
    }

    private protected void AdoptReadingData()
    {
        if (_readingData is not null || _readingDataTask is not { IsCompleted: true } task) return;
        _readingData = task.IsCompletedSuccessfully ? task.Result
            : new(AreaReadingDataStatus.StackFailed, null, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _readingDataTask = null;
        GD.Print($"ARC-UI-049 reading data status={_readingData.Status} detail={_readingData.Detail}");
    }

    /// <summary>The reading an item use ends in (0x462CC0, which charged its action points): the session uses the written item; a document opens the
    /// window in place of the inventory. The use ran the use script itself when <paramref name="scriptRan"/>.</summary>
    private protected void ReadItem(string item, bool scriptRan)
    {
        if (!InventoryActive) return;
        AdoptReadingData();
        string message;
        if (_readingData?.Data is not { } data) message = "not read: the written texts are " + (_readingData is null ? "still loading" : $"unavailable ({_readingData.Status})");
        else if (_inventoryHost!.WrittenFacts(_areaSession!, item, data) is not { } facts) message = "not read: not a written item the hero holds";
        else if (facts.UseScript && !scriptRan && ItemUseScript(item) is { } stopped) message = stopped;
        else
        {
            var result = _areaSession!.UseWrittenItem(_areaSession.Version, item, facts, data.Texts, useScriptRan: facts.UseScript);
            GD.Print($"ARC-UI-049 read disposition={result.Disposition} failure={result.Failure} subtype={facts.Subtype} start={facts.TextStartLine} prototype={facts.Prototype} " +
                $"reading={result.Reading?.ToString() ?? "-"} schematic={result.Schematic?.ToString() ?? "-"} destroyed={result.DocumentDestroyed} document={result.Document?.Status.ToString() ?? "-"}");
            if (result.Disposition == GameSessionDisposition.Rejected) message = "not read: " + AreaReading.UseRefused(result.Failure);
            else if (result.Document is not { } document)
            {
                AdoptSchematicData();
                message = AreaReading.SchematicMessage(result.Reading, result.Schematic, _schematicData?.Data, AreaHoverIndex.TextProfile); _heroItems.Answers.NoteSchematic(result.Reading, _schematicData?.Data is null ? null : message);
            }
            else if (!document.Readable) message = "not read: " + AreaReading.Refused(document.Status);
            else
            {
                // The reading mode replaces the inventory's (the original pops the current mode).
                var fromBag = InventoryOpen && _inventoryPanel!.Holder is null; // a quick slot reads with no window
                EndInventory();
                OpenReading(document, _inventoryHost.ItemName(_areaSession, item, _hoverNames?.Catalog), fromBag: fromBag);
                return;
            }
        }
        _readingStatus = message;
        TellItemUse(message);
        SyncAreaInventory(); RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-SCRIPT-020: the written item's use script runs before the reading (item use 0x462CC0, ledger IU rows), with the hero as the
    /// user; null when it let the use go on (run default), otherwise why the use stopped. Its effects (flags, story, quests, areas, rumors,
    /// reputations, its own slot) are the session's either way the run ended; a completed quest's award levels the followers and its printed lines
    /// stand in the message window (ledger IS2, PW1), whatever it answered.
    /// </summary>
    private string? ItemUseScript(string item, bool reading = true, string? target = null)
    {
        var not = reading ? "not read" : "not used";
        if (_readyArea?.Snapshot is not { } snapshot || UseScriptHost(snapshot) is not { } host) return $"{not}: its use script needs a game session";
        // ARC-SCRIPT-1594 (VT8): a made item or one of the starting kit owns no origin map and runs its prototype's use script, named by the shown map.
        var originMap = _areaSession!.QueryPcInventory().FirstOrDefault(held => held.Entity == item) is { Entity: not null } held ? held.Origin.RuntimeMap
            : _areaSession.QueryPrototypeItemKind(item) is not null ? CurrentAreaMap : 0;
        if (originMap == 0) return $"{not}: its use script runs only for an item taken from a map, made or in the starting kit";
        var ran = EventRun(host, host.RunItemUse(originMap, item, _areaSession.Rules.Scripts, target)); _heroItems.Answers.Note(ran);
        var lines = ran.Lines.Count > 0 ? " — \"" + string.Join(" / ", ran.Lines) + "\"" : "";
        GD.Print($"ARC-SCRIPT-020 item use script outcome={ran.Outcome} run={ran.Run?.Outcome.ToString() ?? "-"} detail={ran.Detail}{lines}");
        // ARC-SCRIPT-2789: a use script the host refuses is a gap of the model, not an answer of the original: the reading goes on without the script's effects (a use that consumes the item stays stopped: its effects are the use).
        if (reading && AreaUseScriptHost.ReadingGoesOn(ran))
        {
            if (ran.Outcome is AreaScriptedUseOutcome.Refused) GD.Print($"ARC-SCRIPT-2789 item use script not modelled, the reading goes on without its effects detail={ran.Detail}");
            return null;
        }
        // ARC-SCRIPT-3602: a run that teleports the hero applied and the host queued the transfer: its answer decides as any run's.
        if (ran.Outcome is not (AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)) return $"{not}: its use script was refused (" + ran.Detail + ")";
        return ran.Run?.Outcome == ScrOutcome.SkipDefault ? (reading ? "its use script stopped the reading" : "its use script stopped the use") + lines : null;
    }

    /// <param name="replaceWindows">ARC-UI-1125: a script's request (the opener pops whatever mode is on top, SA40): an open window other than the
    /// dialog leaves first, once the document has a view to show (the original's start refuses before the open pops, so a refused reading leaves the
    /// window as it is).</param>
    private protected void OpenReading(WrittenDocument document, string title, bool replaceWindows = false, bool fromBag = false)
    {
        if (!ReadingActive || _readingData?.Data is not { } data) return;
        // The original's open toggles: a second open closes the window (WR2). The hero's callers never reach it: the inventory closes first;
        // a script's request does (ARC-UI-1125), and closes the open reading.
        if (ReadingOpen) { CloseReadingByPlayer(); return; }
        if (!replaceWindows && !WindowCanOpen(InterfaceMode.Book)) return;
        if (AreaReading.View(document, data.Texts, 0, AreaHoverIndex.TextProfile, _areaSession!.Rules.Written) is not { } view)
        {
            _readingStatus = "not read: " + AreaReading.Refused(document.Status);
            RefreshAreaStatus();
            return;
        }
        if (replaceWindows && !ClearWindowsForProgrammaticOpen(InterfaceMode.Book, "script reading")) return;
        if (_readingPanel is null)
        {
            _readingPanel = new AreaReadingPanel(); AddChild(_readingPanel); _readingPanel.StandsBack = _pad.Plays;
            _readingPanel.CloseRequested += CloseReadingByPlayer;
            _readingPanel.PageRequested += TurnReadingPage;
            _readingPanel.HolderView = InventoryHolderView;
        }
        // ARC-UI-1877: the original look once its art has read (the panel keeps the diagnostic layout until then).
        AttachReadingArt(_readingPanel);
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        _reading = (document, title, 0, ObjectMark.Of(_areaSession!));
        if (!OpenWindowMode(InterfaceMode.Book, () => _readingPanel!.Open(view, title, byScript: replaceWindows, fromBag), () => _readingPanel!.CloseView()))
        {
            _reading = null;
            return;
        }
        _readingStatus = null;
        ReadingSound(BookOpenSound, "reading open");
        GD.Print($"ARC-UI-049 reading open title={title} subtype={view.Subtype} start={document.StartLine} art={view.BackgroundArt} spreads={view.Spreads} " +
            $"header={view.Header.Count} body={document.Body.Count} note={view.Note ?? "none"} look={(_readingPanel!.ArtMode ? "original" : "diagnostic")}");
        RefreshReadyStatus();
    }

    private void ReadingSound(int id, string what)
    {
        if (_readingSounds.Count == 16) _readingSounds.Dequeue();
        _readingSounds.Enqueue(id);
        PlayInterfaceSound(id, what);
    }

    /// <summary>A book's previous and next turn two pages and play 3010; nothing past the first or last spread.</summary>
    private void TurnReadingPage(int by)
    {
        // ARC-UI-1877: the original look pages the book by pixel height (its own spreads); the diagnostic layout below pages by characters.
        if (ReadingOpen && _readingPanel is { ArtMode: true } art && by != 0)
        {
            if (art.TurnArt(Math.Sign(by))) ReadingSound(BookPageSound, "reading page");
            return;
        }
        if (!ReadingOpen || _areaSession is not { } session || _reading is not { } reading || _readingPanel!.View is not { } view || _readingData?.Data is not { } data) return;
        if (by < 0 ? !view.HasPrevious : !view.HasNext) return;
        _reading = reading with { Spread = view.Spread + Math.Sign(by) };
        if (AreaReading.View(reading.Document, data.Texts, _reading.Value.Spread, AreaHoverIndex.TextProfile, session.Rules.Written) is { } turned) _readingPanel.Render(turned, reading.Title);
        ReadingSound(BookPageSound, "reading page");
    }

    // The player closed it (Escape, Cancel, the button): the close sound plays; a teardown closes it silently.
    private protected void CloseReadingByPlayer() => EndReading(byPlayer: true);

    private void RetireReading() { EndReading(); _readingStatus = null; _readingScriptOpen = null; }
    private protected void EndReading() => EndReading(byPlayer: false);

    private void EndReading(bool byPlayer)
    {
        if (_readingPanel is null || !ReadingOpen) return;
        GD.Print("ARC-UI-049 reading closed");
        if (byPlayer) ReadingSound(BookCloseSound, "reading close");
        CloseWindowMode(InterfaceMode.Book); _reading = null;
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>Per frame: takes the scripts' reading requests, opens a waiting one once input is free, and closes the window when the
    /// area session is gone.</summary>
    private void SyncAreaReading()
    {
        AdoptReadingData();
        TakeScriptReadings();
        if (ReadingOpen && (!ReadingActive || !ReferenceEquals(_reading?.Session, ObjectMark.Of(_areaSession)))) EndReading();
    }

    /// <summary>The reading actions (64, 65, 114) of the dialog scripts and the use, tile and sector scripts the viewer ran, for a PC viewer.</summary>
    private protected void TakeScriptReadings()
    {
        if (_readyMode != TerrainViewerMode.Area) { _readingScriptOpen = null; return; }
        if (_conversationHost is { } talk) QueueScriptReadings(talk.Scripts.TakeReadings());
        if (_useScriptHost is { } use) QueueScriptReadings(use.Host.TakeReadings());
        if (_readingScriptOpen is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession))) { _readingScriptOpen = null; return; }
        // ARC-UI-1125: an open window does not hold the request (its opener replaces it); the panels outside the stack still do (ARC-UI-1467: an open dialog does not, the opener pops it).
        if (ProgrammaticOpenBlocked || _readingData is null) return;
        _readingScriptOpen = null;
        if (_readingData.Data is not { } data) { _readingStatus = $"script reading: the written texts are unavailable ({_readingData.Status})"; RefreshAreaStatus(); return; }
        var document = _areaSession!.QueryWrittenDocument(AreaReading.ScriptFacts(pending.Request), data.Texts);
        OpenReading(document, $"script {pending.Request.Kind} {pending.Request.Number}", replaceWindows: true);
    }

    private protected void QueueScriptReadings(IEnumerable<ScrReadingRequest> requests)
    {
        foreach (var request in requests)
        {
            GD.Print($"ARC-UI-049 script reading kind={request.Kind} number={request.Number} viewer={request.Viewer}");
            if (_areaSession is not null) _readingScriptOpen = (ObjectMark.Of(_areaSession), request);
        }
    }

    /// <summary>While the window is open it owns every key: Escape closes it; Left/Right and Page Up/Down turn a book's pages.</summary>
    private void HandleReadingKey(InputEventKey key)
    {
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed || key.Echo) return;
        if (routed is Key.Left or Key.Pageup) TurnReadingPage(-1);
        else if (routed is Key.Right or Key.Pagedown) TurnReadingPage(1);
    }

    private void HandleReadingPulse(IntentFrame intent)
    {
        if (intent.Cancel) CloseReadingByPlayer();
        else if (intent.MenuPressedDirection != 0) _readingPanel!.Navigate(intent.MenuPressedDirection);
        else if (intent.Confirm) _readingPanel!.Confirm();
    }

    private string AreaReadingStatus() => !ReadingActive ? "" : ReadingOpen ? " | reading open"
        : _readingStatus is null ? "" : " | reading: " + _readingStatus;
}
