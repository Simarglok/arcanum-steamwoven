using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4417 (viewer rules S1): the hero's open of a container in the kit, headless: the same <see cref="AreaContainerOpening"/> the viewer's click calls (the open attempt, the unlock and use
/// scripts through the shown map's use-script host). The pick of the container (pixels, the hover, a roof over it) and the loot window's drawing are not here.
/// </summary>
public sealed partial class QuestWorld
{
    private sealed class ContainerLive(QuestWorld world) : IContainerOpeningLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaUseScriptHost? Use => world.Use;
        public AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran) => ran;
        // The art the map was read with (a script's change-art of the container is a viewer-side drawing fact, so the window's own frame count stands).
        public int ContainerFrameCount(AreaObjectRecord row) => world.Area.Snapshot.Visuals.FirstOrDefault(v => v.Key.Layer == AreaLayerKind.Body && v.Key.Object == row.Key)?.FrameCount ?? 0;
        public ISessionRestockWorld Events => world.Events;
    }

    /// <summary>ARC-DEV-4551: the shown map's tiles whose entry starts a transfer (world cells).</summary>
    public IReadOnlyCollection<AreaStepCell> ExitTiles => _transfers?.TriggerCells ?? [];

    // ARC-DEV-4551: the containers a scenario has clicked, by entity (the target string of the click).
    private readonly Dictionary<string, AreaInventoryTarget> _lootTargets = new(StringComparer.Ordinal);

    /// <summary>ARC-DEV-4551: the hero's click on a container: the click rules make it the use goal 81, the hero walks within reach and the goal's use opens the loot (the viewer's <c>TryAreaInventoryClick</c>).</summary>
    public HeroRequestResult ClickContainer(AreaInventoryTarget target, bool shift = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Kind != AreaInventoryTargetKind.Container) throw new ArgumentException("QUEST_NOT_A_CONTAINER", nameof(target));
        _lootTargets[target.Entity] = target;
        return Actions.Requests.Apply(new ObjectClickRequest(target.Entity, Shift: shift));
    }

    // The frame's safe point of the use goal (the viewer's ProcessUsePending and ActOnInventoryTarget).
    private void OpenAskedContainers()
    {
        foreach (var asked in Actions.UseAsked.ToArray())
            if (_lootTargets.TryGetValue(asked, out var target)) OpenContainer(target);
        Actions.UseAsked.Clear();
    }

    /// <summary>The standing containers of the shown window, as the viewer's click targets them (entity order).</summary>
    public IReadOnlyList<AreaInventoryTarget> Containers() =>
        Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type == 2 && row.WorldX is not null && Map.TryGetEntity(row.Key, out _))
            .Select(row => Inventory.Target(Session, MapNumber, row.Key)).OfType<AreaInventoryTarget>()
            .Where(target => target.Kind == AreaInventoryTargetKind.Container).OrderBy(target => target.Entity, StringComparer.Ordinal).ToArray();

    /// <summary>The open attempt's answer for a container, as the loot open will meet it ("no-fields" when its fields do not read).</summary>
    public string Admits(AreaInventoryTarget target) =>
        Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(target.Row).Fields is { } fields
            ? Session.AttemptOpen(new(new SessionMapId(MapNumber), target.Entity), AreaObjectTargets.ContainerBaseline(target.Row, fields), false).ToString()
            : "no-fields";

    /// <summary>The hero's open of a container (the click's loot open): the outcome, noted as an event.</summary>
    public AreaContainerOpen OpenContainer(AreaInventoryTarget target)
    {
        var open = AreaContainerOpening.Open(new ContainerLive(this), Map, target);
        Note(new("container-open", target.Entity, open.Outcome.ToString()));
        return open;
    }
}
