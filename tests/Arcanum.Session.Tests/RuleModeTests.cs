using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

[TestClass]
public sealed class RuleModeTests
{
    [TestMethod]
    public void EachModeComposesTheDomainProfilesOfTheSameName()
    {
        Assert.AreSame(GameRules.Steamwoven, GameRules.For(RuleMode.Steamwoven));
        Assert.AreSame(GameRules.Original, GameRules.For(RuleMode.Original));
        CollectionAssert.AreEqual(new[] { GameRules.Steamwoven, GameRules.Original }, GameRules.All.ToArray());
        Assert.AreSame(CombatAnomalyProfile.Steamwoven, GameRules.Steamwoven.Combat);
        Assert.AreSame(CombatAnomalyProfile.Original, GameRules.Original.Combat);
        Assert.AreSame(GameEventQueueProfile.Steamwoven, GameRules.Steamwoven.Events);
        Assert.AreSame(GameEventQueueProfile.Original, GameRules.Original.Events);
        Assert.AreSame(ScrRuleProfile.Steamwoven, GameRules.Steamwoven.Scripts);
        Assert.AreSame(ScrRuleProfile.Original, GameRules.Original.Scripts);
        Assert.AreSame(ReactionRuleProfile.Steamwoven, GameRules.Steamwoven.Reaction);
        Assert.AreSame(ReactionRuleProfile.Original, GameRules.Original.Reaction);
        Assert.AreSame(Arcanum.Simulation.Character.ExperienceRuleProfile.Steamwoven, GameRules.Steamwoven.Experience);
        Assert.AreSame(Arcanum.Simulation.Character.ExperienceRuleProfile.Original, GameRules.Original.Experience);
        foreach (var rules in GameRules.All)
        {
            Assert.AreEqual(RuleModeNames.Name(rules.Mode), rules.Name);
            // Every domain profile carries the mode's stable name, so traces and settings agree.
            Assert.AreEqual(rules.Name, rules.Combat.Name);
            Assert.AreSame(rules.Combat, CombatAnomalyProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Events.Name);
            Assert.AreSame(rules.Events, GameEventQueueProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Scripts.Name);
            Assert.AreSame(rules.Scripts, ScrRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Reaction.Name);
            Assert.AreSame(rules.Reaction, ReactionRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Data.Name);
            Assert.AreSame(rules.Mode == RuleMode.Steamwoven ? Arcanum.Data.Fixes.DataFixProfile.Steamwoven : Arcanum.Data.Fixes.DataFixProfile.Original, rules.Data);
            Assert.AreEqual(rules.Name, rules.Experience.Name);
            Assert.AreSame(rules.Experience, Arcanum.Simulation.Character.ExperienceRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Items.Name);
            Assert.AreSame(rules.Items, Arcanum.Simulation.Items.ItemRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Technology.Name);
            Assert.AreSame(rules.Technology, Arcanum.Simulation.Technology.TechnologyRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Magic.Name);
            Assert.AreSame(rules.Magic, Arcanum.Simulation.Magic.MagicAnomalyProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Travel.Name);
            Assert.AreSame(rules.Travel, Arcanum.Simulation.Travel.TravelRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Orders.Name);
            Assert.AreSame(rules.Orders, Arcanum.Simulation.Party.CompanionOrderRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Dialog.Name);
            Assert.AreSame(rules.Dialog, Arcanum.Scripting.Dialog.DialogRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Written.Name);
            Assert.AreSame(rules.Written, Arcanum.Data.Written.WrittenRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Navigation.Name);
            Assert.AreSame(rules.Navigation, Arcanum.Simulation.Navigation.NavigationRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Creation.Name);
            Assert.AreSame(rules.Creation, Arcanum.Simulation.Character.CharacterCreationRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Lifecycle.Name);
            Assert.AreSame(rules.Lifecycle, LifecycleRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Interface.Name);
            Assert.AreSame(rules.Interface, InterfaceRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Scene.Name);
            Assert.AreSame(rules.Scene, Arcanum.Simulation.Animation.SceneRuleProfile.FromName(rules.Name));
            Assert.AreEqual(rules.Name, rules.Stealth.Name);
            Assert.AreSame(rules.Stealth, Arcanum.Simulation.Skills.StealthRuleProfile.FromName(rules.Name));
        }
        Assert.AreSame(Arcanum.Simulation.Items.ItemRuleProfile.Steamwoven, GameRules.Steamwoven.Items);
        Assert.AreSame(Arcanum.Simulation.Items.ItemRuleProfile.Original, GameRules.Original.Items);
        Assert.AreSame(Arcanum.Simulation.Technology.TechnologyRuleProfile.Steamwoven, GameRules.Steamwoven.Technology);
        Assert.AreSame(Arcanum.Simulation.Technology.TechnologyRuleProfile.Original, GameRules.Original.Technology);
        Assert.AreSame(Arcanum.Simulation.Magic.MagicAnomalyProfile.Steamwoven, GameRules.Steamwoven.Magic);
        Assert.AreSame(Arcanum.Simulation.Magic.MagicAnomalyProfile.Original, GameRules.Original.Magic);
        Assert.AreSame(Arcanum.Simulation.Travel.TravelRuleProfile.Steamwoven, GameRules.Steamwoven.Travel);
        Assert.AreSame(Arcanum.Simulation.Travel.TravelRuleProfile.Original, GameRules.Original.Travel);
        Assert.AreSame(Arcanum.Simulation.Party.CompanionOrderRuleProfile.Steamwoven, GameRules.Steamwoven.Orders);
        Assert.AreSame(Arcanum.Simulation.Party.CompanionOrderRuleProfile.Original, GameRules.Original.Orders);
        Assert.AreSame(Arcanum.Scripting.Dialog.DialogRuleProfile.Steamwoven, GameRules.Steamwoven.Dialog);
        Assert.AreSame(Arcanum.Scripting.Dialog.DialogRuleProfile.Original, GameRules.Original.Dialog);
        Assert.IsTrue(GameRules.Original.Dialog.GeneratedLinePickSpansGaps);
        Assert.IsFalse(GameRules.Steamwoven.Dialog.GeneratedLinePickSpansGaps);
        // An animal without a dialog script says a greeting under Original only.
        Assert.IsTrue(GameRules.Original.Dialog.AnimalsGreetInWords);
        Assert.IsFalse(GameRules.Steamwoven.Dialog.AnimalsGreetInWords);
        Assert.IsTrue(GameRules.Original.Dialog.RefusedScriptTalkIsLost);
        Assert.IsFalse(GameRules.Steamwoven.Dialog.RefusedScriptTalkIsLost);
        Assert.IsTrue(GameRules.Original.Dialog.RefusedBarkBlanksBubble);
        Assert.IsFalse(GameRules.Steamwoven.Dialog.RefusedBarkBlanksBubble);
        Assert.AreSame(Arcanum.Data.Written.WrittenRuleProfile.Steamwoven, GameRules.Steamwoven.Written);
        Assert.AreSame(Arcanum.Data.Written.WrittenRuleProfile.Original, GameRules.Original.Written);
        // ARC-WORLD-072: LR4/LR7, a far click does not move under Original.
        Assert.IsTrue(GameRules.Original.Navigation.FarClickDoesNotMove);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.FarClickDoesNotMove);
        // ARC-WORLD-073: LR5, the walk ends before a segment's last step onto a living critter under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.SegmentEndCritterEndsWalk);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.SegmentEndCritterEndsWalk);
        // ARC-WORLD-3694: LR4/LR5/EX20, a refused step ends the walk under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.RefusedStepEndsWalk);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.RefusedStepEndsWalk);
        // ARC-WORLD-3897: LR12, in combat a critter on a middle step of the walk is passed under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.MiddleStepPassesCritters);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.MiddleStepPassesCritters);
        // ARC-AI-3997: LR14, an NPC out of combat mode plans past living critters under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.NpcPlanPassesCritters);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.NpcPlanPassesCritters);
        // ARC-RENDER-5552: WO11, a flight off the tile's centre begins with a step opposite the facing under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.OffCentreFlightStepsBack);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.OffCentreFlightStepsBack);
        // ARC-WORLD-5698: WO6, the hero's walk off the tile's centre loses its click before a refused forced step under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.OffCentreWalkLosesClick);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.OffCentreWalkLosesClick);
        // A retargeted walk goes one more tile straight on under Original only (R5747-1).
        Assert.IsTrue(GameRules.Original.Navigation.RetargetWalksOneMoreTile);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.RetargetWalksOneMoreTile);
        // A use on a tile asks no always-run rule under Original only (R6718-3).
        Assert.IsTrue(GameRules.Original.Navigation.TileUseWalks);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.TileUseWalks);
        // The repeats of a held button use a thing whose trap was just noticed under Original only (R6823-1).
        Assert.IsTrue(GameRules.Original.Navigation.HeldPressSpringsNoticedTrap);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.HeldPressSpringsNoticedTrap);
        // A hidden walker without prowling training gets no straight line under Original only (R6995-3).
        Assert.IsTrue(GameRules.Original.Navigation.HiddenWalkerHasNoStraightLine);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.HiddenWalkerHasNoStraightLine);
        // A way round longer than the walk's budget is no way for an NPC under Original only (R7005-1).
        Assert.IsTrue(GameRules.Original.Navigation.NpcLongWayRoundIsNoWay);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.NpcLongWayRoundIsNoWay);
        // The second leaf of a double door on a step (R6808-3).
        Assert.IsTrue(GameRules.Original.Navigation.OtherLeafStaysShut);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.OtherLeafStaysShut);
        // A Shift order out of reach costs the hero's turn under Original only (R6263).
        Assert.IsTrue(GameRules.Original.Combat.RefusedApproachEndsTurn);
        Assert.IsFalse(GameRules.Steamwoven.Combat.RefusedApproachEndsTurn);
        // A window at the end of a Shift order's way ends the order under Original only (R6303-4).
        Assert.IsTrue(GameRules.Original.Combat.WindowJumpEndsOrder);
        Assert.IsFalse(GameRules.Steamwoven.Combat.WindowJumpEndsOrder);
        // What the jump through a window costs and meets (R6352-1, R6352-2).
        Assert.IsTrue(GameRules.Original.Combat is { WindowJumpIsFree: true, WindowJumpPassesTraps: true });
        Assert.IsTrue(GameRules.Steamwoven.Combat is { WindowJumpIsFree: false, WindowJumpPassesTraps: false });
        // A held NPC opens the door on its next step under Original only (R5882-4).
        Assert.IsTrue(GameRules.Original.Combat.HeldWalkerOpensDoor);
        Assert.IsFalse(GameRules.Steamwoven.Combat.HeldWalkerOpensDoor);
        Assert.IsTrue(GameRules.Original.Combat.ProjectileWades);
        Assert.IsFalse(GameRules.Steamwoven.Combat.ProjectileWades);
        // A follower's run: its start, its end and its gait (R5879).
        Assert.IsTrue(GameRules.Original.Navigation is { FollowWaitsForAiPass: true, FollowRunEndsBesideLeader: true, RangeTestPassesLockedDoors: true, HeroRangeTestRefusesBlockedGround: true, FollowerAlwaysRuns: true });
        Assert.IsTrue(GameRules.Steamwoven.Navigation is { FollowWaitsForAiPass: false, FollowRunEndsBesideLeader: false, RangeTestPassesLockedDoors: false, HeroRangeTestRefusesBlockedGround: false, FollowerAlwaysRuns: false });
        // A calm NPC's way through a window (R5777-2).
        Assert.IsTrue(GameRules.Original.Navigation.CalmNpcJumpsWindows);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.CalmNpcJumpsWindows);
        Assert.IsTrue(GameRules.Original.Navigation.FarNpcWalkDoesNotStart);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.FarNpcWalkDoesNotStart);
        Assert.IsTrue(GameRules.Original.Navigation.PolymorphedPcMeetsPortalsAsWalls);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.PolymorphedPcMeetsPortalsAsWalls);
        // ARC-MAGIC-5460: CPB2, a planned step passes a created piece that came since under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.PlannedStepPassesNewPieces);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.PlannedStepPassesNewPieces);
        // ARC-MAGIC-5489: CPB3, a broken piece of Wall of Stone still blocks under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.BrokenPieceStillBlocks);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.BrokenPieceStillBlocks);
        // ARC-COMBAT-5524: GT230, the fast walk of a round is one jump under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.FastWalkIsOneJump);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.FastWalkIsOneJump);
        // ARC-WORLD-5393: VG5, VG6 and WM122, an overloaded runner runs on under Original only.
        Assert.IsTrue(GameRules.Original.Navigation.OverloadedRunnerRunsOn);
        Assert.IsFalse(GameRules.Steamwoven.Navigation.OverloadedRunnerRunsOn);
        // ARC-TECHNOLOGY-009: WRD3 and AMA5 are Steamwoven fixes with Original switches.
        Assert.IsTrue(GameRules.Original.Written.UnprefixedMessageLosesFirstCharacter);
        Assert.IsFalse(GameRules.Steamwoven.Written.UnprefixedMessageLosesFirstCharacter);
        Assert.IsTrue(GameRules.Original.Items.ContainerStackLookupFails);
        Assert.IsFalse(GameRules.Steamwoven.Items.ContainerStackLookupFails);
        // ARC-WORLD-087: WEA1 is a Steamwoven fix with an Original switch.
        Assert.IsTrue(GameRules.Original.Items.EncumbranceLagsOnStackMerge);
        Assert.IsFalse(GameRules.Steamwoven.Items.EncumbranceLagsOnStackMerge);
        // ARC-UI-030: NW4 is a Steamwoven fix with an Original switch.
        Assert.IsTrue(GameRules.Original.Creation.RefusedGenderClearsBackground);
        Assert.IsFalse(GameRules.Steamwoven.Creation.RefusedGenderClearsBackground);
        // ARC-UI-028: the death window is a Steamwoven addition; Original resets to the main menu (PD8).
        Assert.IsTrue(GameRules.Original.Lifecycle.DeathResetsToMainMenu);
        Assert.IsFalse(GameRules.Steamwoven.Lifecycle.DeathResetsToMainMenu);
        // ARC-DEV-077: GI6, Steamwoven restores the saved generator; Original goes on with the running one (PS32).
        Assert.IsTrue(GameRules.Original.Lifecycle.LoadKeepsRunningRandom);
        Assert.IsFalse(GameRules.Steamwoven.Lifecycle.LoadKeepsRunningRandom);
        // ARC-UI-056: CUA1 is a Steamwoven fix with an Original switch.
        Assert.IsTrue(GameRules.Original.Scene is { LightsCastNoShadows: true, ConcealedCritterKeepsShadow: true, ShadowTakesFixedAmount: true });
        Assert.IsTrue(GameRules.Steamwoven.Scene is { LightsCastNoShadows: false, ConcealedCritterKeepsShadow: false, ShadowTakesFixedAmount: false });
        Assert.IsTrue(GameRules.Original.Scene.FlatWadingShowsLowestRowsOnly);
        Assert.IsFalse(GameRules.Steamwoven.Scene.FlatWadingShowsLowestRowsOnly);
        Assert.IsTrue(GameRules.Original.Items.PickPocketCursorOpensBodyFromAfar);
        Assert.IsFalse(GameRules.Steamwoven.Items.PickPocketCursorOpensBodyFromAfar, "the hero walks up to the body");
        Assert.IsTrue(GameRules.Original.Stealth.MissingCrouchArtPreventsConcealment);
        Assert.IsFalse(GameRules.Steamwoven.Stealth.MissingCrouchArtPreventsConcealment);
        Assert.IsTrue(GameRules.Original.Interface.CalledShotCursorsSwapped);
        Assert.IsFalse(GameRules.Steamwoven.Interface.CalledShotCursorsSwapped);
        Assert.IsTrue(GameRules.Original.Interface.TurnOrderListHidden, "CH6: the original shows no turn order");
        Assert.IsFalse(GameRules.Steamwoven.Interface.TurnOrderListHidden, "the turn-order list is a Steamwoven addition");
        // ARC-UI-2019: numbered replies and the digit choice are a Steamwoven addition; the original's dialog shows no number and reads no key.
        Assert.IsTrue(GameRules.Original.Interface.DialogRepliesUnnumbered);
        Assert.IsFalse(GameRules.Steamwoven.Interface.DialogRepliesUnnumbered);
        // ARC-UI-2025: the dialog reply band's click rows drift against the drawn rows in the original (y / 20 against a 19 px pitch); Steamwoven hits the drawn row.
        Assert.IsTrue(GameRules.Original.Interface.DialogReplyRowsDrift);
        Assert.IsFalse(GameRules.Steamwoven.Interface.DialogReplyRowsDrift);
        // ARC-UI-4072 (OH24): a written text with a word wider than its area vanishes in the original; Steamwoven breaks the word.
        Assert.IsTrue(GameRules.Original.Interface.WideWordBlanksWrittenText);
        Assert.IsFalse(GameRules.Steamwoven.Interface.WideWordBlanksWrittenText);
        Assert.IsTrue(GameRules.Original.Interface.HotkeyLampNeverLit);
        Assert.IsFalse(GameRules.Steamwoven.Interface.HotkeyLampNeverLit);
        // HK16, IA4: a quick slot's click asks for no turn, and its item for the pack opens no pack, in the original only.
        Assert.IsTrue(GameRules.Original.Interface is { QuickSlotClickIgnoresTurn: true, QuickSlotPackTargetUnseen: true });
        Assert.IsTrue(GameRules.Steamwoven.Interface is { QuickSlotClickIgnoresTurn: false, QuickSlotPackTargetUnseen: false });
        Assert.IsTrue(GameRules.Original.Interface.SheetEndsHeroFall && !GameRules.Steamwoven.Interface.SheetEndsHeroFall, "R6875-4: the hero's own sheet ends his fall in the original only");
        Assert.IsTrue(GameRules.Original.Interface.RefusedQuickSaveClosesMap && !GameRules.Steamwoven.Interface.RefusedQuickSaveClosesMap, "R6918-5: a quick save refused on another's turn closes the world map in the original only");
        Assert.IsTrue(GameRules.Original.Interface.MasteredSpellCostToldShort && !GameRules.Steamwoven.Interface.MasteredSpellCostToldShort, "MG2: the windows tell less than the cast takes in the original only");
        Assert.IsTrue(GameRules.Original.Interface.MapQuillUnreachable, "WM126: nothing in the original takes the quill in hand");
        Assert.IsFalse(GameRules.Steamwoven.Interface.MapQuillUnreachable, "WM131: the key Q and the pad's R3 are Steamwoven additions");
        // ARC-MAGIC-5564: the original refuses a cast for too few action points without a word; the line is a Steamwoven addition.
        Assert.IsTrue(GameRules.Original.Interface.CastActionPointRefusalSilent);
        Assert.IsFalse(GameRules.Steamwoven.Interface.CastActionPointRefusalSilent);
        // ARC-UI-5430 (CHW29): a held degree or spell + buys and sells back in turn in the original; Steamwoven takes one step for a press.
        Assert.IsTrue(GameRules.Original.Interface.HeldDegreeStepAlternates);
        Assert.IsFalse(GameRules.Steamwoven.Interface.HeldDegreeStepAlternates);
        // ARC-UI-5614 (IW49): the follower cycle buttons are silent in the original; Steamwoven keeps their click (owner decision 2026-12-24).
        Assert.IsTrue(GameRules.Original.Interface.FollowerCycleButtonsSilent);
        Assert.IsFalse(GameRules.Steamwoven.Interface.FollowerCycleButtonsSilent);
        Assert.IsTrue(GameRules.Original.Interface.HeldListPressRepeats);
        Assert.IsFalse(GameRules.Steamwoven.Interface.HeldListPressRepeats);
        Assert.IsTrue(GameRules.Original.Interface.QuantityAskedInHiddenBar);
        Assert.IsFalse(GameRules.Steamwoven.Interface.QuantityAskedInHiddenBar);
        Assert.IsTrue(GameRules.Original.Interface.EscapeLeavesAskingShop);
        Assert.IsFalse(GameRules.Steamwoven.Interface.EscapeLeavesAskingShop);
        // ARC-UI-2268: the dialog window's look (reply band, no diagnostic chrome, bars stay drawn) is one in both settings: no rule switch is left for it.
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GameRules.For((RuleMode)7));
    }

    [TestMethod]
    public void NamesAreExactAndCaseSensitive()
    {
        Assert.AreEqual("steamwoven", RuleModeNames.Name(RuleMode.Steamwoven));
        Assert.AreEqual("original", RuleModeNames.Name(RuleMode.Original));
        Assert.IsTrue(RuleModeNames.TryParse("original", out var mode));
        Assert.AreEqual(RuleMode.Original, mode);
        Assert.IsTrue(RuleModeNames.TryParse("steamwoven", out mode));
        Assert.AreEqual(RuleMode.Steamwoven, mode);
        foreach (var text in new[] { null, "", "Original", "ORIGINAL", " original", "source", "default", "1" })
            Assert.IsFalse(RuleModeNames.TryParse(text, out _), text ?? "null");
    }

    [TestMethod]
    public void SessionStartsSteamwovenAndSwitchesWithoutTouchingState()
    {
        using var owner = Create();
        Assert.AreSame(GameRules.Steamwoven, owner.Rules);
        var version = owner.Version;
        var before = GameSessionSnapshotCodec.Encode(owner.Capture());

        Assert.AreEqual(GameSessionDisposition.Changed, owner.SelectRules(RuleMode.Original));
        Assert.AreSame(GameRules.Original, owner.Rules);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.SelectRules(RuleMode.Original));
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.SelectRules((RuleMode)(-1)));
        Assert.AreSame(GameRules.Original, owner.Rules);

        // A setting, not game state: the revision and the snapshot do not change.
        Assert.AreEqual(version, owner.Version);
        Assert.AreEqual(before, GameSessionSnapshotCodec.Encode(owner.Capture()));

        Assert.AreEqual(GameSessionDisposition.Changed, owner.SelectRules(RuleMode.Steamwoven));
        Assert.AreSame(GameRules.Steamwoven, owner.Rules);
    }

    [TestMethod]
    public void CreateAndRestoreTakeTheModeFromTheCaller()
    {
        var created = GameSessionOwner.Create(Descriptor() with { Rules = RuleMode.Original });
        Assert.AreEqual(GameSessionFailure.None, created.Failure);
        using var original = created.Owner!;
        Assert.AreSame(GameRules.Original, original.Rules);

        // The same save loads under either mode.
        var snapshot = original.Capture();
        using (var restored = Restore(snapshot))
            Assert.AreSame(GameRules.Steamwoven, restored.Rules);
        using (var restored = Restore(snapshot, RestoreOptions() with { Rules = RuleMode.Original }))
            Assert.AreSame(GameRules.Original, restored.Rules);

        Assert.AreEqual(GameSessionFailure.InvalidDescriptor,
            GameSessionOwner.Create(Descriptor() with { Rules = (RuleMode)2 }).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidDescriptor,
            GameSessionOwner.Restore(snapshot, RestoreOptions() with { Rules = (RuleMode)2 }).Failure);
    }

    [TestMethod]
    public void DisposedSessionRefusesRuleCalls()
    {
        var owner = Create();
        owner.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => owner.Rules);
        Assert.ThrowsExactly<ObjectDisposedException>(() => owner.SelectRules(RuleMode.Original));
    }
}
