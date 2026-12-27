using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The last fight of the game on the installed data, without a window (ledger R6309; opt-in <c>DAT_ROOT</c>): Kerghan's talk (script 1105) ends in his attack, his enter-combat script 2794 makes his second form (prototype file 27388),
/// its taking-damage script 3087 the third (27389) at 50 hit points or less, the third's heartbeat script 2796 the second again above 720, and the third's dying script 2863 ends the game.
/// </summary>
[TestClass]
public sealed class QuestScenarioKerghanFormsRealDataTests
{
    private const int Falchion = 2008, Device = 5616, Talk = 1105, First = 27387, Second = 27388, Third = 27389, Threshold = 50, Recovers = 720;

    /// <summary>The hero takes the item named <paramref name="name"/> on its map and stands with it before Kerghan.</summary>
    private static QuestWorld WithItem(string root, RuleMode mode, string map, int name, out string item)
    {
        var world = QuestWorld.Open(root, map, QuestWorld.MapStart(root, map));
        world.UseRules(mode);
        item = AreaUseScriptHost.EntityId(world.Area.Snapshot.Objects.First(o => o.Type is >= 5 and <= 14 && AreaUseScriptHost.NameOf(o) == name));
        var taken = item;
        var holder = world.MapInventory()?.Holders.FirstOrDefault(h => h.Items.Any(i => i.Entity == taken))?.Entity;
        var moved = holder is null ? world.Inventory.PickUp(world.Session, item) : world.Inventory.Loot(world.Session, holder, item);
        Assert.IsTrue(AreaInventoryHost.Moved(moved), $"the hero takes {item} (holder {holder}): {moved.Disposition} {moved.Failure}");
        Assert.AreEqual(AreaUseOutcome.Accepted, world.Transfers!.QueueScriptTeleport(new ScrTeleport(world.Use.Pc, 5072, 94, 667)).Outcome);
        var next = world.ApplyTransfer();
        world.Dispose();
        return next;
    }

