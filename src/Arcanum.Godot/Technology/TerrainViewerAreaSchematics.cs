using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-TECHNOLOGY-005: the schematic window of the session's hero in crash-site-area (exterior, cave and map mode). The original
// key T (logical key down) opens it for the local PC as crafter and viewer, under the in-game key handler's guards like C and
// L (ledger SW1); T again, Escape or a controller cancel closes it. Like the character sheet it is modal (gate closed, clock
// paused, a walk stopped). It opens only with a hero and not for a dead one. The tab, the discipline and the page are kept per
// tab across close and open, as the original keeps them (ledger SW4). The data come from the module's own files, loaded once
// per module in the background. Script action 129 (ledger SW8, TC2 both fixed) opens the same window for the PC (an open window or dialog is replaced, ARC-UI-1467) once no
// panel outside the stack owns input. ARC-TECHNOLOGY-006: the dialog's `su` (after the talk ended, ledger NC1–NC2) and action 129 for an
// NPC with a PC leader open it with the NPC as crafter: its degrees and own list, an empty found tab, the products into its list;
// each NPC open resets the tab, discipline and page, as the original does (NC5).
public partial class TerrainViewerApp
{
    private protected AreaSchematicsPanel? _schematicsPanel;
    private protected string? _schematicsStatus;
    private protected (ObjectMark Session, long Revision, AreaSchematicTab Tab, int Discipline, int Page, AreaSchematicData? Data, SessionNpcCrafter? Crafter)? _schematicsStamp;
    // ARC-TECHNOLOGY-006: the NPC crafter of the open window, null for the hero.
    private protected SessionNpcCrafter? _schematicCrafter;
    private protected AreaSchematicTab _schematicTab;
    private protected readonly (int Discipline, int Page)[] _schematicTabState = new (int, int)[2];
    private ObjectMark? _schematicSession;
    private protected Task<AreaSchematicDataLoad>? _schematicDataTask;
    private string? _schematicDataModule;
    private protected AreaSchematicDataLoad? _schematicData;
    private protected string? _schematicMessage;
    // SW8: the session whose script or dialog asked to open the window and the NPC crafter it named (null for the PC); a replaced
    // session (a quick load) drops the request.
    private protected (ObjectMark Session, SessionNpcCrafter? Crafter)? _schematicScriptOpen;
    // The window's sound requests, newest last (the self-test and the smoke read them; the audio may be absent).
    private protected readonly Queue<int> _schematicSounds = new();
    private protected bool SchematicsOpen => WindowOpen(InterfaceMode.Schematic);
    private protected bool SchematicsActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Starts loading the schematic data for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaSchematics(TerrainViewerArguments arguments)
    {
        if (_schematicDataModule == arguments.ModulePath) return;
        _schematicDataModule = arguments.ModulePath; _schematicData = null;
        BindAreaSchematicArt(arguments);
        var module = arguments.ModulePath;
        _schematicDataTask = Task.Run(() => AreaSchematics.LoadData(module));
    }

