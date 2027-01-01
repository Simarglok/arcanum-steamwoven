using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-088: the character sheet of the dialog's NPC (the reply action c-e, ledger WN1, WN2, CHW24). The talk ends, the dialog text clears and the
// sheet opens for the NPC in the original's mode 2: the same window as the hero's C sheet over the NPC's values, with no + or − button, no editor
// snapshot, the next spell grey, no pause. The sheet closes as the hero's does (C, a release in the close rectangle); the dialog does not resume.
// ARC-UI-1127 (E8-g, the Identify window of the critter, ledger XR2): Read Aura (spell 7) and any other cast whose Identify component lands on an NPC open the same read-only sheet (the cast host's IdentifyCritter event, the
// target named by the cast host's id): the cast ends and the sheet opens once nothing else owns input, like the dialog's. The hero as the target keeps the message line (its own sheet is the C key).
public partial class TerrainViewerApp
{
    private (ObjectMark Session, AreaConversationHost Host, string Entity, int Speaker)? _npcSheetPending;
    private protected AreaNpcSheetPages? _sheetNpc;
    private protected string? _sheetNpcStatus;
    // ARC-UI-1127: the critter an Identify cast named (session, the cast host's id, its map row) waits here until nothing else owns input.
    private (ObjectMark Session, string Entity, AreaObjectRecord Row)? _identifySheetPending;
    // ARC-RES-1327 (E8-g, ledger XR3, XR4): the container an Identify cast named waits for its inventory window in mode 4 (See Contents), the item for its description window.
    private (ObjectMark Session, AreaInventoryTarget Target)? _identifyContainerPending;
    private (ObjectMark Session, string Item)? _identifyItemPending;
    /// <summary>The last Identify container window's entity and whether it opened, for the smoke.</summary>
    internal (string Entity, bool Opened)? LastIdentifyContentsForSelfTest { get; private set; }
    // ARC-UI-1411 (ledger XR4): the portal or scenery an Identify cast named waits for its object window (the hover window's, 0x57CCF0).
    private (ObjectMark Session, AreaObjectKey Key)? _identifyObjectPending;
    /// <summary>The last Identify portal or scenery window's object type and whether the object window was drawn for it, for the smoke.</summary>
    internal (AreaObjectKey Key, bool Shown)? LastIdentifyObjectForSelfTest { get; private protected set; }
    /// <summary>The last Identify item description's item and whether the item window was drawn for it, for the smoke.</summary>
    internal (string Item, bool Shown)? LastIdentifyDescriptionForSelfTest { get; private protected set; }

    /// <summary>The last Identify sheet's entity and whether it opened, for the smoke.</summary>
    internal (string Entity, bool Opened)? LastIdentifySheetForSelfTest { get; private set; }

    /// <summary>A cast host log entry of an Identify on an NPC (ledger XR2): the read-only sheet is queued for it (the hero as the target has its own C sheet and keeps the message line).</summary>
    private void TakeIdentifyEvent(SpellCastEvent entry)
    {
        if (entry.Kind == SpellCastEventKind.IdentifyContainer && entry.Object is { } container && _areaSession is { } containerSession)
        {
            // ARC-RES-1327 (XR3): the container's own row names its inventory target (the open is the window's mode 4, with no lock test).
            if (_spellCastMap?.Row(container) is not { } containerRow || _inventoryHost?.Target(containerSession, CurrentAreaMap, containerRow.Key) is not { Kind: AreaInventoryTargetKind.Container } target)
            { GD.Print($"ARC-RES-1327 identify container={container} is no standing container of the shown map"); return; }
            GD.Print($"ARC-RES-1327 identify contents queued entity={container}");
            _identifyContainerPending = (ObjectMark.Of(containerSession), target);
            return;
        }
        if (entry.Kind == SpellCastEventKind.IdentifyItem && entry.Value is Arcanum.Data.Combat.CombatFieldReader.PortalType or Arcanum.Data.Combat.CombatFieldReader.SceneryType
            && entry.Object is { } named && _areaSession is { } objectSession)
        {
            // ARC-UI-1411 (XR4): a portal or scenery goes to the hover window's object window by its map row.
            if (_spellCastMap?.Row(named) is not { } namedRow) { GD.Print($"ARC-UI-1411 identify object={named} has no map row here"); return; }
            GD.Print($"ARC-UI-1411 identify object window queued object={named}");
            _identifyObjectPending = (ObjectMark.Of(objectSession), namedRow.Key);
            return;
        }
        if (entry.Kind == SpellCastEventKind.IdentifyItem && entry.Value is >= 5 and <= 14 && entry.Object is { } item && _areaSession is { } itemSession)
        {
            // ARC-RES-1327 (XR4): an item (types 5..14) goes to the item window of the hover window (0x57CCF0); Divine Magick has marked it identified before this entry.
            GD.Print($"ARC-RES-1327 identify description queued item={item}");
            _identifyItemPending = (ObjectMark.Of(itemSession), item);
            return;
        }
        if (entry.Kind != SpellCastEventKind.IdentifyCritter || entry.Object is not { } id || id == SessionSpellCaster.Hero || _areaSession is null) return;
        if (_spellCastMap?.Row(id) is not { } row) { GD.Print($"ARC-UI-1127 identify critter={id} has no map row here"); return; }
        GD.Print($"ARC-UI-1127 identify sheet queued entity={id}");
        _identifySheetPending = (ObjectMark.Of(_areaSession), id, row);
    }

