using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-046: the hero's level-up messages (docs/rendering/terrain-viewer.md#level-up-messages-arc-ui-046; ledger OL27–OL28). Every
// award passes here (LevelAreaFollowers: hits, kills and the dialogs' queued awards); each level it wrote posts one entry to the
// message log, whose drawing plays the level-up sound 3005 as the original's does. The texts are the player's MES files, loaded in the
// background once per module. ARC-UI-023: the entries go to the original's message log in the bottom strip (ledger ML1–ML8).
public partial class TerrainViewerApp
{
    private protected readonly AreaMessageLog _messageLog = new();
    // The self-test moves the log's real-time clock forward to pass the quiet time after a stored entry (ML2) without waiting.
    private protected long _messageClockShiftForSelfTest;
    private string? _levelTextsModule;
    private Task<(AreaLevelTextsStatus Status, AreaLevelTexts Texts, string Detail)>? _levelTextsTask;
    private AreaLevelTexts? _levelTexts;
    private protected int _levelMessagesPosted;
    // ARC-DEV-4749: what is queued and the order of the entries.
    private readonly AreaHeroMessages _heroMessages = new();
    private HeroMessagesLive? _heroMessagesLive;
    private HeroMessagesLive MessagesLive => _heroMessagesLive ??= new(this);

    /// <summary>Starts loading the level-up texts for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaLevelTexts(TerrainViewerArguments arguments)
    {
        if (_levelTextsModule == arguments.ModulePath) return;
        _levelTextsModule = arguments.ModulePath; _levelTexts = null;
        var module = arguments.ModulePath;
        _levelTextsTask = Task.Run(() => AreaLevelTexts.Load(module));
    }

    /// <summary>The loaded texts, waiting at most <paramref name="wait"/> for a load still running; null while it runs (the entries wait
    /// in the queue), none when the load failed or threw.</summary>
    private protected AreaLevelTexts? LevelTexts(TimeSpan wait)
    {
        if (_levelTexts is not null) return _levelTexts;
        if (_levelTextsTask is not { } task) return AreaLevelTexts.None;
        // A wait on the handle never throws for a faulted task (Task.Wait would).
        if (!task.IsCompleted && !((IAsyncResult)task).AsyncWaitHandle.WaitOne(wait)) return null;
        var (status, texts, detail) = task.IsCompletedSuccessfully ? task.Result
            : (AreaLevelTextsStatus.StackFailed, AreaLevelTexts.None, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _levelTexts = texts; _levelTextsTask = null;
        GD.Print($"ARC-UI-046 level texts status={status} detail={detail}");
        return texts;
    }

    /// <summary>ARC-SCRIPT-1118: the entries of a script run's printed lines. The interface texts are waited for (up to five seconds) only when a line is
    /// a type 1 poison notice, the one type that reads one (<c>intgame.mes</c> 13); the project's label stands in when they do not arrive.</summary>
    private IReadOnlyList<AreaMessageEntry> ScriptLineEntries(IReadOnlyList<AreaPrintedLine> printed) =>
        AreaScriptMessages.Entries(printed, printed.Any(line => line.Type == 1) ? LevelTexts(TimeSpan.FromSeconds(5)) ?? AreaLevelTexts.None : null);

    /// <summary>Queues one message-window entry per level the award wrote and posts them (waiting up to a second for the texts; while
    /// they still load the entries wait and the next frame posts them).</summary>
    private protected void ShowLevelUps(SessionExperienceAward? award) => _heroMessages.Show(MessagesLive, award);

    /// <summary>Posts the waiting entries (<see cref="AreaHeroMessages.Flush"/>), each with its sound.</summary>
    private void FlushLevelUps(TimeSpan wait) => _heroMessages.Flush(MessagesLive, wait);

    private protected int _itemRefusalMessagesPosted;
    private protected int _blessingMessagesPosted;
    private int _encumbranceMessagesPosted;

    private sealed class HeroMessagesLive(TerrainViewerApp app) : IAreaHeroMessagesLive
    {
        public object? Session => app._areaSession;
        public AreaLevelTexts? LevelTexts(TimeSpan wait) => app.LevelTexts(wait);

        public Arcanum.Data.Messages.LogbookTexts? BlessingTexts()
        {
            app.AdoptLogbookTexts();
            return app._logbookTexts?.Texts;
        }

        public SessionEncumbranceChange? EncumbranceChange() => app._areaSession?.QueryHeroEncumbranceChange();
        public IReadOnlyList<SessionBlessingReceipt> TakeBlessingReceipts() => app._areaSession!.TakeBlessingReceipts();
        public IReadOnlyList<SessionItemRefusalReceipt> TakeItemRefusalReceipts() => app._areaSession!.TakeItemRefusalReceipts();
        public void LightCharacterButton() => app.LightCharacterForLevelUp();

        public void ClearMessageWindow()
        {
            app._messageLog.Clear();
            app._gameBarPanel?.MessageLog.Render();
            app.SyncMessagePopup();
        }

        public void PostEncumbrance(AreaMessageEntry entry, SessionEncumbranceChange change)
        {
            app.PostMessage(entry, "encumbrance");
            app._encumbranceMessagesPosted++;
            GD.Print($"ARC-WORLD-087 encumbrance level={change.Level} entries={change.Entries} sequence={change.Sequence}");
        }

        public void PostBlessing(AreaMessageEntry entry, SessionBlessingReceipt receipt)
        {
            app.PostMessage(entry, "blessing");
            app._blessingMessagesPosted++;
            GD.Print($"ARC-UI-3873 received kind={receipt.Kind} number={receipt.Number}");
        }

        public void PostItemRefused(AreaMessageEntry entry, SessionItemRefusalReceipt receipt)
        {
            app.PostMessage(entry, "item refused");
            app._itemRefusalMessagesPosted++;
            GD.Print($"ARC-SCRIPT-3957 item-refused message={receipt.Message}");
        }

        public void PostLevelUp(AreaMessageEntry entry, SessionLevelUp level)
        {
            app.PostMessage(entry, "level up");
            app._levelMessagesPosted++;
            GD.Print($"ARC-UI-046 level-up level={level.Level} points={level.Points} scheme={(level.Scheme is not { } s ? "none" : !s.HasRule ? "no-rule"
                : $"purchases={s.Purchases.Count} completed={s.Completed}")}");
        }
    }