    private protected void AdoptSchematicData()
    {
        if (_schematicData is not null || _schematicDataTask is not { IsCompleted: true } task) return;
        _schematicData = task.IsCompletedSuccessfully ? task.Result
            : new(AreaSchematicDataStatus.CatalogueFailed, null, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _schematicDataTask = null; _schematicsStamp = null;
        GD.Print($"ARC-TECHNOLOGY-005 schematic data status={_schematicData.Status} detail={_schematicData.Detail}");
    }

    private protected (int Discipline, int Page) SchematicPosition => _schematicTabState[(int)_schematicTab];

    private AreaSchematicsBuild BuildSchematics() => AreaSchematics.Build(_areaSession!, _schematicData?.Data, _schematicTab,
        SchematicPosition.Discipline, SchematicPosition.Page, SchematicItems, AreaHoverIndex.TextProfile, _schematicCrafter);

    /// <summary>ARC-TECHNOLOGY-006: an NPC's crafter facts by identity (ARC-DEV-076; sheet, scheme and effect stat changes), or null.</summary>
    private protected SessionNpcCrafter? AreaNpcCrafter(string entity) =>
        _combatHost is { } host && _areaEffectRules is { } effects && host.Fields(entity) is { } fields
            && AreaAdvancement.Npc(_areaSession, entity, fields, effects) is { } npc ? new SessionNpcCrafter(npc.Loaded, npc.Modifiers) : null;

    // The viewer keeps no inventory locations: every held item is in the bag; the session knows the worn and broken ones.
    private protected static readonly SessionCraftLookup SchematicItems = _ => new SessionCraftFacts(0);

    /// <param name="replaceWindows">ARC-UI-1125: a script's request (the opener 0x56D130 pops whatever mode is on top, SA40): an open window other
    /// than the dialog leaves first, once the window has a view to show (a refusal leaves the open window as it is).</param>
    private protected void OpenSchematics(SessionNpcCrafter? crafter = null, bool replaceWindows = false)
    {
        if (!SchematicsActive || !replaceWindows && !WindowCanOpen(InterfaceMode.Schematic)) return;
        AdoptSchematicData();
        // NC5: an NPC crafter resets the tab, discipline and page on every open (the state is the window's, shared with the hero's).
        if (!ReferenceEquals(_schematicSession, ObjectMark.Of(_areaSession)) || crafter is not null)
        {
            _schematicTab = AreaSchematicTab.Learned; _schematicTabState[0] = (0, 0); _schematicTabState[1] = (0, 0); _schematicSession = ObjectMark.Of(_areaSession);
        }
        _schematicCrafter = crafter;
        var build = BuildSchematics();
        if (build.View is not { } view)
        {
            _schematicCrafter = null;
            _schematicsStatus = build.Refusal switch
            {
                AreaSchematicRefusal.NoHero => "no hero (start with --hero)",
                AreaSchematicRefusal.NoCrafter => "refused: no data of the NPC crafter",
                _ => crafter is null ? "refused: the hero is dead" : "refused: the crafter or the hero is dead",
            };
            GD.Print($"ARC-TECHNOLOGY-005 schematics refused={build.Refusal}");
            RefreshAreaStatus();
            return;
        }
        if (replaceWindows && !ClearWindowsForProgrammaticOpen(InterfaceMode.Schematic, "script schematics")) { _schematicCrafter = null; return; }
        if (_schematicsPanel is null)
        {
            _schematicsPanel = new AreaSchematicsPanel(); AddChild(_schematicsPanel);
            _schematicsPanel.CloseRequested += CloseSchematicsByPlayer;
            _schematicsPanel.TabRequested += SelectSchematicTab;
            _schematicsPanel.DisciplineRequested += SelectSchematicDiscipline;
            _schematicsPanel.PageRequested += TurnSchematicPage;
            _schematicsPanel.AssembleRequested += AssembleSchematic;
            WireSchematicArt(_schematicsPanel);
        }
        // ARC-UI-142: the original's window once its art has read (the first open before that, or without a game folder, shows the diagnostic layout).
        AttachSchematicArt(_schematicsPanel);
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        _schematicMessage = null;
        if (!OpenWindowMode(InterfaceMode.Schematic, () => _schematicsPanel!.Open(view, description => AreaSchematics.Name(description, _hoverNames?.Catalog)), () => _schematicsPanel!.CloseView()))
        {
            _schematicCrafter = null;
            return;
        }
        _schematicsStamp = SchematicStamp(); _schematicsStatus = null;
        // SW3: the window's build plays 3008.
        SchematicSound(BookOpenSound, "schematics open");
        GD.Print($"ARC-TECHNOLOGY-005 schematics open crafter={view.Crafter ?? "hero"} tab={view.Tab} discipline={view.Discipline} page={view.Page}/{view.Pages} record={view.Record} button={view.Button} note={view.Note ?? "none"}");
        RefreshReadyStatus();
    }

    private void SchematicSound(int id, string what)
    {
        if (_schematicSounds.Count == 16) _schematicSounds.Dequeue();
        _schematicSounds.Enqueue(id);
        PlayInterfaceSound(id, what);
    }

    private (ObjectMark, long, AreaSchematicTab, int, int, AreaSchematicData?, SessionNpcCrafter?) SchematicStamp() =>
        (ObjectMark.Of(_areaSession!), _areaSession!.Version.Revision, _schematicTab, SchematicPosition.Discipline, SchematicPosition.Page, _schematicData?.Data, _schematicCrafter);

    /// <summary>SW4: a list tab press acts only from the other tab, keeps each tab's own discipline and page, and plays 3011.</summary>
    private protected void SelectSchematicTab(AreaSchematicTab tab)
    {
        if (!SchematicsOpen || tab == _schematicTab) return;
        _schematicTab = tab; _schematicMessage = null;
        SchematicSound(BookSwitchSound, "schematics tab");
        SyncAreaSchematics();
    }

    /// <summary>SW4: a discipline tab sets the discipline, goes to page 0 and plays 3010.</summary>
    private protected void SelectSchematicDiscipline(int discipline)
    {
        if (!SchematicsOpen || discipline is < 0 or >= AreaSchematics.Disciplines) return;
        _schematicTabState[(int)_schematicTab] = (discipline, 0); _schematicMessage = null;
        SchematicSound(BookPageSound, "schematics discipline");
        SyncAreaSchematics();
    }

    /// <summary>SW4: previous and next move one page and play 3010; the window disables them on the first and last page.</summary>
    private protected void TurnSchematicPage(int by)
    {
        if (!SchematicsOpen || _schematicsPanel!.View is not { } view) return;
        var page = view.Page + by;
        if (page < 0 || page >= view.Pages) return;
        _schematicTabState[(int)_schematicTab] = (SchematicPosition.Discipline, page); _schematicMessage = null;
        SchematicSound(BookPageSound, "schematics page");
        SyncAreaSchematics();
    }

    /// <summary>The assemble button: a refused state shows its text (schematic_text 0 or 1); otherwise the session assembles,
    /// and the completion shows text 2 and plays 3018 + the discipline (SW6). An NPC crafter's assembly takes the components from its
    /// list and puts the products into it (SW7); the viewer has no NPC weight or room model, so its insert check accepts.</summary>
    private protected void AssembleSchematic()
    {
        if (!SchematicsOpen || _schematicsPanel!.View is not { Placeholder: false } view || _schematicData?.Data is null) return;
        if (view.Button != AssemblyButton.CanAssemble) { ShowSchematicMessage(view.ButtonText); Render(); return; }
        if (Assemble(view, _schematicCrafter)) SyncAreaSchematics(force: true);
    }

    private bool Assemble(AreaSchematicsView view, SessionNpcCrafter? npc)
    {
        if (_schematicData?.Data is not { } data || data.Catalog.Read(view.Record).Record is not { } record) return false;
        // ARC-WORLD-085: the products have their prototypes' weight (not saved, so attached before each assembly). ARC-SCRIPT-4040: the schematic data first, any other prototype from the module's, so the session's source is not narrowed
        // to the schematics' prototypes for what it makes later.
        _areaSession!.AttachItemWeights(prototype => data.WeightOf(prototype) ?? PrototypeItems()?.Item(prototype)?.Weight);
        var result = npc is { } crafter
            ? _areaSession!.AssembleSchematicForNpc(_areaSession.Version, crafter, record, SchematicItems, data.Facts, data.Kind, AreaInventoryHost.DiagnosticInsertCheck,
                data.AmmoOf)
            : _areaSession!.AssembleSchematic(_areaSession.Version, record, SchematicItems, data.Facts, data.Kind,
                _inventoryHost?.InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck, data.AmmoOf);
        if (result.Disposition == GameSessionDisposition.Changed)
        {
            ShowSchematicMessage(AreaSchematics.CompletedText(data, AreaHoverIndex.TextProfile) + AreaSchematics.OnGroundText(result, npc is not null));
            SchematicSound(AreaSchematics.CompletedSound(view.Discipline), "schematics assembled");
            GD.Print($"ARC-TECHNOLOGY-005 assembled crafter={view.Crafter ?? "hero"} record={view.Record} made={string.Join(",", result.Made)} ground={string.Join(",", result.OnGround)} consumed={string.Join(",", result.Consumed)}");
        }
        else
        {
            ShowSchematicMessage("not assembled: " + AreaSchematics.Refused(result, npc is not null));
            GD.Print($"ARC-TECHNOLOGY-005 assembly refused={result.Failure}");
        }
        return true;
    }

    /// <summary>Opens the window at a sheet and presses its assemble button; with the hero's character sheet open, where the gamepad builds, the same without the window.</summary>
    /// <returns>What the game says to that; null when the sheet is not there any more.</returns>
    private string? AssembleSheet(AreaSchematicsView sheet)
    {
        if (!SchematicsOpen)
        {
            if (!SheetOpen || _sheetNpc is not null) return null;
            _schematicMessage = null;
            if (sheet.Button != AssemblyButton.CanAssemble) ShowSchematicMessage(sheet.ButtonText); else Assemble(sheet, null);
            return _schematicMessage;
        }
        (_schematicTab, _schematicTabState[(int)sheet.Tab], _schematicMessage) = (sheet.Tab, (sheet.Discipline, sheet.Page), null);
        Render();
        if (_schematicsPanel!.View is { } shown && shown.Record == sheet.Record) AssembleSchematic();
        return _schematicMessage;
    }

    private protected void Render()
    {
        if (BuildSchematics().View is { } view) _schematicsPanel!.Render(view, _schematicMessage);
    }

    // The player closed it (T, Escape, Cancel, the button): the close sound plays (SW3); a teardown closes it silently.
    private protected void CloseSchematicsByPlayer() => EndSchematics(byPlayer: true);

    private void RetireSchematics() { EndSchematics(); _schematicsStatus = null; _schematicScriptOpen = null; }
    private protected void EndSchematics() => EndSchematics(byPlayer: false);

    private protected void EndSchematics(bool byPlayer)
    {
        if (_schematicsPanel is null || !SchematicsOpen) return;
        GD.Print("ARC-TECHNOLOGY-005 schematics closed");
        if (byPlayer) SchematicSound(BookCloseSound, "schematics close");
        CloseWindowMode(InterfaceMode.Schematic); _schematicsStamp = null; _schematicCrafter = null;
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>Per frame while open: a changed or replaced session, another tab, discipline or page, or newly loaded data rebuild
    /// the window; a session that can no longer show it (gone, or its hero died) closes it.</summary>
    private protected void SyncAreaSchematics(bool force = false)
    {
        TakeScriptSchematics();
        if (!SchematicsOpen) { AdoptSchematicData(); return; }
        if (!SchematicsActive) { EndSchematics(); return; }
        AdoptSchematicData();
        var stamp = SchematicStamp();
        if (!force && Equals(stamp, _schematicsStamp)) return;
        _schematicsStamp = stamp;
        if (BuildSchematics().View is { } view) _schematicsPanel!.Render(view, _schematicMessage);
        else EndSchematics();
    }

    /// <summary>
    /// SW8: the start schematic UI requests of the dialog and (ARC-SCRIPT-3565) use-host scripts the viewer ran (<see cref="AreaScriptHost.ResolveSchematic"/>), and
    /// (ARC-TECHNOLOGY-006) a conversation's `su`. The window opens once no palette or other panel outside the stack owns input
    /// (an open dialog or window is replaced, ARC-UI-1467 and ARC-UI-1125; `su` ends its dialog first): the PC's own, or an NPC crafter's from its home map's data.
    /// </summary>
    private protected void TakeScriptSchematics()
    {
        if (_readyMode != TerrainViewerMode.Area) { _schematicScriptOpen = null; return; }
        if (_conversationHost is { } talk) QueueScriptSchematics(talk.Scripts.TakeSchematics());
        if (_useScriptHost is { } use) QueueScriptSchematics(use.Host.TakeSchematics());
        if (_schematicScriptOpen is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession))) { _schematicScriptOpen = null; return; }
        // ARC-UI-1125: an open window does not hold the request (its opener replaces it; the schematic opener toggles, 0x56D130 closes its own open window);
        // the panels outside the stack still do (ARC-UI-1467: an open dialog does not, the opener pops it).
        if (ProgrammaticOpenBlocked) return;
        _schematicScriptOpen = null;
        if (SchematicsOpen) { CloseSchematicsByPlayer(); return; }
        OpenSchematics(pending.Crafter, replaceWindows: true);
    }

