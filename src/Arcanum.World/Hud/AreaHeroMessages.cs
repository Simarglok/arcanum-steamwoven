using Arcanum.Data.Messages;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>What the hero's message entries read and write (ARC-DEV-4749), for <see cref="AreaHeroMessages"/>.</summary>
public interface IAreaHeroMessagesLive
{
    /// <summary>The running session, compared by identity; null between loads.</summary>
    object? Session { get; }
    /// <summary>The level-up texts, waiting at most <paramref name="wait"/> for a load still running; null while it runs.</summary>
    AreaLevelTexts? LevelTexts(TimeSpan wait);
    /// <summary>The logbook texts of the blessings and curses; null until they are there.</summary>
    LogbookTexts? BlessingTexts();
    SessionEncumbranceChange? EncumbranceChange();
    IReadOnlyList<SessionBlessingReceipt> TakeBlessingReceipts();
    IReadOnlyList<SessionItemRefusalReceipt> TakeItemRefusalReceipts();
    void LightCharacterButton();
    /// <summary>Empties the message window.</summary>
    void ClearMessageWindow();
    void PostEncumbrance(AreaMessageEntry entry, SessionEncumbranceChange change);
    void PostBlessing(AreaMessageEntry entry, SessionBlessingReceipt receipt);
    void PostItemRefused(AreaMessageEntry entry, SessionItemRefusalReceipt receipt);
    void PostLevelUp(AreaMessageEntry entry, SessionLevelUp level);
}

/// <summary>
/// ARC-UI-046: the order of the hero's message entries. One flush posts the latest encumbrance change, then the received blessings and curses, then the refused
/// items, then the queued level-ups. An entry waits for its texts, so it is posted at most once; a different session than the one the entries belong to empties
/// the window and the queue.
/// </summary>
public sealed class AreaHeroMessages
{
    private readonly List<SessionLevelUp> _levelUps = [];
    // The session the window's entries and the queue belong to: a map transfer carries it, a quick load or a new game replaces it.
    private object? _session;
    // ARC-WORLD-087: the last encumbrance change shown, by session (a quick load or a new game starts its own count).
    private (object Session, long Sequence)? _encumbranceShown;

    /// <summary>Queues one entry per level the award wrote and flushes, waiting up to a second for the texts.</summary>
    public void Show(IAreaHeroMessagesLive live, SessionExperienceAward? award)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (award?.LevelUps is not { Count: > 0 } levels) return;
        Sync(live);
        // ARC-UI-1364 (GB15): the level-up lights the Character button as it is written, before its message is posted (0x4A69C0).
        live.LightCharacterButton();
        _levelUps.AddRange(levels);
        Flush(live, TimeSpan.FromSeconds(1));
    }

    public void Flush(IAreaHeroMessagesLive live, TimeSpan wait)
    {
        ArgumentNullException.ThrowIfNull(live);
        FlushEncumbrance(live, wait);
        FlushBlessings(live);
        FlushItemRefusals(live, wait);
        Sync(live);
        if (_levelUps.Count == 0 || live.LevelTexts(wait) is not { } texts) return;
        // Taken off the queue first: an entry is posted at most once.
        var batch = _levelUps.ToArray();
        _levelUps.Clear();
        foreach (var level in batch) live.PostLevelUp(AreaLevelMessages.Compose(level, texts), level);
    }

    /// <summary>A different session than the one the entries belong to (a quick load, a new game) empties the window and the queue;
    /// a session a map transfer carries keeps them, and none (between loads) changes nothing.</summary>
    public void Sync(IAreaHeroMessagesLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Session is not { } session || ReferenceEquals(session, _session)) return;
        if (_session is not null) Clear(live);
        _session = session;
    }

    /// <summary>A session that ends (not carried by a map transfer) empties the window when the entries are its own.</summary>
    public void End(IAreaHeroMessagesLive live, object? session)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (session is null || !ReferenceEquals(session, _session)) return;
        Clear(live);
        _session = null;
    }

    /// <summary>Empties the window and drops the queued entries.</summary>
    public void Clear(IAreaHeroMessagesLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        _levelUps.Clear();
        live.ClearMessageWindow();
    }

    /// <summary>ARC-WORLD-087: one entry for the latest level when several changes came between two frames, as the window shows only the last.</summary>
    private void FlushEncumbrance(IAreaHeroMessagesLive live, TimeSpan wait)
    {
        if (live.Session is not { } session || live.EncumbranceChange() is not { } change) return;
        if (_encumbranceShown is { } shown && ReferenceEquals(shown.Session, session) && shown.Sequence >= change.Sequence) return;
        Sync(live);
        if (live.LevelTexts(wait) is not { } texts) return;
        _encumbranceShown = (session, change.Sequence);
        live.PostEncumbrance(AreaLevelMessages.Encumbrance(change.Level, texts), change);
    }

    /// <summary>ARC-UI-3873: the "received" entry of each blessing or curse the hero got, whichever script host added it. The receipts stay with the session until the logbook texts are there.</summary>
    private void FlushBlessings(IAreaHeroMessagesLive live)
    {
        if (live.Session is null || live.BlessingTexts() is not { } texts) return;
        var receipts = live.TakeBlessingReceipts();
        if (receipts.Count == 0) return;
        Sync(live);
        foreach (var receipt in receipts) live.PostBlessing(AreaBlessingMessages.Entry(receipt, texts), receipt);
    }

    /// <summary>ARC-SCRIPT-3957: the message of each new item the hero was refused. The receipts stay with the session until the texts are there.</summary>
    private void FlushItemRefusals(IAreaHeroMessagesLive live, TimeSpan wait)
    {
        if (live.Session is null || live.LevelTexts(wait) is not { } texts) return;
        var receipts = live.TakeItemRefusalReceipts();
        if (receipts.Count == 0) return;
        Sync(live);
        foreach (var receipt in receipts) live.PostItemRefused(AreaLevelMessages.ItemRefused(receipt, texts), receipt);
    }
}