    private void TakeIdentifyWindows()
    {
        if (_identifyItemPending is { } described)
        {
            _identifyItemPending = null;
            if (_areaSession is { } session && ReferenceEquals(described.Session, ObjectMark.Of(session)) && SheetActive)
            {
                DescribeItem(session, described.Item);
                LastIdentifyDescriptionForSelfTest = (described.Item, _messageLog.Shown is { Kind: AreaMessageKind.Item });
            }
        }
        if (_identifyObjectPending is { } named)
        {
            _identifyObjectPending = null;
            if (ReferenceEquals(named.Session, ObjectMark.Of(_areaSession)) && SheetActive)
            {
                var drawn = DescribeObject(named.Key, _gameBarPanel, pointer: false);
                GD.Print($"ARC-UI-1411 identify object window object={named.Key} drawn={drawn}");
                LastIdentifyObjectForSelfTest = (named.Key, drawn && _messageLog.Shown is { Kind: AreaMessageKind.Object });
            }
        }
        if (_identifyContainerPending is not { } contents) return;
        if (!ReferenceEquals(contents.Session, ObjectMark.Of(_areaSession)) || !SheetActive) { _identifyContainerPending = null; return; }
        if (WorldModal || SheetOpen) return;
        _identifyContainerPending = null;
        OpenContainerContents(contents.Target);
        LastIdentifyContentsForSelfTest = (contents.Target.Entity, ContentsWindow);
    }

