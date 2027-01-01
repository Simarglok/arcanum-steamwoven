using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>ARC-SCRIPT-5363: what every <see cref="DialogStage"/> of a walk shares: the installed texts and hero a talk reads (read once), or nothing installed for a synthetic check.</summary>
/// <param name="Content">The module's scripts, which a "return to script" response resumes; null: a resume is refused as unavailable.</param>
/// <param name="Texts">The generated lines, skill names, areas and quest replies.</param>
/// <param name="Items">The item prototypes (the newspaper a vendor gives), read one caller at a time.</param>
/// <param name="Hero">A pre-made hero with its experience rules; null: the scenario kit's invented one, with no experience tables (an <c>xp</c> action is then not admitted).</param>
/// <param name="Blessings">The texts that name the effect of a script's blessing or curse.</param>
public sealed record DialogStageData(ScriptContent? Content, AreaGreetingTexts Texts, AreaPrototypeItems? Items, AreaHeroLoad? Hero, LogbookTexts? Blessings = null)
{
    public static DialogStageData Synthetic { get; } = new(null, new(AreaGreetingTextsStatus.StackFailed, null, [], "synthetic"), null, null);

    /// <summary>Reads the installed game in <paramref name="root"/> through <paramref name="stack"/>, which the caller keeps open.</summary>
    public static DialogStageData Installed(string root, ContentStack stack)
    {
        var content = ScriptContent.Over(stack);
        var hero = AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Find("half-elf-male")!);
        if (hero.Status != AreaHeroStatus.Ready) throw new InvalidOperationException("DIALOG_STAGE_HERO");
        var texts = AreaGreetingTexts.Load(content.Plan);
        if (texts.Status != AreaGreetingTextsStatus.Ready) throw new InvalidOperationException("DIALOG_STAGE_TEXTS");
        return new(content, texts, new AreaPrototypeItems(stack), hero, AreaLogbook.LoadTexts(Path.Combine(root, "modules", "Arcanum.dat")).Texts);
    }

    /// <summary>The same data with a script content of its own over <paramref name="stack"/>: a content checks every file it has read again before each script run, so a long walk takes a fresh one per file.</summary>
    public DialogStageData WithOwnContent(ContentStack stack) => this with { Content = ScriptContent.Over(stack) };

    internal CombatFields? PrototypeFields(int prototype) { if (Items is null) return null; lock (Items) return Items.Fields(prototype); }

    internal AreaPrototypeItem? Item(int prototype) { if (Items is null) return null; lock (Items) return Items.Item(prototype); }

    internal AreaPrototypeItem? ScriptItem(int number) { if (Items is null) return null; lock (Items) return Items.ScriptItem(number); }
}

/// <summary>
/// ARC-SCRIPT-5363 (epic #4341, layer 2): one NPC and the hero on an empty field, so a dialog file opens without the map that holds its NPC. The NPC is a synthetic holder whose dialog script bears the file's
/// number; the session, the inventory, combat and AI hosts, the conversation host and the dialog flow are the game's own. No window, voice or bubble; the flow's log lines go to <paramref name="log"/>.
/// </summary>
public sealed class DialogStage : IDialogFlowLive, IDisposable
{
    private const int RuntimeMap = 1, Side = 64, NpcPrototype = 28359, HealingItem = 15199;
    private static readonly CellCoord HeroCell = new(14, 20), NpcCell = new(10, 20);
    private static readonly AreaObjectKey Key = new(new string('a', 64), RuntimeMap, AreaSourceKind.Mobile, 1, 0, 0, new string('a', 64), 100);
    private static readonly AreaStepSnapshot Field = OpenField();

    private readonly AreaUseScriptHost _use;
    private readonly AreaAiHost _ai;
    private readonly AreaSpeaker _speaker;
    private readonly Action<string> _log;