    /// <summary>ARC-TECHNOLOGY-006: `su` ended the conversation (<see cref="DialogEndKind.SchematicWindow"/>): the window opens with that NPC
    /// as crafter once nothing else owns input.</summary>
    private protected void QueueDialogSchematics(string npc)
    {
        if (AreaNpcCrafter(npc) is not { } crafter) { _schematicsStatus = "su: no data of the NPC crafter"; RefreshAreaStatus(); return; }
        GD.Print($"ARC-TECHNOLOGY-006 dialog schematics crafter={npc}");
        _schematicScriptOpen = (ObjectMark.Of(_areaSession!), crafter);
    }

    private protected void QueueScriptSchematics(IEnumerable<AreaSchematicScriptOpen> requests)
    {
        foreach (var request in requests)
        {
            GD.Print($"ARC-TECHNOLOGY-005 script schematics crafter={request.Crafter.Code} viewer={request.Viewer.Code} status={request.Status}");
            if (request.Status != AreaSchematicScriptStatus.Open || _areaSession is null) continue;
            if (request.Crafter == request.Viewer) _schematicScriptOpen = (ObjectMark.Of(_areaSession), null);
            else if (AreaNpcCrafter(request.Crafter.Code) is { } crafter) _schematicScriptOpen = (ObjectMark.Of(_areaSession), crafter);
            else { _schematicsStatus = "script 129: no data of the NPC crafter"; RefreshAreaStatus(); }
        }
    }