    private void TakeIdentifySheet()
    {
        TakeIdentifyWindows();
        if (_identifySheetPending is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession)) || !SheetActive) { _identifySheetPending = null; return; }
        if (WorldModal || SheetOpen) return;
        _identifySheetPending = null;
        OpenNpcSheet(() => BuildNpcSheet(pending.Row, pending.Entity), pending.Entity);
        LastIdentifySheetForSelfTest = (pending.Entity, SheetOpen && _sheetNpc is not null);
    }

    /// <summary>A c-e reply ended the conversation (<see cref="Arcanum.Scripting.Dialog.DialogEndKind.NpcSheetWindow"/>): the sheet opens for the speaker once nothing else owns input.</summary>
    private protected void QueueDialogNpcSheet(AreaConversationHost host, (string Entity, int Speaker) speaker)
    {
        GD.Print($"ARC-UI-088 dialog npc sheet speaker={speaker.Entity}");
        _npcSheetPending = (ObjectMark.Of(_areaSession!), host, speaker.Entity, speaker.Speaker);
    }

    private protected void TakeDialogNpcSheet()
    {
        TakeIdentifySheet();
        if (_npcSheetPending is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession)) || !SheetActive) { _npcSheetPending = null; return; }
        if (WorldModal) return;
        _npcSheetPending = null;
        OpenNpcSheet(pending.Host, pending.Entity, pending.Speaker);
    }

    /// <summary>The NPC's sheet pages from the speaker's stored fields (null with the reason in <see cref="_sheetNpcStatus"/>).</summary>
    private AreaNpcSheetPages? BuildNpcSheet(AreaConversationHost host, string entity, int speaker)
    {
        if (speaker < 0 || speaker >= host.Speakers.Count) { _sheetNpcStatus = "no data of the speaker"; GD.Print("ARC-UI-088 npc sheet refused: no data of the speaker"); return null; }
        return BuildNpcSheet(host.Speakers[speaker].Row, entity);
    }

    /// <summary>The NPC's sheet pages from the stored fields of its map row (null with the reason in <see cref="_sheetNpcStatus"/>).</summary>
    private protected AreaNpcSheetPages? BuildNpcSheet(AreaObjectRecord row, string entity)
    {
        AreaNpcSheetPages? Refuse(string why) { _sheetNpcStatus = why; GD.Print($"ARC-UI-088 npc sheet refused: {why}"); return null; }
        var session = _areaSession!;
        if (CombatFieldReader.Read(row).Fields is not { } fields) return Refuse("no data of the speaker");
        if (_areaEffectRules is not { } effects) return Refuse("no effect rules (start with --hero)");
        // ARC-MAGIC-1475: the advancement starts from the base stats a spell wrote into the NPC; the sheet lays the written stats and resistances over the stored fields itself.
        if (AreaAdvancement.Npc(session, entity, fields, effects) is not { } loaded) return Refuse("the speaker gives no admissible sheet");
        AdoptSkillTexts();
        var name = AreaNpcSheet.NameOf(row, _hoverNames?.Catalog) ?? entity;
        var life = _combatHost is { } combat ? AreaLife.Of(session, combat, entity) : null;
        // ARC-UI-1791 (ledger CHW25, 0x553D10): an NPC the local PC leads that stores a portrait shows it (a file that does not read leaves the slot empty); any other NPC shows its icon.
        var pages = AreaNpcSheet.Build(session, name, fields, loaded, life, _combatHost?.Worn(session, entity), _skillTexts?.Texts, AreaHoverIndex.TextProfile, ShownPortrait(row)) ?? Refuse("the speaker is not a critter");
        _sheetNpcPortrait = pages?.View.PortraitId;
        return pages;
    }

    // ARC-UI-1791: the stored portrait the NPC sheet just built shows in its slot (null: the icon or nothing).
    private int? _sheetNpcPortrait;

    private AreaSpellsPageView? NpcSpells(int? college = null) => _sheetNpc?.Spells(_spellData?.Data, college ?? _sheetCollege, _areaSession!.AutoLevel?.SpellWillpower ?? AutoLevelRules.DefaultSpellWillpower, _areaSession.Rules.Interface.MasteredSpellCostToldShort);

    private void OpenNpcSheet(AreaConversationHost host, string entity, int speaker) =>
        OpenNpcSheet(() => BuildNpcSheet(host, entity, speaker), entity);

    private protected void OpenNpcSheet(Func<AreaNpcSheetPages?> build, string entity)
    {
        if (!SheetActive || !WindowCanOpen(InterfaceMode.Character)) return;
        // The original's open refuses for a dead local PC (0x45D8D0 on the PC, CHW24).
        if (_areaSession!.QueryHeroLife() is not { Status.IsDead: false }) { _sheetNpcStatus = "refused: the hero is dead"; return; }
        AdoptSpellData();
        if (build() is not { } npc) { RefreshAreaStatus(); return; }
        EnsureSheetPanel();
        AttachSheetArt(_sheetPanel!);
        if (_sheetNpcPortrait is { } portrait) LoadPortraits([portrait]);
        _sheetPanel!.SetPortrait(_sheetNpcPortrait is { } shown ? PortraitTexture(shown) : null);
        QuarantineWorld(); _quickKeys.Reset();
        _sheetNpc = npc; _sheetPanel.ReadOnly = true;
        // ARC-UI-3364 (CHW28): tested once, at the open.
        _sheetPanel.CycleShown = SheetCycleTarget(entity, next: true) is not null;
        if (!OpenWindowMode(InterfaceMode.Character, () => _sheetPanel!.Open(npc.View, npc.Skills, NpcSpells(), npc.Stats, npc.Tech, NpcSchemes()), () => { _sheetPanel!.CloseView(); ResetNpcSheet(); }))
        {
            ResetNpcSheet();
            return;
        }
        // The end of the original's open (0x5597C0): what the shown critter does is interrupted; without an AI host only a companion's own walk can run.
        if (AreaAiHostNow() is { } ai) ai.InterruptForSheet(entity); else _areaCompanions?.EndWalk(entity);
        _sheetStamp = (ObjectMark.Of(_areaSession!), _areaSession!.Version.Revision); _sheetStatus = null; _sheetNpcStatus = null;
        GD.Print($"ARC-UI-088 npc sheet open entity={entity} name={npc.View.Name} level={npc.View.Level} unspent={npc.View.UnspentPoints}");
        RefreshReadyStatus();
    }

    /// <summary>The next open is the hero's (or another NPC's): the panel shows its buttons again.</summary>
    private void ResetNpcSheet()
    {
        _sheetNpc = null;
        if (_sheetPanel is not null) { _sheetPanel.ReadOnly = false; _sheetPanel.CycleShown = false; }
    }

    /// <summary>ARC-UI-3364 (ledger CHW28): the follower an arrow of <paramref name="entity"/>'s sheet switches to, or null (no arrows). PROJECT: a follower with no body on the shown map has no sheet here and is passed by.</summary>
    private protected string? SheetCycleTarget(string entity, bool next) =>
        _areaSession is { } session ? AreaNpcSheetCycle.Step(session, entity, next, candidate => SheetFollower(candidate) is not null) : null;

    private protected AreaSpeaker? SheetFollower(string entity) => _areaCompanions?.Companions.FirstOrDefault(companion => companion.Entity == entity)?.Speaker;

    /// <summary>ARC-UI-3364 (0x55B0E0): an arrow was released: the sheet closes and opens for the previous or next follower, on the skills page. PROJECT: a follower whose sheet does not build leaves the sheet as it is
    /// (the original closes before it opens).</summary>
    private void SheetCycle(bool next)
    {
        if (!SheetOpen || _sheetNpc is not { } shown || SheetCycleTarget(shown.Entity, next) is not { } entity || SheetFollower(entity) is not { } speaker) return;
        GD.Print($"ARC-UI-3364 sheet cycle next={next} from={shown.Entity} to={entity}");
        var portrait = _sheetNpcPortrait;
        if (BuildNpcSheet(speaker.Row, entity) is not { } pages) { _sheetNpcPortrait = portrait; RefreshAreaStatus(); return; }
        EndSheet();
        OpenNpcSheet(() => pages, entity);
    }
}
