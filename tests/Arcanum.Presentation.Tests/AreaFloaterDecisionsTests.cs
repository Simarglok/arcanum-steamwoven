using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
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