    public DialogStage(int script, DialogStageData data, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(data);
        _log = log ?? throw new ArgumentNullException(nameof(log));
        var row = Holder(script);
        var entity = AreaConversationState.EntityId(row);
        _speaker = new(0, row, script, NpcCell.X, NpcCell.Y);
        var sector = new AreaSectorCoordinate(0, 0);
        var snapshot = new AreaSnapshot(new object(), 1, new AreaSourcePlan(5000, RuntimeMap, sector, 0, "maps/dialog-stage", [new AreaInputIdentity(new(AreaSourceRole.Module), 1, new string('a', 64))], []),
            [], [], [row], [], new AreaReconciliation(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), []);
        Session = QuestSession.Create(RuntimeMap, new(HeroCell.X, HeroCell.Y), premade: data.Hero);
        var map = new AreaInventoryMap(RuntimeMap, new([new(entity, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [entity] = row });
        var inventory = new AreaInventoryHost([map], scripts: data.Content, prototypeFields: data.PrototypeFields) { EffectRules = data.Hero?.Effects };
        Session.AttachItemScripts(prototype => data.Item(prototype)?.Scripts);
        if (inventory.Attach(Session) != GameSessionFailure.None) throw new InvalidOperationException("DIALOG_STAGE_INVENTORY");
        // The holder has a healing item, without which its heal replies are never offered (ledger DSV4).
        if (data.Item(HealingItem) is { } healing && Session.AddItemToNpc(Session.Version, entity, healing.Kind, inventory.InsertCheck).Disposition == GameSessionDisposition.Rejected)
            throw new InvalidOperationException("DIALOG_STAGE_HEALING_ITEM");
        var combat = WorldAssembly.Combat(inventory, () => Session, data.PrototypeFields);
        SessionEffectDefinition? Blessing(SessionBlessingKind kind, int number) => AreaLogbook.BlessingEffect(data.Blessings, data.Hero?.Effects, kind, number);
        _ai = new AreaAiHost(Session, AreaAiEmptyScene.On(RuntimeMap, new AreaChart(0, 0, new(0, 0), "DIALOG_STAGE") { MinimumCell = -Side, MaximumCell = 2 * Side - 1 }, Field, [new(entity, row, NpcCell)], combat, () => HeroCell) with
        {
            // The holder never turns on the hero by itself (its will-KOS script would say so): the hostile check after a reply would end the talk before the reply's own transition.
            WillKos = (_, _) => false,
        }, new AreaEventWorld(() => combat, () => Host), new AreaCombatWorld(RuntimeMap, () => [], _ => null));
        // Before the use host: the item script host it is given takes the shown map's scripts as they are linked then.
        WorldAssembly.LinkInventoryScripts(inventory, () => _use);
        inventory.BlessingEffects = Blessing;
        var aiHooks = WorldAssembly.ScriptAi(() => _ai);
        SessionCritterCombat? NpcCombat(string id) => combat.Build(Session, id).Combat;
        bool Kill(string npc) => WorldAssembly.KillByScript(Session, RuntimeMap, new ScrObjectRef(RuntimeMap, npc), NpcCombat) is { } killed && WorldAssembly.Killed(killed);
        _use = new AreaUseScriptHost(Session, RuntimeMap, [row], [map], data.Content, AreaScriptEmptyWorld.World with { PcCell = () => HeroCell, Item = data.ScriptItem, MapArea = () => (0, false),
            Kill = obj => Kill(obj.Code), CanKill = obj => WorldAssembly.CanKillByScript(RuntimeMap, obj, NpcCombat), CritterCell = _ => NpcCell, ScriptWalk = aiHooks.Walk, ScriptAnimate = aiHooks.Animate,
            ScriptAttack = (attacker, victim) => $"{_ai.ScriptAttack(attacker, victim)}", ScriptReaction = aiHooks.Reaction, ScriptCast = WorldAssembly.ScriptCast(() => _ai, (_, _, _, _) => "cast"),
            CanSee = aiHooks.CanSee, CanHear = aiHooks.CanHear, StandardReaction = aiHooks.StandardReaction,
            // A teleport leaves the stage: it is taken, and nothing arrives.
            NpcTeleportRefusal = _ => null, RequestNpcTeleport = _ => { } }) { BlessingEffects = Blessing, ItemScripts = inventory.ItemScripts(Session) };
        CanSpeak = new(() => Session, () => combat, () => _ai, _ => false);
        // The follow facts let the holder join: whether an installed NPC would follow this hero is the party rules' question, not the dialog file's.
        var facts = new AreaCompanionFacts(NpcPrototype, script, new FollowThresholds(0, 2000, 2000, 100), 1, 0, 0);
        Host = new AreaConversationHost(snapshot, new SessionMapId(RuntimeMap), [_speaker], data.Content, Session, party: true, inventory, companions: _ => facts)
        {
            GreetingTexts = data.Texts,
            HeroAttack = npc => _ai.OrderAttack(new CompanionOrderAttack(SessionCombatant.Hero, SessionCombatant.Critter(npc), Arcanum.Simulation.Ai.Loudness.Normal, Arcanum.Simulation.Ai.AttackEventFlags.None)),
            SpreadOutStart = npc => _ai.StartSpreadOut(npc),
            NpcHostile = npc => _ai.HostileToHero(npc),
            SpeakerCanSpeak = speaker => CanSpeak.DialogStart(speaker) == CanSpeakRules.Free,
            HealerHost = () => _ai,
            SpellName = spell => $"spell {spell}",
            KillNpc = Kill,
            GiveHeroItem = prototype => _use.GiveHeroPrototypeItem(prototype, inventory.InsertCheck),
            WorldMapAvailable = () => true,
            SpeakerCell = _ => (NpcCell.X, NpcCell.Y),
        };
        WorldAssembly.LinkTalkScripts(Host, () => _use);
        Host.Scripts.BlessingEffects = Blessing;
        Host.Scripts.HeroTeleportRefusal = _ => null;
        Host.Scripts.RequestHeroTeleport = _ => { };
        Flow = new AreaDialogFlow(this);
    }

    public GameSessionOwner Session { get; }
    public AreaConversationHost Host { get; }
    public AreaDialogFlow Flow { get; }
    public AreaCanSpeak CanSpeak { get; }

    /// <summary>The conversation whose window would be open, or null.</summary>
    public DialogConversation? Open { get; private set; }

    /// <summary>The record the talk was opened at.</summary>
    public int Node { get; private set; }

    /// <summary>What the speaker's dialog script answered when the talk returned to it: the line and the start status; null while none did.</summary>
    public string? Resumed { get; private set; }

    /// <summary>The holder follows the hero and waits, the standing an unwait (<c>uw</c>) needs.</summary>
    public void HolderWaits()
    {
        var entity = AreaConversationState.EntityId(_speaker.Row);
        if (Session.ForceJoinParty(Session.Version, entity).Disposition == GameSessionDisposition.Rejected || Session.WaitParty(Session.Version, entity).Disposition == GameSessionDisposition.Rejected)
            throw new InvalidOperationException("DIALOG_STAGE_WAIT");
    }

    /// <summary>Opens <paramref name="document"/> at its NPC record <paramref name="node"/> through the dialog flow; the conversation, also one that ended or stopped at its start.</summary>
    /// <param name="callerLine">The line of the holder's script whose dialog action opens the talk: a response of 0 resumes the script after it.</param>
    public DialogConversation Begin(DlgDocument document, int node, int callerLine = 0)
    {
        Node = node;
        var start = Host.BeginDocument(_speaker, new(Host.Scripts.Pc, Host.Scripts.Object(_speaker), _speaker.ScriptId, callerLine, node), document);
        var conversation = start.Conversation ?? throw new InvalidOperationException($"DIALOG_STAGE_START {start.Status}");
        Flow.PresentTalkStart(Host, _speaker, start, replaceWindows: false);
        return conversation;
    }

    /// <summary>Chooses an offered reply of the open conversation as the dialog window does, and closes the window when the talk ended.</summary>
    public DialogConversationSelectStatus Choose(DialogOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        var conversation = Open ?? throw new InvalidOperationException("DIALOG_STAGE_CLOSED");
        var status = conversation.Select(option.Token).Status;
        if (conversation.Phase == DialogConversationPhase.Ended) Flow.EndConversation(conversation, resume: true);
        return status;
    }

    public void Dispose() => Session.Dispose();

    private static AreaStepSnapshot OpenField()
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < Side; x++)
            for (var y = 0; y < Side; y++)
                terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "DIALOG_STAGE");
        return new(new(AreaStepInputKind.Structural, "arc-script-5363-dialog-stage", [], "d"), 1, [(0, 0)], terrain, new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    // An invented human NPC: every primary stat 20, level 1, 20 hit points, no flags, faction or items; its one script is the dialog point's.
    private static AreaObjectRecord Holder(int script)
    {
        static AreaFieldValue One(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        static AreaFieldValue Many(int slot, params long[] values) => new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
        static AreaFieldValue None(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
        return new(Key, 0, 16, NpcPrototype, "p", "p", "r", "s", AreaScope.Core, null, NpcCell.X, NpcCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            One(0, 0x20000000), One(18, 0), One(19, 0), One(21, 1), One(22, 2), One(25, 0), One(26, 20), One(27, 0), One(28, 0), One(29, 4), Many(30),
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [0, 0, script])], null),
            One(36, 0), One(37, 0), Many(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Many(39, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8), Many(40), Many(41), One(42, 10), One(43, 0), One(44, 0), One(45, 0), None(46), None(47),
            One(57, 0), One(63, 0), One(69, 0), One(71, 0), One(74, 10), One(75, 10), One(80, 0), One(81, 0), One(82, 0), One(84, 50), One(85, 0), One(89, 0), Many(92),
        ], true, true, true);
    }

