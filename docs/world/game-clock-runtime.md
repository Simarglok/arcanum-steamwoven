# Bounded game clock runtime

Status: **Implemented bounded component**, ARC-WORLD-004. This is an independently
written, Godot-free C# authority in the existing `Arcanum.Simulation` assembly,
not a full world, scheduler, lighting system or original-runtime compatibility layer.
The task accepts `steamwoven-normalized-clock-v1` and only the bootstrap/query/
ordinary-advance/pause subset of the retired RES-020 policy (carried in [Original clock evidence](#original-clock-evidence-carried-from-the-res-020-policy)). Unselected P1–P3
remain **Research / Proposed**. Implementation is not independent review, PR
publication or verified merge delivery; those are separate exact-candidate gates.

## Evidence and deviations

The [versioned RES-020 policy][res020] (retired; its evidence is carried below) and [RES-018 research][res018] distinguish
Source, Data-observed, Proposal and Unknown. Source is a reading of the original's
functions at the cited addresses, evidence level F0 (not checked in the executable)
unless the [verification ledger](../research/original-verification-ledger.md) lists
them; it is not independent retail evidence. This runtime and its synthetic fixtures
are independently authored MIT work.
Selected startup year1885/hour15 is retained research data evidence, not a newly
observed original-data or executable result. Fingerprints supplied to this API
are declarations for binding, not an attestation that a resource was validated.

Accepted departures in this component:

- Absolute, nonnegative signed64 game milliseconds from calendar day0 **midnight**,
  not raw source two-word wire, a host epoch or elapsed time since bootstrap.
- Hour0 starts at0, hour15 at54,000,000; explicit bounded startup replaces source
  missing-file/skipped-key/static/`atoi` behavior. There is no missing-key fallback.
- Midnight normalizes at equality. DayIndex = timestamp /86,400,000 and remainder
  is0..86,399,999. Ordinary calendar has30 days/month,12 months/year; it does not
  reproduce the swapped source current-day/month getters.
- Hour/minute/second are whole values; subsecond remainder remains in
  MillisecondOfDay. Year is checked **long**, never narrowed to int. IsDay is `[6,18)`.
- Explicit already-admitted game duration, not unconditional8× wall time, source
  5/250 admission, nested menu counters or animation advancement. The host-side
  admission adapter `GameTimeFlow` (ARC-WORLD-010, below) is separate from the authority.
- `ExplicitWait` (ARC-WORLD-010) is a deliberate wait that advances while paused and
  keeps the pause disposition; `OrdinaryAdvance` keeps the paused no-op.
- Explicit pause disposition, no replay on resume. Freeze is a clock no-op,
  not a promise that already-due callbacks elsewhere are suppressed.

Original epoch, signed/unsigned/`atoi` extremes, source overflow/subtraction,
network behavior, resource precedence, save/gameplay/night/visual parity remain
**Unknown / NOT_VERIFIED**. Literal runtime tests prove the accepted policy, not
retail parity. Movement `SimulationTime`/`StepDuration` remain separate and unchanged;
no conversion or integration with [movement](grid-movement-runtime.md) is accepted.

## Host time flow (ARC-WORLD-010)

`GameTimeFlow` turns monotonic, nonnegative host milliseconds into admitted game
milliseconds for `OrdinaryAdvance`, following the bounded source worksheet of
[RES-020](#original-clock-evidence-carried-from-the-res-020-policy): the first
observation admits nothing; an interval under 5 ms admits nothing and keeps the
reference (short intervals accumulate); an admitted interval moves the reference and
is clamped to 250 ms, the excess discarded; game time gains 8 × the admitted interval
(one game hour per 7.5 real minutes at a steady frame rate). A host time that goes
backwards restarts the reference; `Reset()` forgets it. The 8× rate is a source
reading (F0), not an original-runtime measurement (**NOT_VERIFIED**). Pause stays the
clock's: the host keeps observing while paused and the clock ignores the ordinary
advance, so resume has no catch-up. Network gate counters, turn-based combat and
animation time are not modelled by `GameTimeFlow`. Tests: `tests/Arcanum.Simulation.Tests/Clock/TimeFlowTests.cs`.

## Frame clocks (ARC-DEV-121, MIG12 S2)

[K15](../architecture/clocks-frame.md) generalises the admission to the three clocks of the original's ping (TL14, TL15, TL26) as
pure rules; since S3 (below) the session is their one caller.
`GameTimeFlow.ObserveInterval` is the admitted real interval (the same 5 ms floor, reference-then-cut order, 250 ms cut, first and
backwards stamps as `Observe`, which is that interval times 8). `FrameClockKeeper` keeps the **real** stamp (starts at 1 ms) and the
**animation** stamp (starts at the start time) beside the game clock, whose authority stays `GameClockOwner`:
`Advance(hostMs, FrameFlags)` admits real `i` always, game `8i` unless paused or in a round, animation `8i` unless paused; a frozen
frame (message box, movie, slide show, fade, loading) observes no stamp and keeps the reference, so the next frame credits at most
250 ms. `Jump` adds a duration (0 is 1 ms) to the animation clock, ignoring pause and round, and reports the amount the
session adds to game time in the same call; `PlanJump` validates the same jump and changes nothing. `WorldMs` is the admitted animation time ÷ 8 (kept in 1/8 ms, jumps excluded), the run-local
time the viewer's tuned speeds will read. Refusals are typed (`FrameClockFailure`: negative host stamp, bad restored state, negative
duration, stamps within one admission of the 64-bit limit) and change nothing; the admission reference and world time are not saved.
Tests: `tests/Arcanum.Simulation.Tests/Clock/FrameClocksTests.cs`.

## The session's three clocks (ARC-DEV-122, MIG12 S3)

`GameSessionOwner` owns the three clocks: the game clock stays its `GameClockOwner` (token, revision, pause, calendar) and a
`FrameClockKeeper` beside it holds the real and animation stamps, which only the session moves. A new session starts real at 1 ms and
animation at the start time (TL15). Since S4 (below) the only path of ordinary game time is an open frame: `BeginFrame(hostMs, frozen)`
admits one host stamp and returns a `SessionFrame` of `8i` units that the caller spends with `Step(units)`; each step moves real, game
and animation time together by the session's own flags at that moment (the game clock's pause; a turn-based round stops game time only).
`JumpClocks(token, ms)` is a time jump (TL26): game and animation by the
same amount (0 is 1 ms), also while paused or in a round, world time untouched; the animation half is checked first, so a refusal
changes neither. The world-map travel step, the round's second (TL38), the change of place's timed advance and the palette's "+1 hour"
are jumps. A saved real or animation stamp within one admission of the 64-bit limit is refused at decode.
`QueryFrameClocks()` gives the participants' `FrameClocks`; `ResetFrameReference()` forgets the admission reference (the viewer's
`AreaAmbientDriver` calls it when it binds, so a new scene's first frame admits nothing, as the driver's own `GameTimeFlow` did; the
driver no longer owns one). The old public `AdvanceFrame` and `AdvanceGameTime` are gone (S4); `AdvanceGameTime` stays internal, the
shorthand of the session's own tests. The event queue is handed all three clocks (`GameEventClocks(real, game, animation)`) for every schedule
and pass; the 17 session kinds stay game-domain, so their deadlines are unchanged.

