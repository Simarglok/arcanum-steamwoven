using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: what the hero does in a scenario, each through the viewer's request path: a click on a speaker or a ground tile is a <see cref="HeroRequest"/> applied by
/// <see cref="HeroRequestHost"/> (which starts the goal runs of <see cref="AreaHeroRunsHost"/>), time passes in host frames of the frame driver, and a reply is chosen as the dialog panel chooses it.
/// <see cref="Place"/> is the one set-up action (the smokes' AreaSmokePlace): it stands the hero where a scenario needs it.
/// </summary>
public static class QuestActions
{
    /// <summary>The frames a wait may take before the scenario fails (50 ms of host time each).</summary>
    public const int DefaultLimit = 1200;

    public static AreaSpeaker Speaker(this QuestWorld world, int dialogScript) =>
        world.Talk.Speakers.FirstOrDefault(s => s.ScriptId == dialogScript) ?? throw new InvalidOperationException("QUEST_NO_SPEAKER " + dialogScript);

    public static string EntityOf(this QuestWorld world, int dialogScript) => AreaConversationState.EntityId(world.Speaker(dialogScript).Row);

    /// <summary>Spends <paramref name="count"/> frames.</summary>
    public static void Wait(this QuestWorld world, int count) => world.Frames(count);

    /// <summary>Spends frames until <paramref name="done"/> holds, at most <paramref name="limit"/>; false when it never held.</summary>
    public static bool WaitUntil(this QuestWorld world, Func<bool> done, int limit = DefaultLimit)
    {
        for (var frame = 0; frame < limit && !done(); frame++) world.Frames(1);
        return done();
    }

    /// <summary>A click on the speaker: the hero's talk goal walks to it and asks for the dialog; waits until the talk request was answered (a window or none).</summary>
    public static bool TalkTo(this QuestWorld world, int dialogScript, int limit = DefaultLimit)
    {
        var shown = world.Log.Events.Count;
        var result = world.Actions.Requests.Apply(new ObjectClickRequest(world.EntityOf(dialogScript)));
        if (result.Outcome != HeroRequestOutcome.Done) { world.Note(new("click-refused", dialogScript.ToString(), result.Outcome.ToString())); return false; }
        // A request is answered by a window or none (a window that opened with no conversation counts too).
        return world.WaitUntil(() => world.Log.Events.Skip(shown).Any(e => e.Event.Kind is "dialog-open" or "dialog-none"), limit);
    }