    /// <summary>ARC-WORLD-087: gives the session the rule of effect 158 from the hero's effect tables (none without them); the session
    /// does not save it, so every new or loaded session gets it before its first change.</summary>
    private void AttachAreaEncumbranceEffect()
    {
        if (_areaSession is not { } session) return;
        AttachAreaInnateEffects(session);
        AreaSpellCasterHost.AttachNpcEffectRules(session, _areaEffectRules);
        var rule = _areaEffectRules?.Invoke(Arcanum.Simulation.Items.CarryRules.EffectNumber);
        try { session.AttachEncumbranceEffect(rule is null ? null : SessionEffectDefinition.FromRule(rule)); }
        catch (ArgumentException) { session.AttachEncumbranceEffect(null); GD.Print("ARC-WORLD-087 effect 158 refused: no encumbrance entries"); return; }
        GD.Print($"ARC-WORLD-087 effect 158 {(rule is null ? "missing" : "attached")}");
    }

    /// <summary>ARC-MAGIC-1509: gives the session the rules of the innate effects (race 64 to 74, the woman's 330) from the hero's effect tables, which an NPC's race or gender change by a spell adds (the base stat setter's gender and race cases); the session does not save them.</summary>
    private void AttachAreaInnateEffects(GameSessionOwner session)
    {
        var rules = _areaEffectRules;
        var numbers = Enumerable.Range(GameSessionOwner.RaceEffectBase, 11).Append(GameSessionOwner.FemaleEffectNumber);
        try { session.AttachInnateEffects(rules is null ? null : numbers.Select(number => rules(number)).OfType<Arcanum.Data.Characters.EffectRule>().Select(SessionEffectDefinition.FromRule).ToArray()); }
        catch (ArgumentException) { session.AttachInnateEffects(null); GD.Print("ARC-MAGIC-1509 innate effects refused: no race or gender swap, and no innate resistance changes for the hero (ARC-MAGIC-1700)"); }
    }

    private void SyncLevelMessageSession() => _heroMessages.Sync(MessagesLive);

    /// <summary>A session that ends (not carried by a map transfer) empties the window when the entries are its own.</summary>
    private void EndLevelMessages(GameSessionOwner? session) => _heroMessages.End(MessagesLive, session);

    /// <summary>Empties the log and drops the queued entries (another session, or the native smoke's own entries).</summary>
    private protected void ClearLevelMessages() => _heroMessages.Clear(MessagesLive);

    private protected long MessageLogNow => (long)Time.GetTicksMsec() + _messageClockShiftForSelfTest;

    /// <summary>ARC-UI-023: posts an entry to the message log and plays the sound its drawing plays (ML5).</summary>
    /// <param name="ofPointer">The entry explains what lies under the pointer: the HUD of the pad does not show it (ARC-GPAD-6599).</param>
    /// <param name="toldByPad">A notice of the pad tells the same already: its HUD does not show the entry either.</param>
    private protected AreaMessagePost PostMessage(AreaMessageEntry entry, string what, bool ofPointer = false, bool toldByPad = false)
    {
        if (!ofPointer && !toldByPad) _pad.Hud.Tell(entry);
        var post = _messageLog.Post(entry, MessageLogNow);
        // ARC-DEV-051: a stored entry is a session event of the bug report's log.
        if (entry.Stored) BugReportLog.Process.Add(BugReportLineKind.Event, $"message log {entry.Kind}: {entry.Title} {entry.Line} {entry.Detail}");
        if (post.Sound is { } sound) PlayInterfaceSound(sound, what);
        _gameBarPanel?.MessageLog.Render();
        if (post.Shown && _messageLog.Shown is { } drawn) DrawMessagePopup(drawn);
        return post;
    }
}

public partial class TerrainViewerApp
{
}