    AreaConversationHost? IDialogFlowLive.Host => Host;
    public AreaConversationHost? HostOf(AreaSpeaker speaker) => Host;
    public int ShownMap => RuntimeMap;
    public bool ConversationOpen => Open is not null;
    public bool HeroDownForDialog => false;
    public bool ProgrammaticOpenBlocked => false;
    public bool HeroHeldInCombatMode => false;
    public bool SpeakerSilentDead(AreaSpeaker speaker) => false;
    public bool CanStart(bool replaceWindows) => true;
    public bool CanOpenWindow() => true;
    public bool LeaveCombatModeForDialog() => true;
    public bool ScriptedStartHeld(ScrDialogStart dialog, AreaSpeaker speaker) => false;
    public void ScriptedStarting() { }
    public void StartRan() { }
    public void ShowPair(AreaSpeaker speaker) { }
    public void OpenWindow(AreaSpeaker speaker, AreaConversationStart start) => Open = start.Conversation;
    public void CloseWindow(AreaSpeaker? speaker) => Open = null;
    public bool ClearWindowsForOpen(string who) => true;
    public void AdmitCompanionSpeakers() { }
    public void Quarantine() { }
    public void SpeakFinalLine(DialogConversation conversation, bool bubble) { }
    public void ShowGreeting(AreaSpeaker speaker, AreaConversationStart start) { }
    public void DeadTalkEnded(AreaSpeaker speaker, AreaConversationStart start) { }
    public void ReleaseVoice() { }
    public void CompanionsChanged() { }
    public void ExpireBubble(AreaSpeaker? speaker) { }
    public void WindowEnd(DialogConversation conversation, AreaConversationHost host) { }
    public void Log(string line) => _log(line);
    public void Notice(string? notice) { }
    public void Refresh() { }
    public void Report(string kind, AreaSpeaker speaker, string? detail = null) { if (kind == "resumed") Resumed = detail; }
}