    /// <summary>A click on a ground tile (world cell): the hero walks there; waits until it stands on it.</summary>
    public static bool WalkTo(this QuestWorld world, CellCoord cell, int limit = DefaultLimit)
    {
        var result = world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(cell.X, cell.Y)), false));
        if (result.Outcome is not (HeroRequestOutcome.Done or HeroRequestOutcome.Unchanged)) return false;
        return world.WaitUntil(() => world.HeroCell == cell && world.Actions.Runs.WalkRun is null, limit);
    }

    /// <summary>Chooses, turn by turn, the first reply of <paramref name="replies"/> the open conversation offers (by response id), until the conversation ends; false when a turn offers none.</summary>
    public static bool Converse(this QuestWorld world, IReadOnlyList<int> replies, Action<int>? beforeReply = null, int turns = 40)
    {
        for (var turn = 0; turn < turns && world.Dialog.Open is { } open; turn++)
        {
            var pick = replies.FirstOrDefault(id => open.Options.Any(o => o.Block is null && o.ResponseId.Value == id));
            if (pick == 0) return false;
            beforeReply?.Invoke(pick);
            if (!world.Dialog.Choose(pick)) return false;
            world.Frames(1);
        }
        return world.Dialog.Open is null;
    }

    /// <summary>The set-up that gives the hero a quest item by its name (the viewer gives it through a script's create item; the scenario's chain does not reach the place that does), as the opt-in shop test does.</summary>
    public static void GiveItem(this QuestWorld world, int name, int description)
    {
        var made = world.Session.CreateItemForHero(world.Session.Version, new(SessionItemType.Generic, QuestItemPrototype, name, description), _ => SessionInsertVerdict.Accepted);
        if (made.Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException($"QUEST_GIVE_ITEM {name} {made.Disposition}");
        world.Note(new("item-given", name.ToString(), "hero"));
    }

    private const int QuestItemPrototype = 15085;

    /// <summary>The shop container beside the NPC of <paramref name="dialogScript"/>: a container within ten cells of him that lists wares in the session (his stock), or null.</summary>
    public static string? ShopContainer(this QuestWorld world, int dialogScript)
    {
        var speaker = world.Speaker(dialogScript);
        return world.Area.Snapshot.Objects.Where(row => row.Type == 2 && Math.Abs((row.WorldX ?? 0) - (speaker.Row.WorldX ?? 0)) <= 10 && Math.Abs((row.WorldY ?? 0) - (speaker.Row.WorldY ?? 0)) <= 10)
            .Select(AreaUseScriptHost.EntityId).FirstOrDefault(id => world.Session.QueryHolderItems(id) is { Count: > 10 });
    }

    /// <summary>
    /// ARC-SCRIPT-4294, a set-up: the hero's quest <paramref name="quest"/> is written to <paramref name="state"/> through the session (<c>SetQuestState</c>, the call a script's action and a dialog's reply end in). A scenario uses it where
    /// the script that would write the state cannot run in the kit's world (a dead NPC's dying script, a blow the kit's hero does not make), and names why.
    /// </summary>
    public static void SetQuest(this QuestWorld world, int quest, SessionQuestState state)
    {
        var written = world.Session.SetQuestState(world.Session.Version, quest, state);
        if (written.Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException($"QUEST_SET_QUEST {quest} {state} {written.Failure}");
        world.Note(new("quest-set", quest.ToString(), state.ToString()));
    }

    public static void Place(this QuestWorld world, CellCoord cell)
    {
        if (!world.Actions.Place(cell)) throw new InvalidOperationException($"QUEST_PLACE {cell}");
        world.Note(new("hero-placed", "hero", $"{cell.X},{cell.Y}"));
    }

    /// <summary>Records where the NPC of <paramref name="dialogScript"/> stands now (an <c>at</c> event the expectations compare).</summary>
    public static void Probe(this QuestWorld world, int dialogScript, string label = "")
    {
        var at = world.CellOf(world.EntityOf(dialogScript));
        world.Note(new("at", dialogScript.ToString(), $"{label}{at?.X},{at?.Y}"));
    }
}

public static class QuestProbes
{
    /// <summary>Where the quest item <paramref name="name"/> is now (an <c>item</c> event: <c>hero</c>, <c>npc</c> for the NPC of <paramref name="dialogScript"/>, <c>stock</c> for the shop container beside him, or <c>none</c>).</summary>
    public static void ProbeItem(this QuestWorld world, int dialogScript, int name)
    {
        var holder = world.EntityOf(dialogScript);
        var where = world.Session.QueryNamedItem(null, name) is not null ? "hero"
            : world.Session.QueryNamedItem(holder, name) is not null ? "npc"
            : world.ShopContainer(dialogScript) is { } chest && world.Session.QueryHolderItems(chest)!.Any(item => item.Facts.Kind.Name == name) ? "stock" : "none";
        world.Note(new("item", name.ToString(), where));
    }

    /// <summary>ARC-SCRIPT-4369: how many object-state requests (item moves, kills, ...) the last dialog run of the conversation host left collected for its finish (a <c>run-collected</c> event): a request applied at its line is not one.</summary>
    public static void ProbeRunCollected(this QuestWorld world, int dialogScript) =>
        world.Note(new("run-collected", dialogScript.ToString(), $"{world.Talk.LastRun?.Effects.ObjectStates.Count ?? -1} object states"));

    /// <summary>Records whether the hero stands within <paramref name="range"/> cells of the NPC of <paramref name="dialogScript"/> (a <c>hero-beside</c> event), or else where it stands.</summary>
    public static void ProbeHeroBeside(this QuestWorld world, int dialogScript, int range)
    {
        var at = world.CellOf(world.EntityOf(dialogScript));
        var hero = world.HeroCell;
        var beside = at is { } npc && Math.Max(Math.Abs(hero.X - npc.X), Math.Abs(hero.Y - npc.Y)) <= range;
        world.Note(new("hero-beside", dialogScript.ToString(), beside ? $"within {range}" : $"{hero.X},{hero.Y}"));
    }

    /// <summary>Set-up (ARC-SCRIPT-4310): a script's walk of the NPC of <paramref name="dialogScript"/> to <paramref name="cell"/> (the AI host's <c>ScriptWalk</c>, as an action of its script asks for it), recorded as an <c>npc-walk</c> event with the host's answer.</summary>
    public static void WalkNpc(this QuestWorld world, int dialogScript, CellCoord cell) =>
        world.Note(new("npc-walk", dialogScript.ToString(), $"{cell.X},{cell.Y} {world.Ai.ScriptWalk(world.EntityOf(dialogScript), cell, false)}"));

    /// <summary>Records whether the NPC of <paramref name="dialogScript"/> stands within <paramref name="range"/> cells of <paramref name="cell"/> (an <c>at</c> event naming the cell), or else where it stands.</summary>
    public static void ProbeNear(this QuestWorld world, int dialogScript, CellCoord cell, int range)
    {
        var at = world.CellOf(world.EntityOf(dialogScript));
        var near = at is { } here && Math.Max(Math.Abs(here.X - cell.X), Math.Abs(here.Y - cell.Y)) <= range;
        world.Note(new("at", dialogScript.ToString(), near ? $"within {range} of {cell.X},{cell.Y}" : $"{at?.X},{at?.Y}"));
    }

    /// <summary>Records whether the NPC of <paramref name="dialogScript"/> stands farther than <paramref name="range"/> cells from <paramref name="cell"/> (an <c>at</c> event naming the cell), or else where it stands.</summary>
    public static void ProbeBeyond(this QuestWorld world, int dialogScript, CellCoord cell, int range)
    {
        var at = world.CellOf(world.EntityOf(dialogScript));
        var beyond = at is { } here && Math.Max(Math.Abs(here.X - cell.X), Math.Abs(here.Y - cell.Y)) > range;
        world.Note(new("at", dialogScript.ToString(), beyond ? $"beyond {range} of {cell.X},{cell.Y}" : $"{at?.X},{at?.Y}"));
    }

    /// <summary>Records whom the NPC of <paramref name="dialogScript"/> follows (a <c>leader</c> event: the leader's name in the session, or none).</summary>
    public static void ProbeLeader(this QuestWorld world, int dialogScript) =>
        world.Note(new("leader", dialogScript.ToString(), world.Session.QueryPcLeader(world.EntityOf(dialogScript)) ?? "none"));

    /// <summary>Records the state of the quest <paramref name="quest"/> in the session (a <c>quest</c> event).</summary>
    public static void ProbeQuest(this QuestWorld world, int quest) =>
        world.Note(new("quest", quest.ToString(), world.Session.QueryQuest(quest)?.State.ToString() ?? "none"));

    /// <summary>The state of the global flag <paramref name="flag"/> as the scripts read it.</summary>
    public static bool Flag(this QuestWorld world, int flag) =>
        world.Session.Flags.Read(new(new(Guid.NewGuid()), world.Session.Flags.Version, new(flag))).Value == true;

    /// <summary>Records the global flag <paramref name="flag"/> (a <c>flag</c> event: set or clear).</summary>
    public static void ProbeFlag(this QuestWorld world, int flag) => world.Note(new("flag", flag.ToString(), world.Flag(flag) ? "set" : "clear"));
}