    /// <summary>The other way to win: the Vendigroth device (use script 2862) used on his third form, the only one that has the name the script asks for, ends the game.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void The_Vendigroth_device_ends_the_game_when_it_is_used_on_his_third_form(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = WithItem(root, mode, "vendigroth underground", Device, out var device);
        world.StartAi();
        world.Frames(10);
        var origin = world.Session.QueryPcInventory().Single(item => item.Entity == device).Origin.RuntimeMap;
        bool Ends(string target, Queue<AreaScriptFade> shown)
        {
            var ran = world.Use.RunItemUse(origin, device, world.Session.Rules.Scripts, target);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            return AreaScriptFades.Take(world.Talk.Scripts, world.Use, shown);
        }
        string Make(int form)
        {
            var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, form, new(world.MapNumber), new CellCoord(95, 669)).Object!.Entity;
            world.SyncCreatedCritters();
            return made;
        }
        var shown = new Queue<AreaScriptFade>();
        Assert.IsFalse(Ends(world.EntityOf(Talk), shown), "not on the first form");
        Assert.IsFalse(Ends(Make(Second), shown), "not on the second");
        Assert.AreEqual(0, shown.Count);
        Assert.IsTrue(Ends(Make(Third), shown), "the game ends");
        CollectionAssert.AreEqual(new[] { 3, 5 }, shown.Select(f => f.Movie).ToArray());
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Kerghans_fight_goes_from_his_talk_through_his_forms_to_the_end_of_the_game(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = WithItem(root, mode, "void - cave of kriggyrd's falchion", Falchion, out var falchion);
        world.UseSpells();
        world.StartAi();
        world.StartKnockdown();
        // A hero strong enough to hurt him (strength, dexterity, constitution, willpower).
        foreach (var stat in new[] { 0, 1, 2, 6 }) Assert.AreEqual(GameSessionFailure.None, world.Session.WriteHeroStat(world.Session.Version, stat, 20).Failure);
        var worn = AreaHeroWear.Equip(world.Session, falchion, EquipmentSlot.Weapon, world.Inventory.Wearable(world.Session, falchion, null)!, (_, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(world.Session), world.HeroPorts.ItemTriggers(), HeroWearMessages.None);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"he wields it: {worn.Failure} {worn.Refusal}");
        world.Frames(10);
        var map = new SessionMapId(world.MapNumber);
        var placed = world.EntityOf(Talk);
        SessionCreatedObject? Made() => world.Session.QueryCreatedObjects(map).LastOrDefault(o => o.Kind == SessionCreatedKind.Critter && o.Prototype is >= First and <= Third);
        int Form() => Made()?.Prototype ?? First;
        string Kerghan() => Made()?.Entity ?? placed;
        AreaScriptVitals Vitals() => world.ScriptWrites.Vitals(Kerghan()) ?? throw new AssertFailedException($"a script reads the hit points of {Kerghan()} ({Form()})");
        SessionLifeTarget Life() => world.Combat.Build(world.Session, Kerghan()).Combat!.Target;
        void SetHitPoints(int left)
        {
            var now = Vitals().HitPoints;
            var step = now > left ? world.Session.ApplyDamage(world.Session.Version, Life(), new LifeDamage { HitPoints = now - left }) : world.Session.Heal(world.Session.Version, Life(), new LifeHeal { HitPoints = left - now });
            Assert.AreNotEqual(GameSessionDisposition.Rejected, step.Disposition, step.Failure.ToString());
            Assert.AreEqual(left, Vitals().HitPoints);
        }
        // The hero strikes again whenever his last attack is over, and is kept alive.
        bool Fight(int frames, Func<bool> until, Action? each = null)
        {
            for (var i = 0; i < frames; i++)
            {
                if (until()) return true;
                each?.Invoke();
                world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                if (world.HeroAttack is null && world.Combat.Target(world.Session, Kerghan()) is { Dead: false, Build.Combat: not null } target) world.AttackCritter(target);
                world.Frames(1);
            }
            return until();
        }

        // His talk to the choice that makes him attack.
        void Say(params int[] replies)
        {
            foreach (var reply in replies)
            {
                Assert.AreEqual(DialogConversationPhase.AwaitingSelection, world.Dialog.Open?.Phase, $"the dialog awaits reply {reply} ({world.Dialog.LastNotice})");
                Assert.IsTrue(world.Dialog.Choose(reply), $"reply {reply} is offered ({string.Join(",", world.Dialog.Open!.Options.Select(o => o.ResponseId.Value))})");
                world.Frames(1);
            }
        }
        world.Dialog.Request(world.Speaker(Talk));
        Say(12, 31, 80, 85, 89, 93, 98, 118, 132, 199);
        Assert.IsNull(world.Dialog.Open, "the talk is over");
        Assert.IsFalse(AreaScriptFades.Take(world.Talk.Scripts, world.Use, new()), "the talk does not end the game");
        Assert.IsTrue(Fight(600, () => Form() == Second), "he attacks and enters combat as his second form");
        Assert.IsTrue(AreaUseScriptHost.Destroyed(world.Session, map.RuntimeMap, placed), "the first is gone");
        var second = Kerghan();
        Assert.IsTrue(Fight(600, () => Vitals().HitPoints < Vitals().MaxHitPoints), "a blow hurts him");

        // Damage without an attacker (a poison's, a script's) goes on past his script while he has more than the threshold.
        var before = Vitals().HitPoints;
        Assert.AreEqual("damaged 60", world.ScriptWrites.Damage(second, 60, 0, unresistable: true));
        Assert.AreEqual(before - 60, Vitals().HitPoints);
        Assert.AreEqual(second, Kerghan());

        void BecomesThird()
        {
            var form = Kerghan();
            SetHitPoints(Threshold);
            Assert.IsTrue(Fight(2000, () => Form() == Third), $"the next damage at {Threshold} hit points makes the third form ({Vitals()})");
            Assert.IsNull(world.Session.QueryCreatedObject(form), "the second form is gone");
        }
        CellCoord? stood = null;
        SetHitPoints(Threshold);
        Assert.IsTrue(Fight(2000, () => Form() == Third, () => stood = world.CellOf(second)), "the third form");
        Assert.AreEqual(stood, new CellCoord(Made()!.Cell.X, Made()!.Cell.Y), "on his tile");
        Assert.IsTrue(Vitals().HitPoints is > 0 and <= Threshold, $"with his share of hit points: {Vitals()}");
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == Kerghan()), "the AI host holds him");

        // Healed above the second threshold he takes the second form again, and loses it again.
        SetHitPoints(Recovers + 10);
        Assert.IsTrue(Fight(2000, () => Form() == Second), "his heartbeat gives him the second form back");
        BecomesThird();

        // His death runs the dying script: the two movies and the end of the game.
        var third = Kerghan();
        Assert.IsTrue(Fight(4000, () => world.Session.QueryNpcDead(third), () => { if (Vitals().HitPoints > 1) SetHitPoints(1); }), "a blow of the falchion kills him");
        var shown = new Queue<AreaScriptFade>();
        Assert.IsTrue(AreaScriptFades.Take(world.Talk.Scripts, world.Use, shown), "the game ends");
        CollectionAssert.AreEqual(new[] { 2, 5 }, shown.Select(f => f.Movie).ToArray());
        Assert.AreEqual(third, Kerghan(), "he stays dead");

        var refused = ScrRefusalRecord.Shared.Entries().Select(entry => entry.Format()).ToArray();
        Assert.AreEqual(0, refused.Length, string.Join("\n", refused));
        Console.WriteLine($"{mode}: {world.FrameCount} frames, {world.Session.QueryCreatedObjects(map).Count} created objects");
    }
}
