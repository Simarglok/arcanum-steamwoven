using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;

namespace Arcanum.TerrainViewer;

/// <summary>What the pad lays on the ten slots in the client: the same requests of the session as a drag onto the hotkey bar, with the same sounds.</summary>
internal sealed class ViewerPadPut(ViewerScene scene, IViewerPadSlotsPort client, IViewerPadChoicePort game, ViewerPadSlots bar, ViewerPad pad) : IPadPutPort
{
    public PadLook Look => pad.Look;
    public IReadOnlyList<PadSlot> Slots => bar.Slots;
    public GlyphFamily Family => bar.Family;
    public object? State => scene.Session?.Version;
    public void Tell(string text) => pad.Tell(text);

    public string NameOf(HotkeyEntry entry) => entry.Kind switch
    {
        HotkeyKind.Item => bar.ItemName(entry.Item!), HotkeyKind.Skill => bar.SkillName((SkillBarButton)entry.Index), _ => bar.SpellName(entry.Index),
    };

    public int? PlaceOf(HotkeyEntry entry)
    {
        var entries = scene.Session?.QueryHotkeys().Entries;
        for (var place = 0; place < entries?.Count; place++) if (entries[place] == entry) return place;
        return null;
    }

    public HotkeyRefusal Refusal(int place, HotkeyEntry entry) => scene.Session?.QueryHotkeyRefusal(place, entry) ?? HotkeyRefusal.NoHero;

    // The mouse starts no drag from a pane or a slot then (GB12); a thing of the open bag it may let go over a slot.
    public bool Locked(HotkeyEntry? entry) => entry?.Kind != HotkeyKind.Item && game.AnotherHasTheTurn;

    public bool Put(int place, HotkeyEntry entry)
    {
        if (scene.Session is not { } session) return false;
        var from = PlaceOf(entry);
        var move = from is not null && from != place;
        return Changed(move ? session.MoveHotkey(session.Version, from!.Value, place) : session.AssignHotkey(session.Version, place, entry),
            HotkeyBarRules.DropSoundItem(move ? new(HotkeyDropKind.Move, from!.Value, place) : new(HotkeyDropKind.Put, -1, place), entry));
    }

    // The thing goes back into the bag, not onto a cursor, so it sounds as one that is put back.
    public bool Clear(int place) => scene.Session is { } session && session.QueryHotkeys().Entries[place] is var entry
        && Changed(session.ClearHotkey(session.Version, place), entry.Kind == HotkeyKind.Item ? entry.Item : null);

    private bool Changed(GameSessionMutationResult result, string? sounds)
    {
        if (result.Disposition == GameSessionDisposition.Rejected) return false;
        bar.ReadAgain();
        client.SlotChanged(sounds);
        return true;
    }
}
