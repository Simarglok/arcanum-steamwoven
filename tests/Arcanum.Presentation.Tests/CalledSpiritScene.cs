using System.Text.RegularExpressions;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// A hero who can call spirits beside one NPC of an installed map: the NPC dies by the session's damage step (its dying script runs), the hero casts Conjure Spirit with its own casting goal, clicks the body and answers by reply
/// number. Every effect of a step is the difference of the session before and after (<see cref="Changes"/>), by numbers only.
/// </summary>
internal sealed partial class CalledSpiritScene : IDisposable
{
    /// <summary>Opens <paramref name="map"/> with the hero at <paramref name="start"/>; <paramref name="stage"/> sets the stage of the story before the first heartbeat.</summary>
    public CalledSpiritScene(string root, string map, CellCoord start, Action<CalledSpiritScene>? stage = null)
    {
        World = QuestWorld.Open(root, map, start, premade: "human-male");
        World.UseSpells();
        World.MakeCaster();
        stage?.Invoke(this);
        World.UseResidency(); // with the sector cache an NPC's first tick runs its first-heartbeat script
        World.StartAi();
        World.Frames(5);
    }

    /// <summary>The answer of <see cref="Talk"/> when the NPC says only the general line of the dead (NPC lines 1500 to 1599).</summary>
    public const string General = "general line";

    [GeneratedRegex(@"Generated 15[0-9][0-9]\)$")]
    private static partial Regex OfTheDead();

    private static readonly (int X, int Y)[] Beside = [(2, 0), (0, 2), (-2, 0), (0, -2), (2, 2), (-2, -2), (2, -2), (-2, 2), (3, 0), (0, 3), (-3, 0), (0, -3)];

    public QuestWorld World { get; }
    public GameSessionOwner Session => World.Session;

    /// <summary>The body or NPC the scene is about: the speaker of this dialog script, or a critter made in play.</summary>
    public string Npc { get; set; } = "";
    public string Of(int script) => Npc = World.EntityOf(script);
    public bool Dead => Session.QueryNpcDead(Npc);
    /// <summary>The NPC stands on the map: its stage of the story switched it on.</summary>
    public bool Here => !World.IsOff(Npc);
    public bool Spirit => World.SpellCaster.SpokenWithDead(Npc);
    public (int Script, int Node)? Now => World.Dialog.Open is { } open ? (World.Dialog.Flow.VoiceStart?.DialogScript ?? 0, open.CurrentNode.Value) : null;

    /// <summary>The replies offered now.</summary>
    public int[] Offered => World.Dialog.Open is { } open ? [.. open.Options.Where(o => o.Block is null).Select(o => o.ResponseId.Value)] : [];

    /// <summary>The hero beside the NPC.</summary>
    public void Near()
    {
        var at = World.CellOf(Npc) ?? throw new AssertFailedException("no cell of the NPC");
        Assert.IsTrue(Beside.Any(d => World.Actions.Place(new(at.X + d.X, at.Y + d.Y))), $"no cell to stand on beside {at}");
        World.Frames(2);
    }

    /// <summary>The hero's side kills the NPC, and its dying script runs.</summary>
    public void Kill()
    {
        Assert.IsTrue(World.Slay(Npc, SessionSpellCaster.Hero), "the blow kills");
        World.Frames(10);
    }

    /// <summary>The spirit is called: afterwards the body can be spoken with.</summary>
    public void Call()
    {
        Assert.IsNull(World.CallSpirit(Npc));
    }

    /// <summary>The hero ends the spell it keeps on the body.</summary>
    public void Release()
    {
        foreach (var run in Session.QuerySpellRuns().Runs.Where(r => r.Spell == QuestAfterDeath.ConjureSpirit).Select(r => r.Id).ToArray())
            World.SpellCaster.Act(new(SessionSpellRunActionKind.ForceEnd, run));
        World.Frames(5);
    }