    /// <summary>The original Technical schematics key (T) acts on its logical key down while an area session exists. Returns true
    /// when the key belongs to it, so it is not reported as a reserved, unimplemented original key.</summary>
    private bool RouteSchematicsKey(WorldKeyDecision decision)
    {
        if (!SchematicsActive || decision.Key != WorldKey.T) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _schematicsStatus = "T ignored: palette, dialog, window or UI focus owns input"; RefreshAreaStatus(); return true; }
        OpenSchematics();
        return true;
    }

    /// <summary>While the window is open it owns every key: T and Escape close it, Tab assembles, on a fresh press.</summary>
    private void HandleSchematicsKey(InputEventKey key)
    {
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed || key.Echo) return;
        if (routed == Key.T && !CharacterKeySilenced(key, routed)) CloseSchematicsByPlayer();
        else if (routed == Key.Tab) _schematicsPanel!.Confirm();
    }

    private void HandleSchematicsPulse(IntentFrame intent)
    {
        if (intent.Cancel) CloseSchematicsByPlayer();
        else if (intent.Confirm) _schematicsPanel!.Confirm();
    }

    private string AreaSchematicsStatus() => !SchematicsActive ? "" : SchematicsOpen ? " | schematics open: T closes"
        : " | T schematics" + (_schematicsStatus is null ? "" : ": " + _schematicsStatus);
}
