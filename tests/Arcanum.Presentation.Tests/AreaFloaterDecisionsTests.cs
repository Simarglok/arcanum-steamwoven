using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-4749: who floaters and bubbles are over and the order a frame makes them (the viewer's floaters smoke keeps the drawn lines).</summary>
[TestClass]
public sealed class AreaFloaterDecisionsTests
{
    private const string Hero = AreaFloaterDecisions.Hero;

    [TestMethod]
    public void Sides_owners_and_colours()
    {
        Assert.AreEqual(FloaterSide.Pc, AreaFloaterDecisions.SideOf(Hero, _ => throw new AssertFailedException("the hero is not asked")));
        Assert.AreEqual(FloaterSide.PcFollower, AreaFloaterDecisions.SideOf("a", _ => true));
        Assert.AreEqual(FloaterSide.Other, AreaFloaterDecisions.SideOf("a", _ => false));
        Assert.AreEqual(BubbleColor.Green, AreaFloaterDecisions.ColourOf(Hero));
        Assert.AreEqual(BubbleColor.White, AreaFloaterDecisions.ColourOf("a"));
        Assert.IsNull(AreaFloaterDecisions.OwnerOf(null));
        Assert.AreEqual(Hero, AreaFloaterDecisions.OwnerOf(new ScrObjectRef(1, AreaScriptHost.PcCode)));
        Assert.AreEqual("a", AreaFloaterDecisions.OwnerOf(new ScrObjectRef(1, "a")));
    }

    [TestMethod]
    public void A_bubble_goes_with_a_destroyed_object_and_never_with_the_hero()
    {
        var critter = SessionCreatedObject.CritterPrefix + "1";
        Assert.IsFalse(AreaFloaterDecisions.OwnerGone(Hero, _ => false, _ => true));
        Assert.IsTrue(AreaFloaterDecisions.OwnerGone(critter, _ => false, _ => false));
        Assert.IsFalse(AreaFloaterDecisions.OwnerGone(critter, _ => true, _ => true));
        Assert.IsTrue(AreaFloaterDecisions.OwnerGone("a", _ => true, _ => true));
        Assert.IsFalse(AreaFloaterDecisions.OwnerGone("a", _ => false, _ => false));
    }

    // ARC-UI-5728 (ledger TB34).
    [TestMethod]
    public void A_killing_hit_keeps_its_first_line_and_the_attackers_wear()
    {
        var hit = new CombatFloaterHit { CritterStep = true, Critical = FloaterCritical.Hit, HitPoints = 9, AttackerWeapon = FloaterItem.Damaged };
        string[] Texts(FloaterField<string> field, string owner) => [.. field.Lines(owner).Select(l => l.Text)];
        FloaterField<string> Made(bool killed, string attacker = "attacker")
        {
            var field = new FloaterField<string>(16);
            var line = new AreaFloat(hit, attacker, "struck", killed);
            Assert.IsTrue(AreaFloaterDecisions.AddLines(field, line, AreaFloaterDecisions.Lines(line, FloaterRules.Numbers, number => $"m{number}")));
            return field;
        }
        CollectionAssert.AreEqual(new[] { "m12", "9 m1" }, Texts(Made(false), "struck"));
        CollectionAssert.AreEqual(new[] { "m12" }, Texts(Made(true), "struck"));
        CollectionAssert.AreEqual(new[] { "m8" }, Texts(Made(true), "attacker"));
        CollectionAssert.AreEqual(new[] { "m12", "m8" }, Texts(Made(true, "struck"), "struck"), "the wear's line is made after the kill");
    }

    [TestMethod]
    public void A_step_that_kills_says_so_for_whoever_it_struck()
    {
        SessionSpellDamageStep Step(string victim, LifeEvents events) => new(victim, new AttackDamage(DamageRecipient.Target, DamageByType.Zero, DamageByType.Zero, 5, 0, 0, DamageMultiplier.None, false, default, default, false, DamagePrevention.None), new LifeOutcome(default, default, events, 5, DeathAnimation.None), null);
        var spell = AreaFloaterDecisions.CasterStep(Step("npc", LifeEvents.Died), _ => FloaterSide.Other);
        Assert.AreEqual(("npc", true), (spell.Struck, spell.Killed));
        Assert.IsFalse(AreaFloaterDecisions.CasterStep(Step("npc", LifeEvents.Stunned), _ => FloaterSide.Other).Killed);
        var hero = AreaFloaterDecisions.CasterStep(Step(SessionSpellCaster.Hero, LifeEvents.Died), _ => FloaterSide.Pc);
        Assert.AreEqual((Hero, true), (hero.Struck, hero.Killed));
    }

    // A script's kill or a lethal poison tick over a critter whose newest line is still low: its number is made first and trimmed by its own kill; alone it stands at 4 heights and stays. (TB34; ARC-UI-5915.)
    [TestMethod]
    public void A_kills_own_number_stays_alone_and_goes_when_it_was_queued_below_another()
    {
        var step = new SessionSpellDamageStep("npc", new AttackDamage(DamageRecipient.Target, DamageByType.Zero, DamageByType.Zero, 17, 0, 0, DamageMultiplier.None, false, default, default, false, DamagePrevention.None),
            new LifeOutcome(default, default, LifeEvents.Died, 17, DeathAnimation.Plain), null) { FromScript = true };
        var line = AreaFloaterDecisions.CasterStep(step, _ => FloaterSide.Other);
        var floaters = AreaFloaterDecisions.Lines(line, FloaterRules.Numbers, number => $"m{number}");
        Assert.IsEmpty(AreaFloaterDecisions.Lines(line, FloaterRules.Messages, number => $"m{number}"), "a number only at level 2");
        var field = new FloaterField<string>(16);
        AreaFloaterDecisions.AddLines(field, line, floaters);
        Assert.AreEqual(("17 m1", FloaterColor.White), (field.Lines("npc").Single().Text, field.Lines("npc").Single().Color));
        AreaFloaterDecisions.AddLines(field, line, floaters);
        Assert.HasCount(1, field.Lines("npc"), "a second number at 5 heights is trimmed by its kill");
    }

    [TestMethod]
    public void The_steps_before_a_kill_float_without_the_awards()
    {
        var live = new Casters();
        AreaFloaterDecisions.FloatCasterSteps(live);
        CollectionAssert.AreEqual(new[] { "steps" }, live.Calls);
        var stale = new Casters { CasterCurrent = false };
        AreaFloaterDecisions.FloatCasterSteps(stale);
        Assert.IsEmpty(stale.Calls);
    }

    [TestMethod]
    public void The_lines_go_with_a_gone_row_a_deleted_item_or_a_created_object_and_never_with_the_hero()
    {
        foreach (var created in new[] { SessionCreatedObject.CritterPrefix + "1", SessionCreatedObject.SceneryPrefix + "1" })
        {
            Assert.IsTrue(AreaFloaterDecisions.LinesGone(created, _ => false, _ => false, _ => false), created);
            Assert.IsFalse(AreaFloaterDecisions.LinesGone(created, _ => true, _ => false, _ => false), created);
            Assert.IsTrue(AreaFloaterDecisions.LinesGone(created, _ => true, _ => false, _ => true), "held but switched off");
        }
        Assert.IsFalse(AreaFloaterDecisions.LinesGone(Hero, _ => false, _ => true, _ => true));
        Assert.IsFalse(AreaFloaterDecisions.LinesGone("oid:a", _ => false, _ => false, _ => false));
        Assert.IsTrue(AreaFloaterDecisions.LinesGone("oid:a", _ => false, _ => true, _ => false));
        Assert.IsTrue(AreaFloaterDecisions.LinesGone("oid:a", _ => false, _ => false, _ => true));
    }

    [TestMethod]
    public void Lines_are_over_the_end_their_floater_names_and_a_miss_makes_none()
    {
        static string Text(int number) => $"m{number}";
        var lines = AreaFloaterDecisions.Lines(new(new CombatFloaterHit { Dodged = true }, "attacker", "struck"), FloaterRules.Messages, Text);
        var expected = CombatFloaters.Of(new CombatFloaterHit { Dodged = true }, FloaterRules.Messages, Text);
        CollectionAssert.AreEqual(expected.Select(f => (f.Over == FloaterOver.Attacker ? "attacker" : "struck", f)).ToArray(), lines.ToArray());
        Assert.IsNotEmpty(lines);
        Assert.IsEmpty(AreaFloaterDecisions.Lines(new(null, "attacker", "struck"), FloaterRules.Messages, Text));
        var damage = AreaFloaterDecisions.ObjectDamage("door", new CombatFloaterHit { ObjectStep = true, HitPoints = 2 });
        Assert.AreEqual((Hero, "door"), (damage.Attacker, damage.Struck));
    }

    private sealed class Casters : IAreaCasterDamageLive
    {
        public readonly List<string> Calls = [];
        public bool CasterCurrent { get; set; } = true;
        public IReadOnlyList<SessionSpellDamageStep> TakeDamageSteps() { Calls.Add("steps"); return []; }
        public IReadOnlyList<SessionExperienceAward> TakeExperienceAwards() { Calls.Add("awards"); return [new(1, 0, 0, null)]; }
        public FloaterSide SideOf(string entity) => FloaterSide.Other;
        public void Float(AreaFloat line) => Calls.Add("float");
        public void LevelFollowers(SessionExperienceAward award) => Calls.Add("level");
    }

    [TestMethod]
    public void The_damage_steps_are_drained_before_the_awards_and_a_stale_caster_not_at_all()
    {
        var live = new Casters();
        AreaFloaterDecisions.DrainCasterDamage(live);
        CollectionAssert.AreEqual(new[] { "steps", "awards", "level" }, live.Calls);
        var stale = new Casters { CasterCurrent = false };
        AreaFloaterDecisions.DrainCasterDamage(stale);
        Assert.IsEmpty(stale.Calls);
    }

    private sealed class Floats : IAreaScriptFloatLive
    {
        public readonly List<string> Calls = [];
        public int Fades;
        public readonly Queue<AreaBubbleLine> Tile = new();
        public AreaBubbleLine[] Dialog = [];
        public int TakeFadeClears() => Fades;
        public void ClearBubbles(int fades) => Calls.Add($"clear {fades}");
        public bool TryTakeTileLine(out AreaBubbleLine line) => Tile.TryDequeue(out line);
        public IReadOnlyList<AreaBubbleLine> TakeDialogLines() => Dialog;
        public bool Bubble(AreaBubbleLine line) { Calls.Add("bubble " + line.Text); return line.Text != "refused"; }
        public void PlayVoice(AreaBubbleLine line) => Calls.Add("voice " + line.Text);
    }

    [TestMethod]
    public void A_fade_clears_first_then_tile_lines_then_dialog_lines_and_only_a_made_bubble_speaks()
    {
        var live = new Floats { Fades = 2, Dialog = [new("a", "refused", null, 1, false), new("a", "said", null, 2, false)] };
        live.Tile.Enqueue(new("b", "tile", null, -1, true));
        AreaFloaterDecisions.ScriptFloats(live);
        CollectionAssert.AreEqual(new[] { "clear 2", "bubble tile", "voice tile", "bubble refused", "bubble said", "voice said" }, live.Calls);
        var quiet = new Floats();
        AreaFloaterDecisions.ScriptFloats(quiet);
        Assert.IsEmpty(quiet.Calls);
    }
}