    /// <summary>A click on the NPC, and what it answers: the open node (<c>1040:485</c>), else the floated lines (<c>said 1040:519</c>) or the start's status.</summary>
    public string Talk()
    {
        var seen = World.Log.Events.Count;
        World.Dialog.Flow.VoiceStart = null;
        var result = World.Actions.Requests.Apply(new ObjectClickRequest(Npc));
        if (result.Click != HeroClickGoal.Talk) return $"click {result.Click}";
        World.WaitUntil(() => World.Log.Events.Skip(seen).Any(e => e.Event.Kind is "dialog-open" or "dialog-none") || World.Dialog.Flow.VoiceStart is not null, 600);
        World.Frames(1);
        if (Now is { } now) return $"{now.Script}:{now.Node}";
        var said = World.Log.Events.Skip(seen).Where(e => e.Event.Kind == "said").Select(e => "said " + e.Event.Detail).ToArray();
        if (World.Dialog.Flow.VoiceStart is { Status: AreaConversationStartStatus.GenericGreeting } greeting) return OfTheDead().IsMatch(greeting.Detail) ? General : greeting.Detail;
        return said.Length > 0 ? string.Join(" ", said) : World.Dialog.Flow.VoiceStart?.Status.ToString() ?? "nothing";
    }

    /// <summary>The replies one after another, each as <c>reply>node</c> (<c>end</c>: the window closed, with the line said then) and what it changed in brackets.</summary>
    public string Say(params int[] replies) => string.Join(" ", replies.Select(reply =>
    {
        var seen = World.Log.Events.Count;
        var changes = Changes(() =>
        {
            Assert.IsTrue(World.Dialog.Choose(reply), $"reply {reply} at {Now}: offered {string.Join(",", Offered)}");
            World.Frames(1);
        });
        var said = string.Concat(World.Log.Events.Skip(seen).Where(e => e.Event.Kind == "said").Select(e => " said " + e.Event.Detail.Split(':')[^1]));
        return $"{reply}>{Now?.Node.ToString() ?? "end"}{said}{(changes.Length > 0 ? $" [{changes}]" : "")}";
    }));

    /// <summary>The hero leaves the talk without a reply.</summary>
    public void Leave()
    {
        while (World.Dialog.ConversationOpen) World.EndTalk();
        World.Frames(3);
    }

    /// <summary>The next spell on the body after the first one ended: what the NPC answers now.</summary>
    public string CalledAgain()
    {
        Leave();
        Release();
        Silent();
        Call();
        return Talk();
    }

    /// <summary>A body without a spell on it is not talked to.</summary>
    public void Silent() => Assert.AreEqual("click None", Talk(), "a body without the spell does not talk");

    /// <summary>Waits until the scripts have set the stage, then keeps the people of the map where they are: who walks by or fights is luck.</summary>
    public void Still(Func<bool> ready)
    {
        Assert.IsTrue(World.WaitUntil(ready, 600), "the stage is set");
        World.NpcsAct = false;
        Leave();
    }

    private SortedDictionary<string, string> State()
    {
        var story = Session.QueryStory();
        var state = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["story"] = story.StoryState.ToString(), ["alignment"] = Session.QueryHeroPartySide()!.Alignment.ToString() };
        foreach (var area in story.KnownAreas) state["area " + area] = "known";
        foreach (var quest in story.Quests) state["quest " + quest.Quest] = quest.Effective.ToString();
        foreach (var rumor in story.Rumors) state["rumor " + rumor.Rumor] = "known";
        foreach (var reputation in story.Reputations) state["reputation " + reputation.Reputation] = "held";
        foreach (var flag in Session.Capture().Flags.Entries) if (flag.Value == true) state["flag " + flag.Flag.Value] = "set";
        foreach (var item in Session.QueryPcInventory().Where(i => i.Kind.Name > 0).GroupBy(i => i.Kind.Name)) state["item " + item.Key] = item.Count().ToString();
        return state;
    }

    /// <summary>What <paramref name="step"/> changed of the story, the hero's alignment, the map's known places, quests, rumours, reputations, global flags and named items.</summary>
    public string Changes(Action step)
    {
        var before = State();
        step();
        var after = State();
        return string.Join(", ", before.Keys.Union(after.Keys).Order(StringComparer.Ordinal).Where(key => before.GetValueOrDefault(key) != after.GetValueOrDefault(key)).Select(key => key is "story" ? $"story {after[key]}"
            : key is "alignment" ? $"alignment {int.Parse(after[key]) - int.Parse(before[key]):+0;-0}" : after.GetValueOrDefault(key) is { } now ? now is "known" or "set" or "held" ? key : $"{key} {now}" : $"no {key}"));
    }

    public void Dispose() => World.Dispose();
}
