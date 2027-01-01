# How the two sets of rules differ

The game has two sets of rules, chosen at the first start and changed at any time in the options:

- **Original** keeps the rules of *Arcanum* 1.0.7.4, odd ones included.
- **Steamwoven**, the default, repairs its bugs, makes doubtful rules more logical and adds a few things.

Crashes and the like are repaired in both and are not listed here. This page lists every other difference, one line
each, by area of the game:

- [Combat: blows, damage, shooting](#combat-blows-damage-shooting)
- [Combat: turns and orders](#combat-turns-and-orders)
- [How NPCs behave](#how-npcs-behave)
- [Magic and technology](#magic-and-technology)
- [Items, trade, experience](#items-trade-experience)
- [Talk, quests, scripts](#talk-quests-scripts)
- [Walking and doors](#walking-and-doors)
- [Followers and orders](#followers-and-orders)
- [World map, travel, saves](#world-map-travel-saves)
- [Sound and picture](#sound-and-picture)
- [Interface](#interface)
- [Decided, not built yet](#decided-not-built-yet)

## How to read it

**Original** and **Steamwoven** say what the player meets under each set of rules. **Proposal** says what should become of the
difference:

- **Fix in both**: the original's behaviour is plainly a mistake that nobody would take for a rule, a trick or a part of the balance. It
  should be repaired under both sets of rules, and the difference should go.
- **Keep split**: the difference stays. The original may have meant it, the balance of the whole game rests on it, players make use of
  it, or it is an addition of ours.
- **Borderline** after either: there is a good argument for the other choice too.

**The proposals are of 1 January 2027 and the project's owner has not decided them yet.** A decision changes its line. On that day
there were 216 lines: 151 to fix in both (13 of them borderline) and 65 to keep (25 borderline).

Almost everything said of the original comes from reading its code and data, not from watching the running game. The last column is for
developers: the name of the switch, whose exact description is in the [registry of rule modes](../world/rule-modes.md#registry). A new
difference gets the next free number, whatever its area.

## Combat: blows, damage, shooting

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 1 | With three backgrounds, health depends on the ground and the light: a badly wounded hero can "die" by walking through a door, with no end of the game and nothing left to do | A place alone never kills, 1 hit point stays | Fix in both | The game is stuck with a dead hero | `PlaceChangeKills` |
| 2 | The penalty of 30 for using a skill on somebody in a bed counts twice | Counts once | Fix in both | Counted twice by mistake, and rare | `InvocationModifierCountedTwice` |
| 3 | Effects on armor class count twice | Count once | Keep split | Plainly a mistake, but the strength of all protective magic rests on it | `ArmorClassEffectsCountedTwice` |
| 4 | A critical hit on oneself is rolled twice | Rolled once | Fix in both | The same call made twice by mistake | `CriticalSelfHitRolledTwice` |
| 5 | A blow that hits the attacker himself gets the backstab bonus | No bonus | Fix in both | Makes no sense | `BackstabDamageOnSelfHit` |
| 6 | Cover at a corner counts along both ways round it, and a corner muffles sound twice | Counts along one way | Keep split | It touches the aim of the whole game | `CornerStepCountsBothRoutes` |
| 7 | A shooter walks right up to a target that stands still | He stops as soon as he can shoot | Keep split, borderline | The test in the code is upside down, but the repair makes every shooter stronger | `RangedApproachSkipsClearShot` |
| 8 | In turn-based combat the hero throws things for free | A throw costs 2 action points | Keep split | A known trick, and it changes the balance | `PcThrowCostsNothing` |
| 9 | An NPC that walks up and then throws or uses an item pays for the last step twice | It pays once | Fix in both, borderline | A leftover amount is charged; enemies become a little stronger | `EndStepRechargesPendingCost` |
| 10 | When a shot hits somebody who stood in the way, the intended target learns of the attack and the wounded one does not | The wounded one reacts | Keep split, borderline | The code does it on purpose, and the repair changes who becomes an enemy | `RangedBlockerHitNotifiesAimedTarget` |
| 11 | Some attacks can never hit: an elf in chain mail with an axe swings, but his moment of impact lies after the end of the animation | The blow lands on the last frame | Fix in both | A mistake in the data | `ActionFramePastLastNeverHits` |
| 12 | A shot strikes a target that vanished while it flew | It flies on as a miss | Fix in both | Damage and experience for a target that is not there | `ShotStrikesGoneTarget` |
| 13 | A target killed or transformed by the hit still runs its script for being hurt, which can make a second Kerghan | It does not | Fix in both | A creature too many | `GoneTargetAsksDamageScript` |
| 14 | Scattered throws, missed shots and returning boomerangs can fly past their goal, which is moved by the color of a pixel | They fly to their goal | Fix in both | Random data in place of a direction | `FlightRestartMovesDestination` |
| 15 | A boomerang goes one tile too far when it turns back | It turns at once | Fix in both | A mistake in the flight | `TurningTickKeepsStepping` |
| 16 | An NPC's returning boomerang closes the player's open conversation | The conversation stays | Fix in both | A technical mistake | `NpcBoomerangEndsDialog` |
| 17 | Arrows, thrown things and spell missiles over water are drawn sunk into it | They fly above the water | Fix in both | A drawing mistake | `ProjectileWades` |
| 18 | An NPC about to throw a grenade does not mind the hero in the blast, so a follower may throw it at his feet | The hero in the blast stops the throw | Keep split, borderline | It looks like an oversight, but that is not proven | `GrenadeIgnoresPcsInBlast` |
| 19 | A hero knocked down may stand up at once and for free, and a stun may be lost, all by the moment it happens | He lies until his own turn and pays 5 action points, and the stun lasts | Keep split | The repair makes combat harder for the hero | `RefusedGetUpStands` |
| 20 | Opening the hero's character sheet ends his fall: he stands at once if he was getting up, else his next order gets him up | The sheet changes nothing | Keep split | A loophole of the same kind as number 19 | `SheetEndsHeroFall` |

## Combat: turns and orders

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 21 | Turn-based combat begins only with the enemy's first blow | It begins as soon as an enemy the party sees goes over to attack, and he has the first turn | Keep split | Our addition | `TurnBasedFightWaitsForBlow` |
| 22 | Before the hero's first turn another fighter begins an action that is cut off | The hero begins the round | Fix in both | A cut-off turn: an item is used up and nothing happens | `CombatEntryRunsHeadSubturn` |
| 23 | The first turn of a new round sometimes starts twice | It starts once | Fix in both | A technical mistake | `FirstSubturnStartedTwice` |
| 24 | The test whether a fighter is stuck compares with the action points of the one before him | It takes his own | Fix in both | A technical mistake | `StallCheckKeepsPreviousActionPoints` |
| 25 | When the hero collapses from exertion, the next fighter loses his action points | Nobody else loses any | Fix in both | The wrong one pays | `OverexertionKnockoutClearsNextActionPoints` |
| 26 | Loading a save made in the middle of a round begins the fight's rounds anew | The round goes on where it was | Keep split | A limit of the original's saves, not a mistake | `RoundRebuiltOnLoad` |
| 27 | When a follower hits the hero by accident and the fight begins, the follower gets the turn | The hero keeps the turn | Fix in both | A follower is taken for an enemy | `OwnFollowerAttackTakesTurn` |
| 28 | With auto attack on, an idle hero strikes back at his own follower for an accidental hit | He never strikes back at his own | Fix in both | A follower is taken for an enemy | `HeroAttacksBackAtOwnFollowers` |
| 29 | An order given with Shift that cannot begin ends the whole turn | The turn stays | Fix in both | Nothing was done and the turn is lost | `RefusedApproachEndsTurn` |
| 30 | A follower ordered to break a thing that cannot be broken strikes it for ever | He gives up, at the latest after ten blows in a row without damage | Fix in both | An endless loop | `OrderedAttackOnUnbreakableNeverEnds` |
| 31 | An NPC beside its target with a wall or a closed door between them begins its attack again and again and never strikes | It walks to a tile it can strike from | Fix in both, borderline | An endless loop; such enemies become more dangerous | `BlockedAttackerStandsStill` |
| 32 | When the way ends with a window, the hero jumps in and forgets his order | He carries it out | Fix in both | The same order works from one tile farther away | `WindowJumpEndsOrder` |
| 33 | A jump through a window is free, though the pointer shows a price | It costs an ordinary step | Fix in both, borderline | The game does not take the price it named; one can make use of it | `WindowJumpIsFree` |
| 34 | Who jumps through a window neither notices nor sets off the trap behind it | The trap works as after any step | Keep split | A useful trick | `WindowJumpPassesTraps` |
| 35 | The glow of a maintained spell hides from the game what a character is doing: town routes are cut short, a hero does not strike back | The glow changes nothing | Fix in both | It depends on which slot happens to be free | `OverlayHidesRun` |
| 36 | A hero who drank wine can freeze when attacked and not strike back | He strikes back | Fix in both | A chance movement is taken for being busy | `WineFidgetRefusesAttackBack` |
| 37 | The small idle movements of standing characters stop one day until the game is started again | They go on | Fix in both | A technical mistake | `TimedFidgetChainNeverRestarts` |
| 38 | Aiming at the arm shows the pointer of the leg, and the other way round | Each has its own pointer | Fix in both | Two pictures swapped | `CalledShotCursorsSwapped` |

## How NPCs behave

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 39 | A bystander who ran from a fight calls the guards against whoever he fears, even a follower who fought off robbers | He calls them only against one who attacked him or is his enemy | Keep split, borderline | It may be meant as panic | `FrightenedBystanderCallsHelp` |
| 40 | An NPC without a leader does not help its allies against the hero, and such a guard leaves a lone aggressor alone | They help and step in | Keep split | Plainly a mistake, but it changes who fights whom in the whole game | `UpsetPartyMatchesMissingLeader` |
| 41 | A gang's leader decides to flee as if he were alone | He counts his followers | Keep split | Not clear whether it was meant; it changes how long enemies stand | `NpcLeaderPartyCountsAlone` |
| 42 | Who surrendered is still marked as fighting | The mark goes | Fix in both | A technical mistake | `SurrenderKeepsCombatModeFlag` |
| 43 | An NPC that should let go of its target keeps hold of it | It lets go | Fix in both | A technical mistake | `LockedNoneStateFights` |
| 44 | A witness close by hears of an attack twice | Once | Fix in both | Called twice | `WitnessHandledTwice` |
| 45 | An NPC's spell is sometimes aimed at another target than the one chosen | At the chosen one | Fix in both | A wrong target is passed on | `EnemyListFocusTakesSpellTarget` |
| 46 | A follower told not to attack still does not fight after he has left the hero | The order ends when he leaves | Fix in both | The order outlives the service | `NoAttackSurvivesLeaving` |
| 47 | An NPC that is refused a fight still uses the spell or item it chose for it | It does not | Fix in both | A refusal carried out by half | `NoAttackKeepsChosenAction` |
| 48 | An NPC that flees sometimes skips its escape spell because of an old mark | It casts it | Fix in both | A technical mistake | `StaleSpellFleeSkipsFleeSpell` |
| 49 | An NPC whose surrender was refused runs away all the same | It does not | Fix in both | The decision and the act differ | `FleeGoalAfterRefusedSurrender` |
| 50 | Recovering from blindness, a crippled limb or a stun can undo a change a script has just made | The change stays | Fix in both | Old data written over new | `GateRecoveryWritesStaleFlags` |
| 51 | An NPC that stepped aside into a dead end never flees again | It flees as before | Fix in both | A mark for a moment stays for ever | `SpreadOutSetsNoFlee` |
| 52 | The game remembers only the first list an NPC asked for, of its spells or of its items, and that one goes stale | The lists are kept up to date | Keep split, borderline | It changes which spells every NPC chooses | `AiListCacheKeepsFirstList` |
| 53 | A healer decides whether to cure another's fatigue by looking at his own | He looks at the one he heals | Fix in both | The wrong one is examined | `HealFatigueRungForOthers` |
| 54 | When an NPC may pick another target for a spell, the least intelligence is tested on the first target for all of them | Tested on each | Fix in both | No spell in the game sets such a limit, so the switch is needless | `RedirectTestsTargetIntelligence` |
| 55 | When the hero comes back to a map, one who hunts him and has not struck yet vanishes from beside him and stands at his post | He goes on hunting | Keep split, borderline | Leaving the map helps to shake off a chase | `HunterGoesHome` |
| 56 | When the hero comes back, an NPC lying unconscious is moved to its post | It lies where it fell | Fix in both | Only death is asked for | `UnconsciousGoesHome` |
| 57 | An NPC just put to bed walks off its bed asleep | It sleeps in the bed | Fix in both | Plainly absurd to see | `SeatedWandererWanders` |
| 58 | 82 NPCs with a constant animation never stroll, though they are set to | They stroll | Keep split | Not clear what was meant, and it changes how towns look | `AutoAnimatorNeverWanders` |
| 59 | One who is paralyzed or turned to stone while walking may still open a door | He stops at once | Fix in both | Follows from how the project already treats paralysis | `HeldWalkerOpensDoor` |
| 60 | A deliberate blow at one's own follower improves his attitude | It lowers it | Keep split, borderline | It looks like a wrong sign, but the proof is weak; it touches the loyalty of followers | `FollowerHitRaisesReaction` |
| 61 | From the second time on, poison wears off twice as fast | Always at the same pace | Keep split | Plainly a mistake, but the repair makes poison stronger | `PoisonRecoveryTwice` |
| 62 | After a load NPCs begin to think at random moments | They go on where they were | Fix in both | The player will not notice, so the switch is needless | `RebuildOnLoad` |

## Magic and technology

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 63 | Magic resistance makes the target's saving throw worse | It makes it better: +1 for each 10 % | Keep split, borderline | Against the game's manual, but all combat magic rests on it | `SaveSubtractsResistance` |
| 64 | When the target resists in part, maintaining a spell costs the plain price and the raised one | Only the raised one | Fix in both | Paid twice | `MaintenancePaysBoth` |
| 65 | The raised price is also taken for free spells and after a failed payment | It is not | Fix in both | A price that should not be there | `SurchargeAlways` |
| 66 | The game's count of the spells a creature maintains is always 0, so an NPC does not see that it has too many | They are counted | Fix in both | The count in the code always gives 0 | `MaintainedCountIsZero` |
| 67 | A spell that cannot be resisted ends right after it began | It lasts its time | Fix in both | One mark with two meanings. Six scripts that set it must be checked first | `UnresistableIsFinalEnd` |
| 68 | Who reflects a spell in full pays whatever was paid last by anybody | The price of the reflected spell | Fix in both | A leftover of another payment | `ReflectionPaysLastCost` |
| 69 | Spells broken off by a new one are left without their end | They end properly | Fix in both | A technical mistake | `ReEntryDropsRuns` |
| 70 | An event of a spell that is over can strike a new one | It goes with its spell | Fix in both | A technical mistake | `FreeKeepsOtherEvents` |
| 71 | A target that reflects a spell and resists it leaves the caster swapped for the targets after it | The caster is put back | Fix in both | A technical mistake | `ResistedReflectionKeepsSwap` |
| 72 | A spell that could not even begin is paid for | It costs nothing | Fix in both | Paying for nothing | `GoalRefusalChargesBegin` |
| 73 | A spell broken off before it takes effect is charged even when it is a free one | A free one stays free | Fix in both | Paying for nothing | `GoalEndChargesAnyRun` |
| 74 | A magic weapon or armor sets itself off by its own damage, over and over, until the target dies or the charges run out | Each item fires once | Fix in both, borderline | An endless chain; one weapon (item 6130) becomes weaker | `ItemRunDamageFiresHooks` |
| 75 | An NPC uses a wand without spending charges | It spends them | Fix in both, borderline | A mark meant only for scrolls and food is cleared; enemies' wands will run dry | `AiItemCastClearsAnySource` |
| 76 | An entangled target sometimes gets no new chance to break free when it is hit | It always gets one | Fix in both | The kind of another target is asked | `ReResistReadsCachedTargetType` |
| 77 | Disintegrate also destroys a creature its damage did not kill, without experience for the kill | The living stay | Fix in both, borderline | A living creature vanishes without a death; it is also a way to be rid of an invulnerable one | `EyeCandyDestroysTheLiving` |
| 78 | An NPC can cast Disintegrate on the hero, though the spell's data forbid it | The ban holds | Fix in both, borderline | Against the game's own data; the hero can no longer be destroyed in an instant | `NoPcNeedsCritterBit` |
| 79 | Leaving the map cuts Disintegrate short: the target stays there with its things | The destruction is finished | Keep split | A useful loophole | `LeavingTheMapLosesTheDestroy` |
| 80 | The glow under a shrunken creature is cut to a quarter | The whole glow shrinks | Fix in both | A drawing mistake | `ShrunkUnderlayIsCropped` |
| 81 | After his spell Kerghan stands facing the way he faced before | He stays turned to his target | Fix in both | A drawing mistake | `CastAnimationUndoesTurn` |
| 82 | Body of Air, Body of Fire and Body of Water wipe out other properties of the creature for good | The properties stay | Fix in both | Data of others is overwritten | `ElementalFlagsAssigned` |
| 83 | At hard difficulty the hero's death spell leaves its target a quarter of its health | It kills | Keep split, borderline | It can be read as a rule of the hard game | `DifficultyScalesKillDamage` |
| 84 | A spell's damage takes over properties of the weapon in the caster's hand: it can pass resistance and wear out armor | The weapon does not matter | Keep split, borderline | Plainly a mistake, but a useful trick for a battle mage | `SpellDamageUsesCastersWeapon` |
| 85 | A spell without damage that is partly resisted heals a hit point | It heals nothing | Fix in both | Damage below zero | `MarginTakesFromNoDamage` |
| 86 | Acid does not notice worn body armor, so the wearer is always hurt | Body armor protects him | Fix in both | The wrong numbers are compared | `AcidIgnoresBodyArmour` |
| 87 | The test for a summoned creature looks in the wrong place | It looks in the right one | Fix in both | Never met in the game, so the switch is needless | `SummonedTestReadsLastFlags` |
| 88 | A damage property that a spell's data give in a repeated line is lost | It is read | Fix in both | It changes no number, so the switch is needless | `RepeatedDamageFlagsLost` |
| 89 | A skilled technologist pays more charges than a mage for the magic of technological devices | He pays fewer | Keep split, borderline | It looks like a wrong sign, but it is the price of all such devices | `ItemCellsFavourMagick` |
| 90 | A device in a container does not find the charges lying beside it | It finds them | Fix in both | The wrong numbers are compared | `ContainerStackLookupFails` |
| 91 | The one schematic numbered 0 is used up when read and teaches nothing | It cannot be read and stays | Fix in both | An item lost for nothing | `RegistersSchematicZero` |

## Items, trade, experience

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 92 | The worse an item is damaged, the less its repair costs: a nearly broken one is almost free | The price grows with the damage | Keep split, borderline | The damage is taken off twice, but the economy of repair rests on it | `RepairQuoteCountsDamageTwice` |
| 93 | Merchants' goods are renewed almost exactly after 12 hours | After 12 to 24 hours | Fix in both, borderline | The code asks for 12 to 24 and gets 12; goods will be renewed a little less often | `RestockDelayIsNarrow` |
| 94 | A merchant's money can be won by gambling without a stake: a loss costs nothing | He does not gamble for his own money | Keep split | A useful loophole | `MerchantCoinsAreAFreeBet` |
| 95 | A bet that is cancelled uses up the roll and the fate point, so one can escape a loss | Both wait for a real bet | Keep split | A useful loophole | `UnsettledBetUsesRoll` |
| 96 | With the pickpocket pointer a body can be emptied from far away | The hero walks up to it | Keep split | A useful loophole | `PickPocketCursorOpensBodyFromAfar` |
| 97 | On another's turn a click on a quick slot uses the item for free | Refused, as by its key | Keep split | A strong loophole in combat | `QuickSlotClickIgnoresTurn` |
| 98 | Six NPCs in Ashbury and Tarant pay and are paid from another's purse, and so do creatures from some monster generators | Each from his own | Fix in both | A mistake in data and links | `StaleGoldHandleSharesStack` |
| 99 | The load is not reckoned anew when gold or ammunition joins a stack the hero carries | It is | Fix in both | A forgotten step | `EncumbranceLagsOnStackMerge` |
| 100 | With a full pack a ring cannot be moved to the other hand | It can | Fix in both | No room in the pack is needed | `WornMoveNeedsRoom` |
| 101 | A click on an item that needs no repair or identifying takes the price of the item before it | It takes nothing | Fix in both | Money for nothing | `ServiceKeepsStalePrice` |
| 102 | A refusal in the repair and identify windows is wiped at once | It stays on the screen | Fix in both | The message cannot be read | `ServiceClickClearsLine` |
| 103 | Letting go of the button that opened the repair or identify window pays at once for the item under the pointer | Only its price is shown | Fix in both | A purchase nobody chose | `ServiceReplyReleasePays` |
| 104 | Coins dropped on an old heap vanish together with it | They lie their two days | Fix in both | Money lost without a reason | `MergedStackKeepsOldDecay` |
| 105 | Gold put into a heap through its window lies there for ever | It vanishes in two days like everything else | Fix in both | A forgotten time limit | `StackGivenToPileStays` |
| 106 | In the barter window words and price run together | A space stands between them | Fix in both | A slip in the text | `QuotePartsRunTogether` |
| 107 | A right click on an item the hero has no strength or room to buy, take or steal explains nothing | The reason is given | Fix in both | Buying or taking by dragging does give it | `RefusedRightReleaseBuyIsSilent`, `RefusedRightReleaseTakeIsSilent`, `RefusedRightReleaseStealIsSilent` |
| 108 | Moving a key ring inside the pack gives its keys to a second ring | The keys stay | Fix in both | A side effect | `MovedKeyRingGivesItsKeys` |
| 109 | Near the limit, the message of a new level names more points than the hero has | It names the right number | Fix in both | A wrong number | `LevelMessagePointsBeforeCap` |
| 110 | The progress to the next level goes wrong with huge numbers | It is right | Fix in both | A number grows too large | `ProgressProductWraps` |
| 111 | A waiting follower gains the hero's level only if the hero is near | He gains it wherever he waits | Keep split, borderline | It may be a rule | `WaitingFollowersStepOnlyNearPc` |
| 112 | The Dark Helm leaves its effects when taken off, and they add up | They go with it | Fix in both, borderline | A script is wrong by one line; the effects can be piled up on purpose | `HelmetUnwieldKeepsEffect` |
| 113 | One item (6050) leaves its effect when taken off and sometimes wounds the wearer | The effect goes, nobody is hurt | Fix in both | The data name the wrong script | `ItemWieldOffEffectsStay` |
| 114 | Herbs grow again without limit each time one comes back | No more than six lie near one another | Keep split | A way to stock up on herbs | `CreatedItemsUnbounded` |

## Talk, quests, scripts

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 115 | A follower who lags behind does not hear that he is to speak: at the Crash Site the assassin's talk closes and begins again until Virgil is near | The word reaches him anywhere on the map | Fix in both | Reported by the owner as a bug | `FarCompanionMissesHisWord` |
| 116 | A talk a script begins during a fight or a blow is lost for good, for example Doc Roberts' payment | It waits up to 30 seconds | Fix in both, borderline | A quest's reward is lost; but the waiting time is our invention | `RefusedScriptTalkIsLost` |
| 117 | Quest 1079 is not completed if a follower entered that part of the map after the hero | It is completed | Fix in both | The quest cannot be finished | `TileVicinityKeepsEntryOrder` |
| 118 | A script that writes one flag can spoil those beside it | Only its own is written | Fix in both | It spoils the state of quests. All scripts must be checked first: one may rely on it | `GlobalFlagWriteSpills` |
| 119 | A script on the ground forgets the changes it makes to itself | They are kept | Fix in both | Those of items are kept. All scripts must be checked first: an event that repeats may come only once | `TileScriptChangesDiscarded` |
| 120 | A very long delay in a script is reckoned wrong | It is right | Fix in both | A number grows too large | `CallDelayWraps` |
| 121 | In a place full of scenery a script sees only 100 objects, and herbs may fail to grow | It sees all | Keep split | To be decided with number 114: without its limit there would be still more herbs | `VicinityListCapped` |
| 122 | A creature at the Crash Site does not run away, though its script says so | It runs | Fix in both | A script is wrong by one line | `CreatureRunTileNeverRuns` |
| 123 | What an NPC's first line of talk notes down can be overwritten when the script ends | It is kept | Fix in both | Old data written over new | `DialogEndStoreOverwritesFirstLine` |
| 124 | Examining four stones shows nothing | The text is shown | Fix in both | A mistake in the data | `StoneExamineTextLost` |
| 125 | Effects of a line and an NPC's last words that stand in the wrong field of the data are lost | They work | Fix in both | A mistake in the data | `NpcLineEffectsInResponseLost`, `ReplyFinalLineInResponseLost` |
| 126 | Five NPCs (four in Iron Clan HQ, one in the Ashbury underground) keep a talk that a patch of the map takes away | The talk is gone | Keep split, borderline | We guess what the patch meant, and five NPCs would stop talking | `MapPatchScriptZeroIgnored` |
| 127 | A general line of an NPC is sometimes picked from an empty place: an error message in place of words | Only from the lines that exist | Fix in both | The player sees an internal text | `GeneratedLinePickSpansGaps` |
| 128 | A line that cannot be said now wipes the text of the open talk | The text stays | Fix in both | Nothing to read, while the replies wait | `RefusedBarkBlanksBubble` |
| 129 | A hero short of money pays nothing in a talk, and the debt shrinks all the same | He pays what he has | Fix in both | Money counts that was never given | `ShortPayerPaysNothing` |
| 130 | Animals with no words of their own greet the hero like people | One cannot talk to such an animal | Keep split, borderline | It does no harm, and some may like it | `AnimalsGreetInWords` |
| 131 | Virgil, raised from the dead in the party, says nothing or speaks as his earlier self | He gives his thanks and speaks as himself | Fix in both, borderline | A mistake in the data; close to the rule on unused ideas | `RaisedVirgilLosesHisWords` |
| 132 | Raised from the dead, Waromon says the wrong words, Dante makes his offer again after he has come along, and the thanks of Torian Kel appear over everybody near him | Waromon says his own words, the talk with Dante ends, and the thanks appear over Torian Kel alone | Fix in both, borderline | A mistake in the data; close to the rule on unused ideas | `RaisedCompanionOfferSlips` |
| 133 | Magnus and Raven, raised and refused, give their first thanks again at each talk | They remember the refusal | Fix in both | A mistake in the data | `RaisedCompanionRefusalForgotten` |
| 134 | The spirits of 15 characters say a general line | They say the words written for them | Keep split | Unused ideas of the original come to life only in Steamwoven | `SpiritWordsUnheard` |
| 135 | A book or plaque whose text names no font loses its first letter | The whole text is shown | Fix in both | A mistake in showing the text | `UnprefixedMessageLosesFirstCharacter` |
| 212 | After Loghaire is raised from the dead, the ending of the Wheel Clan still speaks of a dead king | It speaks of a living one | Fix in both, borderline | A mistake in the data: the script sets 1 in place of 0 | `RaisedLoghaireCountsAsDead` |
| 213 | Vollinger cannot be raised; Jyheirad, Sogg Mead Mug and Gilbert Bates do not say their words after it | He can, and the words are said | Keep split | Unused ideas of the original come to life only in Steamwoven | `RaiseScriptsMisplaced` |
| 214 | The spirit of Elder Joachim says its last words and then greets the hero like a living man | It falls silent | Fix in both | A mistake in the data: the script lacks its end | `SpokenOutJoachimGreetsAsAlive` |
| 219 | In Tulla a hero who lost the medallion of the test he is to take never gets another, and the way to the mastery is closed | The master who set the test gives him one again; no merchant pays for it | Keep split | The loss is the player's own doing and may be meant; the masters' words do not say so | `LostTestMedallionStaysLost` |
| 221 | In Tulla a second master can give his medallion before the test of the first is passed; the mastery may then go to the wrong college | While a test is pending no other master offers one | Fix in both, borderline | A mistake in the data: three replies lack the question their twins ask. But a hero who lost the first medallion can go on that way | `SecondMasteryTestWhilePending` |

## Walking and doors

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 136 | A click more than 32 tiles away does not move the hero | He walks the long way | Keep split | A convenience of ours | `FarClickDoesNotMove` |
| 137 | When his way is blocked, the hero stops | He looks for a way round | Keep split | A convenience of ours | `RefusedStepEndsWalk` |
| 138 | Outside combat the hero is stopped by a passer-by who stands where a leg of his way ends | He passes | Fix in both | Anywhere else on the way he passes in the original too | `SegmentEndCritterEndsWalk` |
| 139 | In combat one can walk through somebody who stepped into the way, and stop on his tile | One cannot | Fix in both | Two on one tile | `MiddleStepPassesCritters` |
| 140 | A Wall of Force or Wall of Stone raised across the way does not stop who is walking | It stops him | Fix in both | Walking through a wall | `PlannedStepPassesNewPieces` |
| 141 | A broken piece of a Wall of Stone still blocks the way | The way is free | Keep split, borderline | That the piece vanishes is our invention, and it changes the strength of the spell | `BrokenPieceStillBlocks` |
| 142 | Who becomes overloaded while running runs on | He slows to a walk | Fix in both | The load is asked only at the start | `OverloadedRunnerRunsOn` |
| 143 | In fast turn-based combat a walk is one leap of up to 8 tiles, and the traps on the way are silent | Every tile counts as a step | Keep split | That is how the original's fast mode works | `FastWalkIsOneJump` |
| 144 | NPCs outside combat walk through the living | They go round if there is a way | Keep split | Done on purpose in the original | `NpcPlanPassesCritters` |
| 224 | An NPC or a companion whose way round an obstacle is more than about four times the straight distance stays where it is | It walks the long way round | Fix in both, borderline | It looks as if the NPC were stuck; but the limit is meant, and it keeps NPCs from long detours | `NpcLongWayRoundIsNoWay` |
| 145 | An NPC pushed off the middle of its tile begins its flight with a step backward, sometimes into a wall | It runs straight | Fix in both | A chance first step | `OffCentreFlightStepsBack` |
| 146 | A hero pushed off the middle of his tile can lose a click and stand for a second | He walks as usual | Fix in both | Control is lost | `OffCentreWalkLosesClick` |
| 147 | Sent elsewhere while walking, the hero sometimes takes one step too many | He turns at once | Fix in both | It depends on a frame of the animation | `RetargetWalksOneMoreTile` |
| 148 | To set a trap on a tile the hero always walks | He goes by the "always run" option and Ctrl | Fix in both | The only exception from a general rule | `TileUseWalks` |
| 149 | A held button leads the hero straight into the trap he has just noticed | He waits for a new press | Fix in both | The player has no time to decide | `HeldPressSpringsNoticedTrap` |
| 223 | A sneaking hero who never learned prowling stands still while the mouse button is held, and does not walk up to a place he cannot reach | He walks straight, as when he does not sneak | Fix in both | Control is lost | `HiddenWalkerHasNoStraightLine` |
| 150 | Only one half of a double door opens, and one walks through the other | Both open | Fix in both | Walking through a closed door | `OtherLeafStaysShut` |
| 151 | 2 containers and 42 doors and windows cannot be opened by a click | They can | Keep split, borderline | They stand on ground that cannot be walked on; some may be closed on purpose | `HeroRangeTestRefusesBlockedGround` |
| 152 | Calm NPCs jump through windows on their way | They go by the door | Keep split | The price of a window was set on purpose | `CalmNpcJumpsWindows` |
| 153 | An NPC stands before a locked door as if it had arrived, and flees from an enemy behind one | Such a door counts as a wall | Keep split, borderline | A shortcut of the original; it changes how NPCs flee | `RangeTestPassesLockedDoors` |
| 154 | An NPC that a script sends home from far away may stand still | It walks | Fix in both | The script's order is not carried out | `FarNpcWalkDoesNotStart` |
| 155 | A hero turned into another shape by magic cannot open doors | He can | Keep split | It looks meant: an animal has no hands | `PolymorphedPcMeetsPortalsAsWalls` |
| 156 | A hero entangled while running runs to the end of his way | He stops | Fix in both | The project already treats paralysis so | `EntangledPcKeepsMoving` |
| 157 | Animals, automata and a hero in an animal's shape cannot sneak | They sneak by their own skill | Keep split | It may be a rule, and it changes the strength of stealth | `MissingCrouchArtPreventsConcealment` |

## Followers and orders

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 158 | A follower sets out after the hero up to 5 seconds late | At once | Keep split | That is how the original feels | `FollowWaitsForAiPass` |
| 159 | A follower runs almost right up to the hero, even when told to keep away | He stops at his distance | Keep split, borderline | That is how the original feels | `FollowRunEndsBesideLeader` |
| 160 | A follower always runs, so behind a walking hero he stands and runs by turns | He walks along | Keep split | That is how the original feels | `FollowerAlwaysRuns` |
| 161 | The order to follow does not bring back a follower who waits | It brings back those within 10 tiles | Keep split, borderline | It looks like a mistake, but the distance is our invention | `FollowOrderNeverUnwaits` |
| 162 | The order on F6 is addressed to nobody and does nothing | All followers in reach follow the hero | Fix in both | A dead key | `PresetSixAddressesNobody` |
| 163 | Farewells are swapped: a friend leaves with hostile words, an enemy with friendly ones | The words fit the attitude | Fix in both | Lines swapped | `FarewellRangesSwapped` |
| 164 | An order from a portrait's menu can go to another follower with a similar name | It goes to the one clicked | Fix in both | The wrong one is ordered | `PortraitAddressesByNamePrefix` |
| 165 | A raised follower who will not come along leaves without a word | He gives the reason | Fix in both | Those who leave for the same reason do give it | `RaisedRefusalIsSilent` |
| 166 | An open menu of orders stops the follower | It does not | Fix in both | A side effect of drawing | `OrderMenuDrawStopsFollower` |
| 167 | The bubble of an order shows an internal sign, # | No sign | Fix in both | The player sees an internal text | `OrderBubbleShowsMark` |

## World map, travel, saves

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 168 | Where two places lie close together, passing by may discover neither | The nearest one in reach is discovered | Fix in both | The reaches of different places are mixed up | `DiscoveryUsesBestRadius` |
| 169 | After going round an obstacle the party takes one step of an old route | Only the steps it needs | Fix in both | A leftover of old data | `DetourKeepsStaleStep` |
| 170 | The last step of each leg of a journey takes no time | It takes time | Fix in both | A mistake in counting; journeys become a little longer | `SegmentEndAddsNoTime` |
| 171 | The party still travels by a waypoint that was deleted | The route is planned again | Fix in both | The line on the map shows another way | `DeletedWaypointKeepsSteps` |
| 172 | A journey taken up again runs from the old place, beside the drawn line | From where the hero is | Fix in both | The line on the map shows another way | `ReopenedRouteKeepsSteps` |
| 173 | In the Void the world map opens, with the party at its edge | It does not open | Fix in both | The Void is not on the world map | `MapWithoutAreaOpensWorldMap` |
| 174 | A journey broken off lands the party in the middle of the map square | As an arrival does, at the place itself when it is there | Keep split, borderline | It looks like a rule of the original | `CancelSkipsAreaSnap` |
| 209 | The view buttons of the world map end a journey | The journey goes on | Keep split, borderline | It looks like chance: the key Z changes the view too and does not end it | `ViewButtonsEndJourney` |
| 175 | A creature of a random encounter may appear far from it | Near the encounter | Fix in both | The search begins at the wrong spot | `EncounterSearchStartsAtHero` |
| 176 | When one leaves and comes back across midnight, NPCs are back at their posts, however short the absence | Only after a real absence | Fix in both | A mistake in reckoning time at midnight | `FoldOnDayChange` |
| 177 | When two former followers go home at the same moment, one is lost | Both go | Fix in both | A character is lost | `NonPlayerRequestsOverwriteEachOther` |
| 178 | An NPC sent to another map loses its timers | They go with it | Fix in both | A part of its state is lost | `NonPlayerMoveDropsEvents` |
| 179 | Saving the game upsets the reckoning of how long one was away from a place | It does not | Fix in both | A save should not change the world | `SaveStampsLoadedSectors` |
| 180 | A broken night lamp mends itself when one goes away and comes back | It stays broken until it is replaced in time | Fix in both | A test forgotten in one of two places | `SectorLoadReturnsBrokenNightScenery` |
| 181 | An NPC forgets an enemy who left for another map | It remembers | Keep split, borderline | Leaving the map ends a feud | `OpeningMapNullsLinksToLeftObjects` |
| 182 | After a load the dice fall differently | They fall the same, so loading again does not help | Keep split | The owner's choice, a matter of taste | `LoadKeepsRunningRandom` |
| 183 | After death the main menu comes at once | The hero's latest save is offered | Keep split | A convenience of ours | `DeathResetsToMainMenu` |
| 184 | For a race with only one gender, pressing the other clears the chosen background | Nothing changes | Fix in both | A refusal should change nothing | `RefusedGenderClearsBackground` |
| 217 | Going into most houses and dungeons marks an unused place, "A Place Unimportant", in the corner of the world map | It does not | Fix in both | The tiles of the house are taken for tiles of the world | `SectorOfAnyMapDiscoversArea` |
| 222 | A creature of a random encounter whose place was inside a cliff, a wall or water is set on free ground, and may later be put back into it | It is at home where it was set | Fix in both | Nobody can stand there | `MovedEncounterCreatureKeepsBlockedHome` |

## Sound and picture

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 185 | After loading a save made in combat, or after a movie during combat, the music of the place does not come back | It comes back | Fix in both | The music is lost | `CombatSaveLosesSchemes`, `CombatMovieLosesSchemes` |
| 186 | After a journey over the world map it can stay silent, for example where the journey began | The music of the place plays | Fix in both | The music is lost | `JourneyLosesSchemes` |
| 187 | 128 kinds of weapons strike without a sound | They sound by the material | Fix in both | An empty record in place of a sound | `EmptyHitRecordSilent` |
| 188 | Surf or a fire the hero walks up to is silent | It is heard from near | Fix in both | It depends on where the map was loaded | `SceneryLoopSoundDecidedAtBeginOnly` |
| 189 | A night fire that is out goes on crackling | It is silent | Fix in both | A sound without a source | `SwitchedOffSceneryKeepsSounding` |
| 190 | 20 sounds of the night never play | They play, past midnight too | Fix in both | A span of hours across midnight does not work | `HourWindowsNeverWrap` |
| 191 | The buttons that go through the followers in the barter window make no sound | They sound | Fix in both | The other buttons do | `FollowerCycleButtonsSilent` |
| 192 | Of a body or a thing lying in water only the lowest rows are drawn | It is drawn whole | Fix in both | A drawing mistake | `FlatWadingShowsLowestRowsOnly` |
| 193 | One who hides leaves his shadow behind | The shadow goes | Fix in both | A drawing mistake | `ConcealedCritterKeepsShadow` |
| 194 | Shadows from lamps and fires are off, and no window can turn them on | Up to four such shadows | Keep split | Unused ideas of the original come to life only in Steamwoven | `LightsCastNoShadows` |
| 225 | The shadow under a person or a creature is a black spot on dark ground | It is soft, and the ground is seen through it | Keep split | The look of the original is kept in its own rules | `ShadowTakesFixedAmount` |

## Interface

| No. | Original | Steamwoven | Proposal | Why | Switch |
| --- | --- | --- | --- | --- | --- |
| 195 | The order of turns is not shown | A list shows it | Keep split | Our addition | `TurnOrderListHidden` |
| 196 | Replies have no numbers and no keys | They are numbered and chosen by a digit | Keep split | Our addition | `DialogRepliesUnnumbered` |
| 197 | A click at the edge of a reply can choose the one beside it | The one under the pointer is chosen | Fix in both | The lines and the places to click differ in height | `DialogReplyRowsDrift` |
| 198 | The chance of success is shown only for a blow | On the gamepad's screens also for locks, theft, spells and more; with the mouse as in the original | Keep split | Our addition | `ActionChancesHidden` |
| 199 | The player cannot write notes on the maps | He can, with the key Q | Keep split | Our addition | `MapQuillUnreachable` |
| 200 | The small lamp on the bar never lights | It lights while Shift is held | Keep split | Our addition | `HotkeyLampNeverLit` |
| 201 | A spell refused for lack of action points says nothing | A message says so | Keep split, borderline | Our addition | `CastActionPointRefusalSilent` |
| 202 | Holding the plus of a spell college or a technological discipline buys and sells by turns | One step for a press | Fix in both | A mistake in the controls | `HeldDegreeStepAlternates` |
| 203 | Holding a button in a list pages to and fro and can press other buttons | It does not | Fix in both | A mistake in the controls | `HeldListPressRepeats` |
| 204 | A note with one very long word is not shown at all | The word is broken over lines | Fix in both | The text is lost | `WideWordBlanksWrittenText` |
| 205 | While the bar is hidden, the question how many items to move is not seen | The bar comes back | Fix in both | A question nobody can see | `QuantityAskedInHiddenBar` |
| 206 | Escape at the question how many closes the whole opening shop | Only the question is closed | Fix in both | The hero's outfit is lost | `EscapeLeavesAskingShop` |
| 207 | An item whose spell needs another item, used from a quick slot, finds nothing to point at | The inventory opens | Fix in both | The same spell cast from the spell list does open it | `QuickSlotPackTargetUnseen` |
| 208 | F7 on another's turn does not save, but closes the world map and ends the journey | The map stays | Fix in both | A refusal should change nothing | `RefusedQuickSaveClosesMap` |
| 218 | A master of a spell college reads a cost one point too low when the full cost is odd: 2 is shown, 3 is taken | The cost shown is the cost taken | Fix in both | Two roundings by mistake, and the price shown is wrong | `MasteredSpellCostToldShort` |

## Decided, not built yet

Today both sets of rules play these alike. The issue says what is left to do. When one is built, its line moves to the table of its area
and keeps its number. Number 216 is only proposed: the owner has not decided that it is to be built.

| No. | Original | Steamwoven | Proposal | Why | Issue |
| --- | --- | --- | --- | --- | --- |
| 210 | A sneaking hero with "always run" on pays 1 action point a tile | He pays 2 | Keep split | It changes the balance of stealth | [#6972](https://github.com/Simarglok/arcanum-steamwoven/issues/6972) |
| 211 | To attack a door the hero steps onto its tile | He strikes from the tile before it | Keep split | It may be meant | [#6973](https://github.com/Simarglok/arcanum-steamwoven/issues/6973) |
| 215 | An NPC that was once under mind control never flees again | It flees as before | Keep split, borderline | The mark may be meant to last | [#6977](https://github.com/Simarglok/arcanum-steamwoven/issues/6977) |
| 216 | Creatures and goods can appear before the player's eyes on a wide screen | Only beyond what is visible | Fix in both | The original was made for a view of 800 × 400. Today it depends on the window, not on the rules | [#6978](https://github.com/Simarglok/arcanum-steamwoven/issues/6978) |