**Schema 70** saves the real and animation stamps in the `clock` section (`realMs` ≥ 1, `animationMs` ≥ 0) beside the game stamp; the
world milliseconds and the admission reference are run-local (a load credits nothing at its first frame). The step from schema 69 sets
real to 1 and animation to the saved game stamp: the two moved together in every older save except in a turn-based round, where the
animation clock was never advanced and the difference is not recoverable. Tests: `tests/Arcanum.Session.Tests/FrameClockStateTests.cs`,
the round's jump in `CombatRoundTests`, the driver over the session in `tests/Arcanum.World.Tests/AreaAmbientTests.cs`.

## The frame step (ARC-DEV-123, MIG12 S4)

`FrameStep` in `Arcanum.World` is the one place ordinary game time moves; the viewer's `AreaAmbientDriver.Tick` calls its `Run(hostMs,
frozen)` once a frame with the engine's millisecond stamp and nothing in the rules reads Godot time. One frame is, in order: the
change-of-place ping the host registered (TM12; as of S4 none was registered; since S5 the NPC ping is registered as the `placePing`, and the hero's is still pinged by the viewer in the frame of the request, CD7), the
admission (`GameSessionOwner.BeginFrame`: 5 ms floor, 250 ms cut, ×8), the passes of the event queue and the **frame participants**
(`IFrameParticipant.Step(FrameClocks, FrameFlags)`, in registration order, once, after the passes; the viewer's clock tap is the first one,
see below; the AI host joined in S5).

The frame's `8i` units are divided at the next due time of any of the three domains (`SessionFrame.UnitsUntil`: real time needs
`8 ms - carry` units a millisecond, game and animation time 1 ms a unit, a clock that stands under the current flags has no deadline), every
sub-step moves real, game and animation time together (`SessionFrame.Step`; the sub-millisecond share of real time is carried, so the
steps add up to the admitted interval exactly) and a pass fires real → game → animation after each, so an event fires at its own
deadline (decision GI5) and the result does not depend on how the host splits time into frames. The pause and the round are read again
at every step: behind the pause only real time moves, in a round game time stands and animation and real time go on (TL38), where the
old pump's game advance stopped. The bound (`FrameStepLimits`: 64 steps a frame, 8 passes a step) folds the rest of a frame into one
step and reports `Coalesced` (late firing). `FrameStep.Jump(ms)` is a time jump (TL26): not a frame, ignoring pause and rounds, followed by
the passes (the rest step hands its heal and end tests as `beforeEvents`, which run between the jump and the passes, ARC-WORLD-5400); `FrameStepReport.HourChanged` tells the host the clock hour changed (the lighting hour event), jumps included. A frozen frame
(TL25) observes no stamp, moves nothing and runs one pass and the participants. Only one frame is open at a time and a refused frame
throws without leaving one open. Tests: `tests/Arcanum.World.Tests/FrameStepTests.cs` (participants, deadlines whatever the frames are,
bound, pause, frozen, ping order, jump), `FrameClockStateTests` (the frame handle), `FrameClocksTests` (`Admit`, `Step`, `UnitsUntil`),
`AreaEventsTests` and `AreaAmbientTests` in the viewer tests.

## The viewer's world time (ARC-DEV-125, MIG12 S6)

The viewer registers one participant on each ambient driver's frame step, `FrameClockTap` (`src/Arcanum.World/Clock/FrameWorldClock.cs`):
after the passes of every frame it keeps the frame's `FrameClocks` and `FrameFlags` and moves no clock. `WorldTimeline` turns the tap's world
milliseconds (admitted animation time ÷ 8: it equals host time while the game runs, stops with the pause, is cut at 250 ms a frame, and is
not moved by a jump) into the viewer's one world time in microseconds, monotone: every change of source (a new tap after a quick load or a
rebuilt driver, a tap's first frame, a map without a driver) continues from the last value, so a deadline a consumer stored stays valid and
what the frame clock held back (a pause, a cut frame) is never credited at once; the host's own time, as an offset from that value, is the source
only where no frame runs (a map without a lighting driver, which has no frame step until S5's frame driver, a WORLD diagnostic scene, before
the first frame) and in an automated run unless the smoke asks (`_frameClockForSelfTest`; a literal test time
comes first, as before). The viewer's `WorldTime` (the hero's route and walk) and `WorldMilliseconds()` (the hero's attack and cast,
projectiles, spell missiles, eye candy, the dying and lying animations, body moves, the hero's knockdown, scenery, blood pools) read it, so
they stop behind the Esc pause and are not fast-forwarded by a round's second, a world-map step or a script's time action; the light
animation is the tap's world milliseconds since the map's lighting bound. The AI host keeps its own clock (`AiWorldMilliseconds()`) until S5
(ARC-DEV-124). Tests: `tests/Arcanum.World.Tests/FrameWorldClockTests.cs`, `tools/local_dev/test_world_clock_sync.py` and the map
stage's native check `frame clock` (`TerrainViewerFrameClockSmoke.cs`).

### Real-time steps (ARC-DEV-127, MIG12 S8)

The chains the original keeps on its real list are session events of the **real** domain: `travel.step` (the world-map journey) and
`combat.step` (the turn-based event), not saved, one pending of each (`GameSessionOwner.ScheduleRealStep` after the real clock,
`QueryRealStep`, `CancelRealStep`). A pass only reports a step that fell due (`SessionEventPassResult.RealSteps`); the frame step hands it to
the registered `IRealStepHost` right after the pass, schedules it again from now when the host returns a delay (the world-map step: 50 ms after the
start, then 62 ms) and runs one more pass, so the events a step's time jump made due fire in the same frame (TL20). Real time runs behind the pause
(TL24), so a step falls due behind the Esc menu while only its jump moves game time; the frames' split changes nothing (`RealStepTests`, `RealStepStateTests`).

## API and caller ownership

Namespace `Arcanum.Simulation.Clock`:

| Entry | Contract |
| --- | --- |
| `GameClockOwner.Bootstrap(ProfileBinding)` | Explicit validation before readiness. Returns `ClockBootstrapResult`: Ready/None with Owner and initial Snapshot, or Rejected/typed failure with **both null**. No public owner constructor. |
| `QueryClockSnapshot()` | Full detached immutable value, structurally equal on repeated reads. No time/revision change or publication. |
| `AdvanceGameTime(ClockToken,long durationGameMs,ClockAdvanceReason)` | Reason `OrdinaryAdvance` or `ExplicitWait`; any other value is InvalidReason. Negative duration rejects even paused. Zero, or paused with `OrdinaryAdvance`, yields equal-state NoChange after request/token validation. `ExplicitWait` advances while paused and preserves the disposition. Otherwise stage complete normalized output and revision+1 once. |
| `SetPaused(ClockToken,PauseDisposition)` | Identical disposition NoChange; reason-only change is semantic. Resume changes disposition/revision only, never advances time. |
| `Dispose()` | Idempotent, no semantic revision/publication. Every later query/advance/pause throws `ObjectDisposedException`, even a malformed/no-op request. Returned history remains readable. |

There is one sealed owner per successful construction, **not** a singleton or scene
service. The caller must serialize **all** calls, including queries and disposal.
There are no locks, concurrent exactly-once guarantees, wall-clock reads, event
streams, callbacks, registry, filesystem/MES reader, Godot or Movement dependencies.
Bootstrap validates declarations; the caller separately validates startup provenance
before supplying them. There is no implicit startup parameter or time source.

`ProfileBinding` is a readonly record struct with all required constructor arguments:
`ClockSchemaVersion:int`, `PolicyId:string`, `SourceRevision:string`,
`SourceDataSha256:string`, `StartupResourceSha256:string`, `StartYear:int`,
`StartHour:int`. Support requires schema1, exact policy
`steamwoven-normalized-clock-v1`, exact source pin above, each fingerprint exactly
64 lowercase ASCII hexadecimal characters, StartYear0..2,147,483,647 and StartHour0..23.
No trim, case folding, aliases or profile migration. Unsupported schema is
InvalidSchema; other malformed/unsupported declarations are InvalidProfile.
Default/null fields never produce a ready owner. A typed int cannot encode an
absent hour; external parsers must fail before constructing declarations rather
than silently mapping absence to zero. Default profile fails schema validation.

`ClockOwnerIdentity` is an opaque sealed immutable reference with no public
constructor, mutable fields, owner backreference or equality override. Each
successful construction allocates a fresh identity; two same-profile owners at
generation1/revision0 are distinct **by reference**, without random collision
assumptions or a registry. Identity is process-local, not persistent, cryptographic
or a global world lifecycle. Immutable references in snapshots do not leak the owner.

`ClockToken` contains nullable OwnerIdentity (default is invalid), the **entire**
ProfileBinding, Generation and Revision. Every field must equal the current token,
including on no-ops. Null/default/foreign identity, altered profile or differing
counters produce StaleToken. Tokens are equality/freshness guards, not access
control: a copied/forged tuple that exactly matches the current tuple is accepted.
Generation is fixed1; Revision starts0 and increments exactly once per semantic
change, even multi-day advance. Neither counter is reset/imported through public APIs.

`ClockSnapshot` is a readonly record struct containing ClockSchemaVersion,
OwnerIdentity, ProfileBinding, GameTimestampMs, PauseDisposition, Generation,
Revision, DayIndex, MillisecondOfDay, Hour, Minute, Second, DayOfMonth, Month,
Year, IsDay and the exact computed Token. No mutable collections, lazy views,
handles or owner references escape. `with` creates a detached edited value, not
owner state. Old values survive mutations/disposal but cannot authorize stale writes.

`PauseDisposition(bool Paused,PauseReason Reason)` is valid only when false/None
or true/User, true/Menu, true/TurnBased. Unknown enum values and inconsistent
pairs reject InvalidReason. Default false/None is valid resume. Mutation returns
readonly `ClockMutationResult`: Changed|NoChange|Rejected, bounded ClockFailure
and the **complete** Snapshot. NoChange/Rejected preserve all state and the token.

## Validation, atomicity and capacity

Order is deterministic, with disposed-check first:

1. Advance rejects negative duration (InvalidDuration), then unknown reason
   (InvalidReason). Pause validates the complete disposition (InvalidReason).
2. Compare exact current token (StaleToken), before zero/paused/identical shortcuts.
3. A validated no-op returns the complete unchanged snapshot without capacity checks.
4. Advance checks time addition (TimeOverflow), invokes the same complete calendar
   derivation (CalendarOverflow), then checks revision capacity (RevisionExhausted).
   Pause checks revision capacity for a changed disposition.
5. Construct the complete immutable next snapshot and replace stored state **once**.

Every typed failure leaves the complete previous snapshot intact. Queries and
valid no-ops work at time/revision9,223,372,036,854,775,807; changes never wrap.
The closed vocabulary is None, InvalidSchema, InvalidProfile, InvalidState,
InvalidDuration, InvalidReason, StaleToken, TimeOverflow, CalendarOverflow,
RevisionExhausted. InvalidSchema/Profile are construction failures; InvalidState
is internal descriptor/domain rejection. A malformed string duration cannot enter
the typed long API: this component implements no JSON request parser.

Public supported inputs cannot overflow signed64 **Year**: at maximal StartYear
and timestamp its maximum is2,444,016,955. At longMax timestamp the literal fields
are day106,751,991,167/remainder25,975,807/hour7/minute12/second55/date18/month10.
No supported public owner calendar-overflow/atomic-retention PASS is claimed.
The production internal `ClockCalendar.TryDerive` uses checked long arithmetic;
friend tests exercise **that same function** with extended arithmetic operand
startYear=longMax: timestamp31,103,999,999 yields yearlongMax, while31,104,000,000
reports CalendarOverflow with no derived output. This is a pure capacity probe,
**not** an accepted public profile or retained-owner domain. Reachable time/revision
failures assert full owner retention through the actual mutation paths.

Existing friend-assembly access permits validated internal `ClockDescriptor` /
`GameClockOwner.FromDescriptor` construction of near-capacity time/revision. This
shares profile validation and derivation with Bootstrap, enforces nonnegative
time/revision, generation1 and valid pause, and allocates fresh identity. It has
no bypass flag, reused identity, substitute owner or public test setter. It is not
Restore, persistence or a way to extend public startup bounds.

## Independent runtime tests and research mapping

[Clock tests](../../tests/Arcanum.Simulation.Tests/Clock/) call production APIs with
synthetic fingerprints. Complete expected snapshots/fields, counters, disposition
and failure are literal independently authored or separately computed expectations;
no production calendar helper/constants or Python worksheet evaluator supplies
expected public behavior. Tests also assert complete post-call state and histories.
The shared-calendar capacity probe is deliberately classified separately above.

| RES-020 fixture ID/family | Production C# test (class.method) / adaptation |
| --- | --- |
| boot-zero, init | `BootstrapOwnershipTests.ExplicitStartup` (0/15 plus minyear/maxyear/hour23) |
| boot-missing, boot-hour24, invalid-schema | `MalformedProfilesFailBeforeReadinessWithoutNormalization`; missing declarations/default/null fail before readiness, no malformed prior owner query |
| boundary-dawn-before/at/after, boundary-dusk-before/at/after, boundary-midnight-before/at/after | `CalendarBoundaryTests.NormalizedBoundaryThroughOrdinaryAdvance`, nine literal full-state rows through ordinary Advance from0 |
| calendar-0/29/30/359/360/361, advance-multiday | `OrdinaryCalendarAndMultiDayAdvance`, ordinary fields only; no source swapped-current accessor |
| advance-one | `AdvanceOneMillisecondCrossesMidnightOnce`, real mutation from86,399,999 to86,400,000 |
| query, query-detached | `BootstrapOwnershipTests.QueriesAreEqualDetachedAndIndependentOwnersHaveDistinctIdentity` |
| zero, paused-zero, paused-positive, negative, negative-paused, pause, pause-repeat, pause-reason | `MutationTests.ZeroPauseReasonResumeAndExplicitAdvanceHaveExactRevisions` |
| resume | `ResumeDirectlyFromMenuHasNoCatchup` and the longer reason sequence |
| foreign-profile, stale-generation, stale-revision | `AllTokenFieldsGuardChangesAndNoopsEvenWhilePaused`; generation adapted to fixed1; all profile fields/default/foreign/forged identity/counters on changed and no-op requests |
| invalid-state | `ValidatedFriendDescriptorsCannotImportUnsupportedStateOrIdentity` rejects before ready; `MalformedRequestPrecedencePreservesCompleteValidState` retains valid existing owner, not invalid research descriptor parity |
| invalid-reason, invalid-duration | `MalformedRequestPrecedencePreservesCompleteValidState`, unknown enum/inconsistent pause/negative long; JSON string duration is unrepresentable in this API |
| time-edge, time-overflow | `TimeCapacityAcceptsEdgeRejectsOverflowAndAllowsNoops` |
| revision-noop, revision-overflow | `RevisionCapacityStagesCompleteChangeThenRejectsWithoutPartialState`; both Advance and Pause, identical/reason-only/resume at exhaustion |
| additional (absent from worksheet) | `MaximalPublicProfileCanReachLongMaxTimeWithoutNarrowingYear`, `SharedProductionCalendarReportsSignedYearCapacityWithoutClaimingPublicReachability`, `AtBothCapacitiesValidationAndTimeFailurePrecedeRevisionFailure`, `DisposalIsIdempotentAndHistoriesRemainReadable`, `PublicSurfaceIsBoundedAndValueTypesAreReadonly` |

Research-only raw/carry/startup/admission/gate/menu/delay/due rows are **outside**
this runtime; source facts are not copied into a source clock. Jump/Restore/
generation-overflow/generation-advance (huge generation) and all consumer rows are
also **outside**, not fake production PASS or failed mandatory component acceptance.
The [96-case worksheet](https://github.com/Simarglok/arcanum-steamwoven/blob/e68cd81c8eb722f4c5afce6259f96141953a5089/tools/research/game_clock_policy_cases.json) and its
[self-test](https://github.com/Simarglok/arcanum-steamwoven/blob/e68cd81c8eb722f4c5afce6259f96141953a5089/tools/research/game_clock_policy_probe.py) still establish only
**table conformance** and include these unimplemented proposals.
Both left `tools/` with ARC-DEV-6166 and are in git at commit `e68cd81c8`
([removed probes](../research/method.md#removed-probes)); the self-test is `python3 -B "$PROBES/game_clock_policy_probe.py" --self-test`.

Run from root using the [pinned toolchain](../workflow/toolchain.md):

```sh
"$DOTNET" restore Arcanum.Steamwoven.sln --locked-mode
"$DOTNET" build Arcanum.Steamwoven.sln --no-restore
"$DOTNET" test tests/Arcanum.Simulation.Tests/Arcanum.Simulation.Tests.csproj --no-build \
  --filter "FullyQualifiedName~Arcanum.Simulation.Tests.Clock"
