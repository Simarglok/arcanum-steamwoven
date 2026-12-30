using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the bar of the maintained spells asks the client. An answer is asked anew each time and never kept.</summary>
internal interface IMaintainBarPort
{
    /// <summary>The bars of the game view, which hold this one; null before they are made.</summary>
    AreaGameBarPanel? GameBar { get; }
    /// <summary>How much art of the bars and of the hotkeys is read; the bar is drawn anew when it changes.</summary>
    (int Game, int Hotkeys) BarArtRead { get; }
    /// <summary>The frames of a hotkey art; null when it is not read.</summary>
    Texture2D[]? Art(int number);
    SessionSpellCaster? SpellCasterNow();
    bool ConversationOpen { get; }
    bool AnotherHasTheTurn { get; }
    void PlayBarSound(int id, string what);
    /// <summary>The message window describes a spell as it does for a hotkey.</summary>
    void DescribeSpell(int spell);
    void HotkeyDescriptionLeft();
    /// <summary>The bodies drawn under a key of the view's own.</summary>
    IEnumerable<(AreaObjectKey Key, string Entity)> OwnBodies { get; }
    /// <summary>The map row of a cast's id of an object.</summary>
    AreaObjectRecord? CastRow(string id);
    void FlushSpellLog(string? lead);
    void RefreshAreaStatus();
}

// The original's maintain bar on the top strip (docs/world/spell-cast-host.md#the-maintain-bar-arc-magic-026; ledger
// MB1–MB9). The view draws the session's bar (GameSessionOwner.QueryMaintainBar): an empty open slot its SplSlt art, a slot holding a
// maintained spell its icon, a closed slot (at or beyond the hero's intelligence / 4) its plugged art. A press plays 3000 and the release over the slot 3001; the release over a slot
// that shows a run stops that spell through the cast host (0x57C370 → 0x457110). The pointer entering such a slot shows the spell's description as the hotkey bar does (0x57C3F0 → 0x5507E0)
// and marks the spell's object on the map (0x43C270, AreaMaintainMark). When the open count drops, a slot it closes while showing a run is clicked, so its spell stops (0x57C4B0 → 0x553670).
internal sealed class ViewerMaintainBar(ViewerScene scene, IMaintainBarPort client)
{
    private (ObjectMark Session, GameSessionVersion Version, int Open, (int, int) Art)? _shown;
    // The open count the bar last showed (the original's 0x5CB3D0), per session.
    private (ObjectMark Session, int Open)? _open;
    private string? _notice;

    internal AreaMaintainBarView? View { get; private set; }
    internal AreaMaintainMark Mark { get; } = new();
    internal int StopsForSelfTest { get; private set; }

    /// <summary>What the status line says of the bar.</summary>
    internal string Status => _notice is null ? "" : " | " + _notice;

    /// <summary>Per frame while the bars show: the bar's view on the top strip, its look redrawn when the session, the open count or the art changed.</summary>
    internal void Sync()
    {
        if (client.GameBar is not { } bars || scene.Session is not { } session) return;
        if (View is null)
        {
            View = new AreaMaintainBarView();
            bars.AddPart(AreaBarStrip.Top, View);
            View.SlotPressed += _ => client.PlayBarSound(AreaGameBarLayout.PressSound, "maintain slot");
            View.SlotReleased += Released;
            View.SlotEntered += Entered;
            View.SlotLeft += _ => client.HotkeyDescriptionLeft();
        }
        var open = session.QueryMaintainBarOpenSlots();
        var shown = (ObjectMark.Of(session), session.Version, open, client.BarArtRead);
        if (_shown == shown) return;
        _shown = shown;
        var runs = session.QuerySpellRuns();
        var looks = AreaMaintainBarLayout.Looks(session.QueryMaintainBar(), open, run => runs[run]?.Spell);
        View.Bind(new AreaMaintainBarLook(looks, number => bars.ArtFrames(number) ?? client.Art(number)));
    }

    /// <summary>Per frame while an area session plays, the bars shown or not (0x57C4B0 runs on every interface refresh): a drop of the
    /// open count clicks each slot it closes while it shows a run, so its spell stops. The count is kept only once none of them shows
    /// its run any more; without a cast host, or with a stop refused, the closing is tried again next frame.</summary>
    internal void SyncClosing()
    {
        if (scene.Session is not { } session) return;
        var open = session.QueryMaintainBarOpenSlots();
        var before = _open is { } known && ReferenceEquals(known.Session, ObjectMark.Of(session)) ? known.Open : (int?)null;
        if (before == open) return;
        var closing = AreaMaintainBarLayout.ClosingRuns(session.QueryMaintainBar(), before, open);
        if (closing.Count > 0 && client.SpellCasterNow() is null) return;
        foreach (var slot in closing) Stop(slot, "closed");
        if (AreaMaintainBarLayout.ClosingRuns(session.QueryMaintainBar(), before, open).Count == 0) _open = (ObjectMark.Of(session), open);
    }

    // On another participant's turn the slot only sounds (GB12): both bar handlers return before its click 0x57C370.
    private void Released(int slot, bool over)
    {
        // Consumed without effect while the dialog's hook is set (DB2, F2: the maintain bar's own handler was not read, taken as the bar's; ARC-UI-2024).
        if (!over || client.ConversationOpen || scene.Session is null) return;
        client.PlayBarSound(AreaGameBarLayout.ReleaseSound, "maintain slot");
        if (!client.AnotherHasTheTurn) Stop(slot, "click");
        client.RefreshAreaStatus();
    }

    /// <summary>A click on maintain slot <paramref name="slot"/> (0x57C370): a slot showing a run stops its spell through the cast host.</summary>
    internal void Stop(int slot, string why)
    {
        if (scene.Session is not { } session || MaintainBarRules.Hovered(session.QueryMaintainBar(), slot) is not { } run) return;
        if (client.SpellCasterNow() is not { } caster) { _notice = "maintained spell: no cast host on this map"; return; }
        _notice = null;
        var spell = session.QuerySpellRuns()[run]?.Spell;
        var result = caster.StopMaintainedSpell(slot);
        StopsForSelfTest++;
        GD.Print($"ARC-MAGIC-026 maintain-stop slot={slot} run={run} spell={spell} why={why} result={result.Disposition} {result.Failure} "
            + $"ended={session.QuerySpellRuns()[run] is null}");
        client.FlushSpellLog(null);
        _shown = null;
    }

    /// <summary>The pointer entered maintain slot <paramref name="slot"/> (0x57C3F0): a slot showing a run describes its spell as a hotkey spell entry does (0x5507E0) and its object becomes the hovered one (0x43C270). An open dialog takes the event first (DB2); while another participant has the turn both bar handlers (0x54B5D0, 0x54C8E0) return before the slot, so nothing is described or marked.</summary>
    private void Entered(int slot)
    {
        if (client.ConversationOpen || client.AnotherHasTheTurn || scene.Session is not { } session || MaintainBarRules.Hovered(session.QueryMaintainBar(), slot) is not { } run || session.QuerySpellRuns()[run] is not { } spell) return;
        client.DescribeSpell(spell.Spell);
        Mark.Mark(client.SpellCasterNow()?.MaintainedObject(slot), TerrainCanvas.ActorSentinel, client.OwnBodies, client.CastRow);
    }
}
