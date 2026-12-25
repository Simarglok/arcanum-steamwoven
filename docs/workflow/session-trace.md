# Comparing how the tested sessions of two commits end (ARC-DEV-5901)

A change that must not change behaviour, and that is more than a [move of code](il-compare.md), shows with one command that
every session of the tests still ends the same:

```sh
./arcanum session-trace                          # HEAD with its merge base with origin/main
./arcanum session-trace --base REF --head REF    # two commits; the same one twice checks that equal runs give equal traces
```

It prints `session-trace PASS` with the counts, or `session-trace FAIL` with every test whose sessions or result
differ and the first different outcome of each side. Exit code 0 is no difference, 1 is a difference, anything else means that
nothing was compared (a build or a test process did not finish), which is not a pass.

- **What is run.** Both commits come from git (uncommitted changes are not compared and the command says so). The Session,
  World and Presentation tests without original data run for the base and then for the head, in one `dotnet` run of the
  [launch queue](toolchain.md#launch-queue-arc-dev-033). Both commits must have the recorder, so none is older than
  this page.
- **What is written.** One line per session: its test, whether it was created or restored, its final revision, the number
  of its random draws and the SHA-256 of its snapshot in the text of a save file. A session is written when it is disposed,
  or at the end of the run when its test never disposes it. The count of written sessions must equal the count of opened
  ones, or nothing is compared.
- **What is left out of the hash.** The identities of the world and the module, which many tests make up anew in every run.
- **What stops the comparison** (nothing is compared): a project without a session or without test results, a session whose
  test is not among the results of its side, a test run that did not complete, and
  a session whose snapshot cannot be taken or encoded, apart from the test named below.
- **Results of the tests** are compared too, by test method: one that passed on one side and failed, was skipped or did not run
  on the other is a difference, so sessions that were never opened are not taken for equal ones. A test that fails on
  both sides alike is a note with its name: whether tests pass is the root checks' question.
- **Tests added and removed.** A test method that only the head has is a note, one that only the base has is a difference.
  A renamed test is both. A new case of an old test method is a difference.

On 2026-12-26 a run held 14,707 sessions (10,484 Session, 4,008 World, 215 Presentation), and two runs of one commit gave
the same lines. Three faults planted one at a time were each seen: one more hit point for every critter in 56 tests, one more
draw before the gambling roll in 37, a body's decay event that is never queued in 234.

## The recorder

`GameSessionOwner` tells `GameSessionTrace.Recorder` about a session at the end of `Create` and `Restore` and at the start
of the first `Dispose`. The property is null in the game and in a normal test run, so a session costs three checks for null
in its life at most and nothing per change (0.35 ns each, of about 8,000 ns for a `Create` and a `Dispose`, Release build). The tests set it when the environment variable `ARCANUM_SESSION_TRACE` names a
folder: `tests/Shared/SessionTraceRecorder.cs` then writes one file per test process into it.

## Sessions that are not compared

| Test | Why |
| --- | --- |
| `AreaLedMapNpcBodiesTests.A_forgotten_set_holds_no_session` | it checks that nothing holds its session, so the recorder does not either, and writes `collected` in place of the outcome |

A test whose sessions differ between two runs of one commit is made repeatable, or gets a row here and is left out by name in `session_trace.py`;
the rows stay under 2 % of the sessions.

## What it cannot see

- **What no test does**, and tests that need the original data.
- **The way to the end.** Two changes that cancel out, and results, events and messages the session gave to its caller and
  did not keep: the tests assert those.
- **What a save does not hold**: the session's rules and difficulty, caches, and the hosts of `Arcanum.World`.
- **Refused sessions.** A `Create` or `Restore` that fails makes no session.