"$DOTNET" test Arcanum.Steamwoven.sln --no-build --filter "TestCategory!=RealData"
python3 -B tools/research/dat_probe.py --self-test
```

Mandatory local checks and exact-head independent review remain required.
Local-only / **CI_NOT_REQUIRED** does not waive GitHub-required delivery gates.
All component checks are headless; GUI/export/device/original-executable observation
is not required here. Run-bound logs/TRX/full acceptance-findings ledger remain
private and untracked, outside sealed bundles. The ledger records every requirement,
production seam, independent oracle, command/head/workspace/run/time/result,
finding disposition and downstream obligation; no worksheet or stale log replaces it.

## Original clock evidence carried from the RES-020 policy

Carried from the retired ARC-RES-020 policy; its P1 (now this runtime), P2/P3
shapes (JumpTo, Restore, the pure hour consumer: unimplemented, see below) and
its evidence-class prose were dropped. The full source reading of the original
clock (pairs, add, calendar, start, ping admission, pause, jumps, event lists) is
in [original time loop](../architecture/original-time-loop.md) TL14-TL26 and
[the event queue](../research/game-event-queue.md); only what those rows do not
state is kept here. **Source** is a reading of the functions under
[Executable functions](#executable-functions) (F0 unless the ledger lists them);
a checked integer does not resolve an Unknown.

- **Wire and calendar.** The wire is two uint32 words (`DayWord`,
  `MillisecondWord`) over a 64-bit representation, not one millisecond count: keep
  both words with source identity; raw equality differs from normalized equality.
  The [ordinary date getters][calendar] use day % 30 + 1, day / 30 % 12 + 1 and
  StartYear + day / 360, but the **current** day/month getters exchange the first
  two formulas (at day 29 ordinary day/month is 30/1, current is 1/30): do not
  call them an ordinary calendar. Source addition carries only for a sum
  > 86,400,000: `(0,86399999)+1=(0,86400000)`, `+2=(1,1)`; the normalized clock
  gives `(1,0)` and `(1,1)`. Source unsigned wrap and underflow are not simulated
  by the worksheet; the subtraction underflow branch is an original bug (ledger
  row Clock subtraction), not a compatibility rule.
- **Startup branches** ([startup][startup], non-editor, F0; the installed file
  gives 1885/15, see TL15). The outcome depends on the lifecycle, not on one
  fallback: resource absent: setters get 1885 and 15; resource present with key 4
  or 5: the setter gets the `atoi` result; key absent: that setter is skipped and
  the retained parameter stays ([static values][static-start] 1885 and
  36,000,000 ms); a negative year/hour is skipped (no strict parse validation);
  hour 0 makes the start parameter 0 and the constructor gives clock word 1 ms; a
  non-negative hour above 23 has no upper bound in the setter (signed
  multiplication risk is Unknown). So missing-key is not always 1885/10, and
  malformed `atoi`, signed conversions, overflow and the reference epoch are not
  compatibility rules. The selected module (355,938,305 bytes, SHA-256
  `8bddf7ae4b8f0606efd64f9137f904cfa4787d80ef85fa04d06a3def9dadc76f`) has startup
  entry ordinal 14921 (stored 281 / decoded 439 bytes, SHA-256
  `e098286005ba4c4a16701cd6cbcf74eca2bc8937d9f45c7d9ef6331000c7d670`): year 1885,
  hour 15; not a precedence rule for every module.
- **Admission worksheet** (`source-observation-v1`, non-network, TL14): host delta
  4 admits nothing and keeps the reference (0 -> 4 stays 0); 5 gives real/game/
  animation 5/40/40; 6 gives 6/48/48; 249 gives 249/1992/1992; 250 and 251 both give
  250/2000/2000 with the reference moved to the raw timestamp (0 -> 5 -> 256);
  open gate with a turn-based round gives 5/0/40; closed gate gives 5/0/0. Counter
  0 opens the gate, 1..30 close it (saturating at both ends; nested 0->1->2->1->0).
  [Menu open][menu-open] increments only for non-OPTIONS and [menu close][menu-close]
  decrements if positive, so OPTIONS-open at 1 leaves 1 and its close can take
  1 -> 0; these call sites do not prove every UI lifecycle is balanced.
  [Due processing][admission] follows admission and sits outside game advancement:
  at frozen game time 21,600,000 a deadline of 21,600,000 is due on an admitted
  ping and 21,600,001 stays future; a rejected ping (< 5 ms) returns before queue
  processing; a frozen clock does not suppress callbacks elsewhere. The
  [delay API][delay-api] and [time-kind base][delay-base] make the base relative;
  [event kinds][event-kinds] put ambient lighting on game time and animation on
  animation time.
- **Time domains** (no unit may be inferred from another): source real = admitted
  ping milliseconds; source game = conditional 8x admitted delta; source
  animation = conditional 8x delta, also in a turn-based round with an open gate;
  host elapsed = a timestamp difference submitted to admission, not an authority;
  admitted game duration = explicit non-negative game milliseconds from a caller;
  Movement `SimulationTime`/`StepDuration` = the exact rational domain of the
  [movement runtime](grid-movement-runtime.md#finite-exact-numeric-domain), with no
  accepted conversion to game hours; display interpolation = renderer-owned,
  never an advance. Legacy and HD share one world clock; frames, widgets and
  scenes create no other authority.

**Worksheet ids outside the production tests** (the 96-case worksheet names every
fixture id here or in the test mapping above; the self-test checks that):

| Fixture ids | Oracle boundary |
| --- | --- |
| boundary-dawn-at, boundary-dawn-after, boundary-dusk-at, boundary-dusk-after | 21600000/21600001 -> hour 6, day true; 64800000/64800001 -> hour 18, day false |
| boundary-midnight-at, boundary-midnight-after | 86400000/86400001 -> day 1, remainder 0/1 |
| calendar-29, calendar-30, calendar-359, calendar-360, calendar-361 | ordinary (30,1,1885), (1,2,1885), (30,12,1885), (1,1,1886), (2,1,1886); source current pairs separately |
| raw-equality, raw-overday, carry-equal, carry-after | raw words preserved; strict equality versus normalized next day |
| start-missing-file, start-missing-key, start-static, start-zero, start-negative, start-upper | the startup branches above |
| admit-4, admit-5, admit-6, admit-249, admit-250, admit-251, admit-tb, admit-closed, admit-closed-tb, admit-reference | the admission rows above, with reference preservation and the clamp |
| gate-nested, gate-lower, gate-upper, gate-options, gate-menu | counter 0 -> 1 -> 2 -> 1 -> 0, saturation at 0 and 30, OPTIONS asymmetry |
| delay-zero, cadence-repeat, due-equal, due-future | delay 0 -> 1 ms versus duration 0; relative deadline; frozen due predicate |
| jump-forward, jump-backward, jump-paused, jump-equal, jump-negative | proposed P2 JumpTo (not implemented) |
| restore-same, restore-different, restore-profile, restore-schema, restore-invalid, restore-import-counters, restore-max-revision | proposed P2 Restore (not implemented): same-profile descriptor and a new generation, counters never imported |
| consumer-initial, consumer-repeat, consumer-resume, consumer-jump, consumer-restore, consumer-version, consumer-profile, consumer-generation, consumer-revision, consumer-invalid | proposed P3 hour consumer (not implemented): full key, complete-output atomic failure |

Fixture output layouts: normalized `[dayIndex, msOfDay, hour, minute, second, day,
month, year, isDay]`; calendar `[ordinaryDay, ordinaryMonth, year, currentDay,
currentMonth]`; raw `[retainedDay, retainedMs, normalizedDay, normalizedMs]`; carry
`[rawDay, rawMs]`; startup `[retainedYear, startParameterMs, constructedClockMs]`;
admission `[realDelta, gameDelta, animationDelta, newHostReference]`; gate is the
counter after each call; delay `[constructedDelay, deadline]`; due
`[deadlineReached, eligibleOnAdmittedPing]`.

## Executable functions

The source references above name these functions of the retail 1.0.7.4
`Arcanum.exe` (F0 unless the [verification ledger](../research/original-verification-ledger.md)
lists them). The worksheet self-test reads this table.

| Reference | Function address |
| --- | --- |
| wire | data layout or declaration (no function) |
| startup | 0x4B9C30 |
| static-start | data layout or declaration (no function) |
| init | 0x45AD10, 0x45AD20, 0x45AD70, 0x45AD80, 0x45AD90 |
| calendar | 0x45A840, 0x45A870, 0x45A890, 0x45A8B0, 0x45A8D0, 0x45A8E0, 0x45A900, 0x45A920, 0x45A950, 0x45A970, 0x45A9B0, 0x45A9E0, 0x45AA10, 0x45AA50, 0x45AAA0, 0x45AAC0, 0x45AAE0, 0x45AB00, 0x45AB20, 0x45AB40 |
| day-predicate | 0x45ACF0 |
| admission | 0x45B300, 0x45B320, 0x45B340, 0x45B360, 0x45B370 |
| menu-open | 0x541180 |
| menu-close | 0x5412E0 |
| network | data layout or declaration (no function) |
| ambient-init | 0x57D240, 0x57D2C0, 0x57D2D0 |
| ambient-callback | 0x57D620, 0x57D640, 0x57D650, 0x57D660, 0x57D6C0 |
| delay-api | 0x45B800, 0x45B820, 0x45B860, 0x45B880, 0x45B8A0 |
| delay-base | 0x45BA30 |
| event-kinds | data layout or declaration (no function) |

[wire]: #executable-functions
[startup]: #executable-functions
[static-start]: #executable-functions
[init]: #executable-functions
[calendar]: #executable-functions
[day-predicate]: #executable-functions
[admission]: #executable-functions
[menu-open]: #executable-functions
[menu-close]: #executable-functions
[network]: #executable-functions
[ambient-init]: #executable-functions
[ambient-callback]: #executable-functions
[delay-api]: #executable-functions
[delay-base]: #executable-functions
[event-kinds]: #executable-functions

## Not implemented / Remaining work

No JumpTo, Restore, persistence/save parsing, generation migration, scheduler,
callbacks, P3 consumer, lighting/Legacy-HD, movement conversion/integration,
UI/input, realtime host adapter or full world/game lifecycle. Those require separate
accepted contracts and are not dispatched by this component. Full gameplay and
original-runtime parity remain NOT_VERIFIED. Independent review, authorized private
PR, post-publication acceptance, policy-authorized Reviewer or observed owner merge,
and verified head/merge-ancestry receipt are separate delivery stages; component
implementation/test evidence is not whole delivery completion.

[res020]: https://github.com/Simarglok/arcanum-steamwoven/blob/e860d16657feeb2abe9d8da69789eeb9254c6c06/docs/world/game-clock-policy.md
[res018]: https://github.com/Simarglok/arcanum-steamwoven/blob/b9a9eb8c290b086d698c0bc33bd963b7f828de13/docs/world/time-lighting-contract.md
