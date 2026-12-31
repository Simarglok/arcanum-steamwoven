using Arcanum.Data.Characters;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The townsmen of Shrouded Hills greet a hero with a summoned creature beside him, with a familiar, invisible and bare, through the installed texts and the creatures the installed spells make.
/// Opt-in: <c>DAT_ROOT</c>; without it inconclusive. Only line numbers are compared, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioGreetingStates6903RealDataTests
{
    private const int GuardianOgre = 73, Familiar = 74;
    private static readonly CellCoord Town = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void A_townsman_talks_to_a_hero_with_a_familiar_and_sends_one_with_a_summoned_ogre_away()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", Town);
        world.StartAi();
        world.UseSpells();
        // The kit's hero has less willpower than the dear summonings ask for (0x452F20).
        Assert.AreEqual(GameSessionFailure.None, world.Session.AddHeroEffect(world.Session.Version,
            new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 30)]), EffectCause.Item).Failure);
        world.Frames(5);
        // A townsman whose first line is the greeting: whoever the shown window holds.
        var plain = world.Talk.Speakers.Select(speaker => (Speaker: speaker, Start: world.Talk.Begin(speaker))).Where(talk => Group(talk.Start) is not null)
            .Select(talk => (talk.Speaker, Group: Group(talk.Start)!.Value, Ended: Ended(talk.Start))).ToArray();
        Console.WriteLine(string.Join("; ", plain.Select(talk => $"{talk.Speaker.ScriptId}:{talk.Group}")));
        Assert.IsTrue(plain.Length > 0, "a greeting in the shown window");
        var speaker = plain[0].Speaker;
        (int? Group, bool Ended) Talk() => world.Talk.Begin(speaker) is var start ? (Group(start), Ended(start)) : default;

        var armour = world.Talk.PcArtCode!();
        Console.WriteLine($"armour part {armour}; greets {speaker.ScriptId}");
        var before = Talk();
        Assert.IsFalse(before.Ended);

        var familiar = Summon(world, Familiar);
        CollectionAssert.Contains(world.Session.QueryParty().Followers.Select(f => f.Entity).ToArray(), familiar);
        Assert.IsFalse(Talk().Ended, "a familiar is no bad associate");

        var ogre = Summon(world, GuardianOgre);
        CollectionAssert.Contains(world.Session.QueryParty().Followers.Select(f => f.Entity).ToArray(), ogre);
        Assert.AreEqual((18, true), Talk(), "a summoned ogre");
        world.Session.WriteObjectFlag(world.Session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag, true);
        Assert.AreEqual((18, true), Talk(), "asked before the invisible hero");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.LeaveParty(world.Session.Version, ogre, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual((22, true), Talk(), "an invisible hero");
        world.Session.WriteObjectFlag(world.Session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag, false);
        Assert.IsFalse(Talk().Ended);

        world.Talk.PcArtCode = () => 0;
        Assert.AreEqual((16, false), Talk(), "a bare hero");
        world.Talk.PcArtCode = () => 7;
        Assert.AreEqual((17, false), Talk(), "a hero in a barbarian's armour");
    }

    // The thousand of a generated class line; null when the talk's first line is none.
    private static int? Group(AreaConversationStart start) => start.Conversation?.NpcLine?.Origin is { Kind: DialogLineOriginKind.Generated } origin ? origin.Number / 1000 : null;

    private static bool Ended(AreaConversationStart start) => start.Conversation?.Phase == DialogConversationPhase.Ended;

    // Casts the spell on a free tile beside the hero and returns the creature it made.
    private static string Summon(QuestWorld world, int spell)
    {
        var map = new SessionMapId(world.Area.Snapshot.RuntimeMap);
        var known = world.Session.QueryCreatedObjects(map).Select(made => made.Entity).ToHashSet(StringComparer.Ordinal);
        string? New() => world.Session.QueryCreatedObjects(map).Where(made => made.Kind == SessionCreatedKind.Critter && !known.Contains(made.Entity)).Select(made => made.Entity).FirstOrDefault();
        var why = "";
        // The last cast has ended and its fatigue is back.
        Assert.IsTrue(world.WaitUntil(() => !world.HeroCasting, 300), "the hero is free to cast");
        world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        foreach (var (dx, dy) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (3, 0), (-3, 0), (0, 3), (0, -3) })
        {
            var here = world.HeroCell;
            var cast = world.HeroCast(spell, null, new SpellLocation(checked((uint)(here.X + dx)), checked((uint)(here.Y + dy))), byScript: true);
            why += $" {cast.Started} {cast.Why} life={world.Session.QueryHeroLife()?.Status}";
            if (cast.Started && world.WaitUntil(() => New() is not null, 300)) return New()!;
        }
        throw new AssertFailedException($"spell {spell} made no creature:{why} spells={string.Join("; ", world.SpellCaster.Log.TakeLast(4))}");
    }
}
