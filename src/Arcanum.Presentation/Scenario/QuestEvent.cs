namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: one key event of a scenario, by ids only (never game text): a line said (<c>said</c>: subject = the speaker's dialog script, detail = the dialog script and line number), a dialog
/// that opened or did not (<c>dialog-open</c>, <c>dialog-none</c>), a conversation resumed (<c>resumed</c>), a script walk (<c>script-walk</c>), a party change (<c>party</c>), a global flag
/// (<c>flag</c>), an NPC standing at a cell (<c>at</c>) and so on. Events compare by kind, subject and detail.
/// </summary>
public sealed record QuestEvent(string Kind, string Subject, string Detail = "")
{
    public override string ToString() => Detail.Length == 0 ? $"{Kind} {Subject}" : $"{Kind} {Subject} {Detail}";
}

/// <summary>The events a scenario step recorded, in order, with the frame and the game time of each.</summary>
public sealed class QuestLog
{
    private readonly List<(int Frame, QuestEvent Event)> _events = [];

    public IReadOnlyList<(int Frame, QuestEvent Event)> Events => _events;

    public void Add(int frame, QuestEvent @event) => _events.Add((frame, @event));

    public IReadOnlyList<QuestEvent> Of(string kind) => [.. _events.Where(e => e.Event.Kind == kind).Select(e => e.Event)];

    public override string ToString() => string.Join("\n", _events.Select(e => $"  [{e.Frame}] {e.Event}"));
}
