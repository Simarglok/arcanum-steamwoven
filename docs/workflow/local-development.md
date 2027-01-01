# Local diagnostic launch and build retention

`tools/arcanum-local` is a Python-standard-library command for choosing only explicitly configured local diagnostic inputs and ignored artifact roots. It is not a game launcher, exporter, discovery scanner or acceptance authority; it removes build payloads only through `builds apply` and `builds clean --apply` (ARC-DEV-028), which remove nothing protected. **Never delete `artifacts/` or a build in it by hand**: see [which builds may be deleted](build-retention.md).

## Project launcher

`./arcanum` in the repository root is a thin wrapper over `tools/arcanum-local`;
every identity, artifact-authority and ordinary-launch check stays there.

    ./arcanum setup [--game-root /Applications/Arcanum]   # find the game's inputs, record their identities, register artifacts/world-builds as root "world"
    ./arcanum area [--hero NAME | --no-main-menu] [--sector X,Y] [--debug-mode] [--dry-run]  # the main menu first (ARC-UI-012), then the main world map at the Crash Site in map mode (= map Arcanum1-024-fixed), any installation, a build exported after ARC-RENDER-024 (ARC-RENDER-028)
    ./arcanum world [--dry-run]                           # world-diagnostic from the current ARC-WORLD-003 build
    ./arcanum map NAME [--hero NAME | --main-menu] [--sector X,Y] [--debug-mode] [--dry-run]  # one map (a maps/ folder name) in map mode, from the ARC-DEV-015 build; any installation; the main world map (Arcanum1-024-fixed) opens as a window that moves with the actor, at --sector or the new-game start (a build exported after ARC-RENDER-024)
    ./arcanum oracle [--function ADDR|--all] [--exe PATH] # function oracle on the installed Arcanum.exe, then the OriginalExe tests (ARC-DEV-007)
    ./arcanum status                                      # which modes have every input configured
    ./arcanum tidy [--apply] [--strict] [--task TASK] [--scratch] [--temp] [--kit-copies] [--trash]  # --trash: files 14 days in local/trash/ (ARC-DEV-6950); --temp: our stale folders in $TMPDIR (ARC-DEV-6400); --kit-copies: old copies of the shared kit (ARC-DEV-6405); --task TASK: remove local/steamwoven-ui/work/TASK of a finished task; --scratch: orphan Claude scratch folders (ARC-DEV-5128); this worktree's regenerable git-ignored caches (dry run); --apply removes only those, other ignored paths print as 'blocks Orca cleanup' (--strict: exit 1); refuses in the main checkout (ARC-DEV-4427, 4541)
    ./arcanum pad-prototype [--check]                     # the page for the gamepad's look and handling: brings the game's pictures from the image archive into the ignored local/pad-prototype/, prints the page's path; --check: its checks in headless Chrome (ARC-DEV-7081, ../ui/console-interface/pad-prototype.md)
    ./arcanum local-audit [--outside]                     # --outside: only the places outside the checkout, monthly (ARC-DEV-4435); read-only inventory of the main checkout's local/ and the project data outside it: size, 30-day growth, last write, class (ARC-DEV-4430, local-data.md)
    ./arcanum local-audit --real                          # the same inventory with what deleting each folder would free (APFS clones), free space, snapshots, git (ARC-DEV-6953)
    ./arcanum local-audit --weekly [--dry-run]            # the weekly report of the working data, run by ./arcanum daily; saves its numbers in local/data-report/, removes nothing (ARC-DEV-6953)
    ./arcanum local-sweep [--apply]                       # what the retention rules R4, R5, R6, R8 let go from the main checkout's local/ (dry run); --apply moves it into local/trash/ with a manifest row, deletes nothing (ARC-DEV-4431, local-data.md)
    ./arcanum clean [--apply] [--json] [--finalize-failed ID]  # which builds are protected and which disposable (dry run); --apply removes only disposable payloads (ARC-DEV-028)
    ./arcanum run --kind KIND [--timeout MIN] [--label TEXT] [--expect REGEX] [--start-within SEC] [--verbose] -- COMMAND  # run COMMAND through the launch queue (ARC-DEV-033), quiet unless --verbose (ARC-DEV-037), start checked (ARC-DEV-059)
    ./arcanum queue [--history N]                         # the launch queue: runs holding a place and the waiters in order
    ./arcanum merge-turn [take|return]                    # the merge turn of all checkouts: the holder and the line; take blocks until it is this checkout's turn (ARC-DEV-5841, tasks.md#merge-turn)
    ./arcanum follow-main [on|off]                        # the workspaces that move to origin/main by themselves after every merge-turn return: mark this one, or list them (ARC-DEV-5937, orca.md#a-workspace-that-follows-main)
    ./arcanum il-compare [--base REF] [--head REF] [--move-map FILE]  # proves that a change only moves code: builds two commits and compares every method body (ARC-DEV-5899, il-compare.md)
    ./arcanum port-report [NAME ...] [--ref REF] [--plan FILE]  # how many members of the old class a planned cut uses, or an existing class is given to reach back with (ARC-DEV-5900, port-report.md)
    ./arcanum session-trace [--base REF] [--head REF]     # runs the Session, World and Presentation tests of two commits and names the tests whose sessions ended differently (ARC-DEV-5901, session-trace.md)
    ./arcanum smoke pr|full|map NAME|crash-site|self-test [--dry-run]  # the viewer's smokes from this checkout, each queued with its own settings folder and start check (ARC-DEV-061, toolchain.md#smoke-runner-arc-dev-061)
    ./arcanum smoke data-checks         # the generated quest and dialog checks, the headless quest scenarios and the tests of the ARC_AREA_* inputs on the installed game (ARC-DEV-5365, completability-checks.md#the-regular-run-arc-dev-5365)
    ./arcanum package mac|win|linux [--ref COMMIT] [--no-smoke] # the packaged alpha for a player from a fresh origin/main into artifacts/packages/macos|windows|linux (ARC-DEV-047/048, docs/workflow/packaging.md)
    ./arcanum release [--dry-run]                         # publish both installed packages as a GitHub prerelease (ARC-DEV-6398, docs/workflow/packaging.md#publishing-on-github-arc-dev-6398)
    ./arcanum hd-archive --publish | --status | --build | --out FILE  # the installed HD as one archive for other devices (ARC-DEV-6660, docs/workflow/hd-pack.md#the-hd-archive-in-the-cloud-folders-arc-dev-6660)
    ./arcanum package mac --profiling                     # the local profiling package for Instruments and the Godot remote debugger (ARC-DEV-3379, never distributed)

`area`, `world` and `map` select the build named by that task's `current.json` pointer
(never timestamps or directory order) and launch it; `area` and `map` launch only the universal ARC-DEV-015 build and,
when none is registered, say to export it. Since ARC-RENDER-028 `area` is map mode on the main world map (`Arcanum1-024-fixed`) opened as a window
around its map-list start, the Crash Site, on any installation: the pinned Crash Site exterior profile is no launcher mode any
more (the viewer keeps it as a regression smoke, started by its own arguments; `tools/arcanum-local launch terrain --mode
area` without `--area-map` still reaches it). A real run leaves the terrain launch selection on that build, a
`--dry-run` restores the previous selection.
A real `area`, `world` or `map` launch takes the [launch queue](toolchain.md#launch-queue-arc-dev-033)'s Godot slot
first in line and keeps it until the viewer window closes (the command waits in the terminal until then; Ctrl-C
gives the place up and leaves the viewer open), so it does not open over a thread's smoke; `--no-queue` starts at once.
Role paths follow the installed game layout used by the area research
(`docs/research/area-passability-closure.md`): `areaMobile` is the Crash Site map's
normal-game mobile file `modules/Arcanum/maps/qrmvs-420-1zjcnpgn` (the game's
obfuscated mobile-file name), `prototypes` is `data/proto`, `gameRoot` is the game
folder itself (map mode reads its module content stack).
`map` ([map mode](../rendering/area-map-mode.md), ARC-RENDER-017) passes
`launch.map_arguments` (module, `arcanum2.dat`, `arcanum1.dat`, `--game-root` and
`--area-map NAME`, no prototype folder or Crash Site inputs) through
`tools/arcanum-local launch terrain --mode area --area-map NAME`, which
accepts it for an ARC-DEV-015 (universal) or ARC-RENDER-008 build (`./arcanum map` launches only the universal one). A build
exported before map mode refuses the arguments.
Since ARC-DEV-154 the viewer's mode is named `area`: the viewer and `tools/arcanum-local launch terrain --mode` still accept the
old name `crash-site-area` as a permanent alias, but the launcher always sends `area`, and `./arcanum area|map` refuses a build
exported before it (`AREA_MODE_COMMIT` in `arcanum`) with the way out: re-export a fresh build. An existing configuration lacks `gameRoot` until `./arcanum setup` runs
again.

**Any installation (ARC-DEV-015).** Map mode needs only the game folder: `setup` writes every role it finds and
requires only map mode's roles (`UNIVERSAL_ROLES`: the module, `arcanum1.dat`, `arcanum2.dat` and the game folder). It
records an installation manifest in the configuration (`installation`, schema `arcanum-installation-v1`: each role's
relative path, size and SHA-256, and whether it equals the pinned identity in `GAME_ROLES`; `pinnedVerified` lists the
roles that do). The pinned identities stay the pinned Crash Site profiles': `world`, the pinned `area` profile
(since ARC-RENDER-028 reached only through `tools/arcanum-local launch terrain --mode area` without `--area-map`;
`./arcanum area` is map mode) and the older diagnostic modes are the regression of those profiles and refuse to launch when a
role they read differs from its pin
(`launch.pinned_roles`); `./arcanum status` names such roles. A configuration written before the record, or by
`configure inputs`, has no record and keeps its earlier meaning. The universal build (export task ARC-DEV-015, below)
is exported without the pinned Crash Site gates and launches map mode only. `--hero NAME` (ARC-WORLD-027, [starting hero](../rendering/terrain-viewer.md#starting-hero-arc-world-027)) starts
`area` or `map` as one of the twelve pre-made heroes (`PREMADE_HEROES` in `tools/local_dev/launch.py`: `halfling-male`,
`gnome-male`, `half-elf-male`, `half-ogre-male`, `elf-male`, `human-male`, `half-orc-male`, `dwarf-male`, `human-female`,
`elf-female`, `half-orc-female`, `half-elf-female`; `./arcanum status` lists them); without it the viewer keeps the
diagnostic PC profile. It needs no new input role (the viewer reads the hero from the module archive's game folder) and
is passed as `tools/arcanum-local launch terrain --mode area --hero NAME`, which accepts it for an
ARC-RENDER-008 build or, with map mode, an ARC-DEV-015 build (`./arcanum` launches only the latter): a build exported
before ARC-WORLD-027 refuses the
argument, so `--hero` needs a new export. `--main-menu` (ARC-UI-011, [main menu](../rendering/terrain-viewer.md#main-menu-arc-ui-011))
opens the original's main menu over the scene first (a new game as a pre-made hero picked in the menu, the last save,
the load window, exit); it is refused with `--hero`, reaches the viewer as `--main-menu true` through
`tools/arcanum-local launch terrain ... --main-menu`, and needs a build exported after ARC-UI-011 (an older build
refuses the argument). `--debug-mode` (ARC-DEV-050, `area` and `map`; [debug mode](../rendering/area-map-mode.md#debug-mode-arc-dev-050))
turns the viewer's debug mode on: the world map (W) lists every area and teleports there, from any map; it reaches the
viewer as the lone `--debug-mode` through `tools/arcanum-local launch terrain ... --debug-mode` (map mode only). ARC-UI-012 ([scene flow](../rendering/terrain-viewer.md#scene-flow-arc-ui-012)): `./arcanum area`
opens the main menu by default, as the game starts with it; `--no-main-menu` starts playing at once with the diagnostic
PC profile, and `--hero` starts as that hero without the menu. `map NAME` opens the menu only with `--main-menu`. `oracle` ([function oracle](toolchain.md#function-oracle), ARC-DEV-007) runs
`tools/original-oracle/oracle.py generate` for the chosen functions (`ORACLE_FUNCTIONS` in
`tools/local_dev/launch.py`, default all) into `research-private/oracle/`, then their `OriginalExe` tests in
`tests/Arcanum.Simulation.Tests` with `ARCANUM_ORACLE_REQUIRED=1`, which write their receipts to `docs/verification/receipts`
(`ORACLE_RECEIPTS`, ARC-DEV-008); the executable is `--exe`, `$ARCANUM_EXE` or
`Arcanum.exe` in the configured game folder (`ORIGINAL_EXE_NAME`, SHA-256 `ORIGINAL_EXE_SHA256`). `test_launcher_sync.py`
fails when that table, the oracle's function list, the test methods or the pinned SHA-256 drift apart. **Rule:** a change that adds
or changes a viewer mode's arguments or original inputs updates `GAME_ROLES`,
`MODE_ROLES` and `ROLE_FLAGS` in `tools/local_dev/launch.py`, `./arcanum` when it
adds a mode, and this section, in the same PR. `test_launcher_sync.py` fails when
the viewer's `TerrainViewerArguments` flags and the launcher drift apart, or when a
pinned role identity disagrees with the Data layer; `test_universal_dev.py` covers the installation record, the
pinned-mode refusal and the universal build.

## Configuration and privacy

The only persistent files are owner-only (0600), atomically replaced JSON documents:

    ~/Library/Application Support/Arcanum Steamwoven/config-v1.json
    ~/Library/Application Support/Arcanum Steamwoven/build-registry-v1.json

They have schemas `arcanum-local-config-v1` and `build-registry-v1`. They hold registered artifact-root identifiers, explicit original-input roles, a safe non-path source label, preferences, selection, and acceptance lifecycle records. They never belong in Git. Test runs may set `ARCANUM_LOCAL_HOME` to an owned temporary directory.

Configuration does not scan a machine. `configure discover --game-root PATH` examines only that caller-selected directory and the known role candidates in `GAME_ROLES` (`tools/local_dev/launch.py`: module, the three resource archives, the module patch, the normal-game mobile file, the cave object file and the prototype directory), without following symlinks; a role is found when its file is regular (the prototype directory must hold `.pro` files, the game folder a `modules` folder), and its size and SHA-256 are recorded with whether they equal the pin (ARC-DEV-015). `--write-inputs` replaces the configured inputs with every role found and the installation record, and fails closed, writing nothing, only when a role map mode needs is missing. `configure inputs` sets roles explicitly instead and drops the record. The original installation is never changed and paths are not printed unless an inventory has the explicit local-only `--show-paths` option.

    tools/arcanum-local list [--json]
    tools/arcanum-local configure discover --game-root PATH [--write-inputs]
    tools/arcanum-local configure inputs --module PATH --terrain-resource PATH --actor-resource PATH --prototypes PATH [--source-id LABEL] [--area-mobile PATH --area-effects PATH --area-patch PATH] [--cave-mobile PATH]
    tools/arcanum-local configure add-artifact-root --id ID PATH
    tools/arcanum-local configure select-launch --tool terrain --candidate ROOT_ID:ARC-DEV-015:CANDIDATE

## Ordinary diagnostics launch

The supported logical mappings are ART `ARC-RENDER-001/002`, terrain `ARC-DEV-015`, `ARC-RENDER-006/007/008`, `ARC-INPUT-001`, `ARC-WORLD-001/003/007/009` and `ARC-GPAD-004`, Gamepad `ARC-GPAD-001/002/003/005`, and Display `ARC-UI-001`. The resolver supports only their observed schema-v1 pointers and immutable `arcanum-build-manifest-v2`/`arcanum-build-current-v2` bindings. Unknown/mixed schemas, a missing or stale digest, an escape from a configured root, or ambiguous current selection fails closed. Required hashes must be full lowercase SHA-256; empty/malformed hashes cannot disable verification. Only observed ART/UI legacy pointers may omit the hash entirely; a supplied hash is always validated. It never chooses by modification time.

Every registered terrain task is launched by one of the two terrain modes. ARC-DEV-3576 removed the registrations
of ARC-RENDER-003/004/005 and ARC-DEV-001, which only the deleted manual modes ran, together with the
ARC-RENDER-005 pointer schema and the `artifacts/builds` terrain export; the owner's machine held no payload of
them. A leftover folder of one is never removed: `./arcanum clean` lists it as a task the launcher does not know
when its configured root is a folder of `artifacts/` (an `artifacts/builds` that is not configured is listed as not a
configured root) and does not list it under other roots ([build retention](build-retention.md)). A plain registry
build entry of one is ignored; a launch selection, accepted or rollback record that names one blocks pruning of
terrain builds until `builds repair-registry --apply` drops it (ARC-DEV-3636, [retention](#retention-lifecycle)).

    tools/arcanum-local launch art --dry-run
    tools/arcanum-local launch gamepad --dry-run
    tools/arcanum-local launch display --dry-run
    tools/arcanum-local launch terrain --mode world-diagnostic --dry-run

Every supported task and both pointer names are inspected before selection. Only a genuinely missing node under proved safe directories is absent: dangling/existing symlinks, special nodes, non-directory parents, unreadable authority and detected substitutions fail closed. The same read-only, directory-pinned no-follow proof governs optional config/registry reads and retention protection; unsafe local state cannot fall back to defaults or stale in-memory authority. Missing safe local state still uses the documented defaults without creating files.

Launch selection is an explicit local `launchSelection` record, separate from `accepted` and `rollback`: it must name the exact configured root, task, and candidate currently bound by a supported pointer. A v2 manifest's `rootId` must equal that configured root. Launch uses a process argv, never a shell: engine arguments, literal `--`, then application arguments. Its macOS equivalent is `open APP --args [engine flags] -- [application flags]`. Ordinary launch rejects smoke/self-test/matrix/capture/automated resize/input/fullscreen flags and cannot build or export. A per-tool advisory lock and exact configured executable check reject duplication by default; `--allow-duplicate` is the sole opt-in (including when the launcher lease is held). It never kills processes or uses broad process-name matching. Launch and plan output omit executable, input, and candidate paths unless the caller passes the explicit local-only `--show-paths` option.

A terrain launch requires `--mode`: no mode is a default.

## Retention lifecycle

### Gamepad presets artifact (ARC-GPAD-005)

Use a separate owned `ARCANUM_LOCAL_HOME`, root `gpad005` pointing to ignored `artifacts/gamepad-builds`, and literal `ARCANUM_GAMEPAD_EXPORT_TASK=ARC-GPAD-005` with the existing `experiments/gamepad-lab/tools/validate-macos.sh`. The output is `ARC-GPAD-005/FULL_HEAD/GamepadLab.app` under that root. Leave default/old homes, 001/002/003 current/accepted/rollback authorities and terrain 004 unchanged; do not broaden selection to skip unsafe siblings or repackage 003. Before export, prove the canonical bridge of tools and editor, clean complete committed tree, lease and measured destination budget. A known complete configured payload may supply the estimate, not directory history or a guessed app size.

005 adds bound SDK/editor, source/exported matrix and preferences, shared-regression and policy gates to the existing Core/self-test/export/smoke/codesign requirements. Writer and registration use the same full semantic/report/source-build-runtime validator. Native baselines and actual non-headless same-scene tuple rasters are distinct from physical display/comfort observations. Source and exported restart/migration checks use isolated preference paths. A failed/partial/finalized candidate stays intact and cannot be blindly exported again; no manual `builds register-export` bypass is permitted.

After registration, set the owned home's exact launch selection `gpad005:ARC-GPAD-005:FULL_HEAD`, then ordinary `launch gamepad --dry-run` and `launch gamepad` with all test-only preference/candidate overrides removed. Record actual executable/PID/argv/one-window/runtime classification outside the sealed bundle, and revalidate complete manifest/evidence/payload digests and deep/strict codesign after runtime. Selection/registration is not independent acceptance; local acceptance overlays require the full exact-head review/authority references. Owner physical XboxBT/drift/reconnect/comfort/final-layout stays separately PENDING. [Preset instructions and full checklist](../input/gamepad-presets.md).

WORLD uses the same terrain logical tool and immutable v2 authority, with a
separate ignored configured `artifacts/world-builds` root. Do not delete legacy
current pointers or relax ambiguity checks to select it. Configure only an
owned home when task isolation is required, explicit authenticated input roles
(prototypes is a directory), then select `ROOT_ID:ARC-WORLD-001:<full-head>`.
Ordinary invocation is explicitly `launch terrain --mode world-diagnostic`;
a legacy-artifact WORLD mode
rejects. Manifest `app.ordinaryArgs` is metadata, not an implicit CLI default.
The closed `ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-001` endpoint adds focused
tests and original source/export WORLD gates to the existing seven terrain
gates. Missing/failed/unverified original input gates prevent registration.
One final-head export follows source corrections and resource proof. Later
ordinary logs and manifest/payload digest equality are recorded outside the
sealed artifact, without automated input/capture or owner-interaction kills.
See [integrated WORLD policy](../rendering/terrain-viewer.md#integrated-world-diagnostic-policy).

[Which builds may be deleted](build-retention.md) (ARC-DEV-028) states the classes for the owner; `builds clean --checkout
PATH [--apply] [--json]` (behind `./arcanum clean`) reports them and, with `--apply`, retires superseded registered builds
and prunes through `builds plan`/`apply` below.

`builds inventory` is conservative and dry-run by default. It reports only configured roots and known candidate directories. A candidate is kept for unknown ownership, current/rollback/active/open-review/unmerged lifecycle, in-use state, symlink ambiguity, or any missing proof. A candidate is eligible only when containment, supported ownership, and explicit retired/disposable state are all proved.

    tools/arcanum-local builds inventory [--show-paths]
    tools/arcanum-local builds plan --output PLAN.json
    tools/arcanum-local builds apply --plan PLAN.json --accept-plan PLAN_ID
    tools/arcanum-local builds export-preflight --tool terrain --root-id ID --temporary-root TMP [--output-bytes BYTES --estimate-manifest MANIFEST.json | --output-bytes BYTES --first-export] [--temporary-bytes BYTES] [--write-root BUILD_OR_CACHE]
    tools/arcanum-local builds repair-registry [--apply]
    tools/arcanum-local builds clean --checkout PATH [--apply] [--json] [--finalize-failed ID]
    tools/arcanum-local builds register-export --tool terrain --candidate ID --manifest MANIFEST.json
    tools/arcanum-local builds accept --tool terrain --candidate ID --manifest MANIFEST.json --authority REF --review REF
    tools/arcanum-local builds retire --candidate ID

A plan binds config/registry generations and digests plus registered-root, candidate and payload identities, manifest hash, and both the presence and hash/absence of each current pointer. Apply takes the exclusive registry lock, freshly reloads and revalidates the configuration, registry, root, candidate, manifest, payload, pointer and plan bindings, and rejects launcher/export leases or an exact executable in use. Those leases remain held from intent write through payload removal and receipt write. It can remove only a revalidated explicitly retired registered v2 `.app` payload and writes an owner-only `prune-intent-v1.json` followed by an idempotent `payload-pruned-v1.json` receipt; crash recovery revalidates the immutable digest and every authority fact before finishing only the same plan ID. It never deletes a candidate, manifest, evidence, worktree, toolkit, original install, SDK, cache, temporary directory, or unrelated path. Inventory treats every symlink, unreadable, unsupported/mixed/unknown manifest or registry identity as `KEEP/SKIP`. Export registration requires an exactly bound v2 candidate, measured on-disk inventory, complete package, inactive executable, export lease, and all named tool-specific success gates (including deep/strict codesign) passing; it creates lifecycle `exported`, not acceptance. Acceptance requires that exact registered candidate/digest plus authority and review references, then atomically records the accepted candidate and one rollback (the first acceptance of a tool records none; a null rollback stored before ARC-DEV-3773 is read as absent: it blocks nothing and `repair-registry` neither drops nor lists it). Accepted current/rollback entries cannot be retired.

`builds repair-registry` (ARC-DEV-026) forgets records whose payload is gone: registered builds whose candidate `manifest.json` no longer exists under its configured root, the accepted, rollback and temporary-measurement entries and launch selections naming such a candidate. It also forgets (ARC-DEV-3636) an accepted, rollback or launch-selection record of a supported tool whose well-formed candidate id names a task no tool registers, whether or not its payload or root exists: such a record only blocks pruning. Those are listed in the `dropped…`/`clearedLaunchSelection` maps and, as `field:tool`, in `unregisteredTaskRecords`; registry build and measurement entries of such a task block nothing and are left. A checkout older than a task's registration sees that task as unregistered, so read the dry run from an up-to-date checkout before `--apply`. It is a dry run that prints the report (`arcanum-registry-repair-v1`) unless `--apply`, which rewrites only the registry and configuration under the registry lock. Any other entry it cannot judge is kept and listed in `unjudged`: a malformed id or one whose task does not belong to its tool, a root that is not configured or does not exist (an unmounted volume; recreate a deleted root before repairing), or a symlinked path. A v2 current pointer that names a missing manifest is listed in `danglingPointers` and an unreadable one in `unreadablePointers`; both are left in place, since removing one would delete a file (legacy v1 pointers are not judged here). It never deletes or writes a file in an artifact root.

Retention protects the union of every supported `current.json` and `current-v2.json` across configured roots/tasks, all explicit launch selections (even stale), accepted/rollback references and (ARC-DEV-028) each tool's export measurement build (registry `measurements`). Multiple valid currents protect all targets although launch rejects ambiguity. Malformed/unreadable/escaping/unsupported authority means KEEP/SKIP for the affected root/tool. Plans carry `protectionBindings` with hashes AND absence of every pointer and the selection digest. Apply rechecks under lock/leases before intent, deletion and crash recovery; old plans without this proof require replanning. Retire requires an existing registered immutable configured identity and cannot retire a protected selection. Repeated exact manual registration preserves lifecycle; digest conflicts reject.

Prune receipts/intents and export publication snapshots use the same pinned read-only regular-file proof as configuration and pointers. Only genuine absence is optional; dangling/loop/existing links, directories, special nodes, unreadable files and detected substitutions reject boundedly without being opened as streams or replaced as missing records. Apply also rechecks receipt/intent bytes or absence after lease acquisition and immediately before intent/deletion/recovery mutation. This is fail-closed detection, not a claim of an atomic filesystem-wide snapshot against arbitrary concurrent writers.

Payload proof requires canonical unique root-relative paths and exact equality with the package's complete regular-file set, including empty files, plus every byte count and digest. Equal byte totals alone are not completeness evidence. Exporter, launcher and registry locks use the same directory-pinned no-follow regular-file acquisition; symlink, dangling, special-node, hardlinked and unsafe-parent leases fail before child invocation or target mutation. An unsafe lock-only candidate is not an empty candidate and cannot be reused.

Preflight uses the largest verified accepted/current same-tool payload plus 10%; otherwise `--output-bytes` must equal ONE verified complete configured payload named by `--estimate-manifest`. Aggregate historical-directory or source-tree size is not a measurement. **First export (ARC-DEV-026).** When no payload of the tool survives under any configured root (a candidate `manifest.json`, registered or not, other than a pruned candidate whose `payload-pruned-v1.json` names a payload that is gone (ARC-DEV-028): `retention.surviving_payloads`; every configured root must exist, and a task folder that is a symlink or not a directory refuses the flag as unjudgeable), so there is nothing to measure, the owner may state the output estimate with `--output-bytes BYTES --first-export` (at least 1 GiB); the flag is refused while any measurement or payload exists, together with `--estimate-manifest`, or without the bytes. The final payload is not checked against the estimate (nor is it on the explicit-estimate path). The preflight, the manifest's `exportBudget.preflight` and the registered build record it as `outputBasis: first-export-owner-estimate`; without the flag the rule above is unchanged. Temporary budget is provenance-qualified prior sampled allocation (`qualified-history-estimate`), an explicit estimate, or conservative twice output; reserve is `max(2 GiB, one output)`. The FULL budget is checked independently on each distinct export, effective temporary, and declared build/cache filesystem (shared devices deduplicate). Canonical existing ancestor/device/inode proofs are revalidated; the configuration filesystem is never a proxy. Missing destination or trusted estimate fails before export.

The three existing Gamepad, Display and Terrain `validate-macos.sh` endpoints re-exec under `tools.local_dev.export_endpoint` with configured `ARCANUM_LOCAL_ROOT_ID` and an explicit effective `TMPDIR`. Optional `ARCANUM_OUTPUT_BYTES` plus `ARCANUM_ESTIMATE_MANIFEST` supplies the one-payload estimate when no valid accepted/current measurement exists; the terrain endpoint also takes `ARCANUM_FIRST_EXPORT_BYTES` for the first export above (`--output-bytes … --first-export`) and refuses both variables together. One candidate lease spans preflight, validation/export/runtime/codesign, frozen observation, manifest-only finalization, registration and atomic pointer replacement. Internal `ARCANUM_EXPORT_PHASE=validate|finalize` is endpoint-controlled: validate NEVER writes a manifest; finalize NEVER reruns export/tests. Finalized or ambiguous partial candidates reject intact before evidence writes/child invocation, including failed same-head retries. No automatic cleanup or rebuild of immutable artifacts is permitted.

The bounded sampler observes baseline/periodic/final destination free bytes and isolated per-export TMPDIR allocated blocks; it always stops/joins. `evidence/export-observation.json` (`arcanum-export-observation-v1`) is frozen BEFORE every writer hashes evidence and bound separately as `exportBudget.observation`. Free-space drops and output bytes are never temporary usage. Production Godot/.NET caches are not fully isolated by TMPDIR: observations therefore say `temporaryMeasurementStatus=unavailable`, `observedTemporaryBytes=null`, while preserving real sampled filesystem low water and coverage limitations. Compatibility `temporaryLowWaterBytes=0` means unavailable here, NOT a measured zero. Only successful qualified fully attributed observations with candidate/manifest/observation provenance update history; failed finalization/publication cannot advance it. Legacy v2 remains read-only compatible, and its old temporary estimate is never trusted observed history. ART remains next-export-only guidance, not rebuilt here.

## Closed human WORLD candidate

Terrain additionally supports `ARC-GPAD-004` and `ARC-RENDER-006` in the same
ignored world-builds root and v2 schema. Explicit task selection permits valid
historical currents to coexist; every supported sibling is still inspected and
unsafe/duplicate same-task/wrong-head authorities fail closed. RENDER006 ordinary
WORLD uses HumanFixed.

Use `ARCANUM_TERRAIN_EXPORT_TASK=ARC-RENDER-006` with the existing leased endpoint.
The inherited thirteen terrain/WORLD/GPAD gates plus `human-metadata`,
`source-human-original`, `exported-human-original` must all PASS. The new three
structured reports bind task/head/host/profile/original identity and actual human
graphical coverage, not only historical WORLD marker text. Keep independent
original-pixel oracle local/ignored; never ship it in a manifest or package.
No ordinary input automation is added. After selecting the immutable candidate,
`launch terrain --mode world-diagnostic --dry-run` and a real ordinary launch
are separate from smoke; require actual Idle/Walk observation and unchanged
seal/signature outside the sealed app. Registration is still not acceptance,
review, publication or owner merge.

## Diagnostic palette and passability overlay candidates (ARC-INPUT-001, ARC-RENDER-008)

ARC-INPUT-001 uses the same closed terrain endpoint and `world-builds` root with the
literal task `ARCANUM_TERRAIN_EXPORT_TASK=ARC-INPUT-001`. It keeps every ARC-RENDER-007
gate and environment input (AREA probes, human/grid regressions as ARC-WORLD-003)
and its synthetic gates additionally require the `ARC-INPUT-001 palette chord matrix`
and both `palette UI` viewport markers. Its manifest's ordinary mode is
`area` (`crash-site-area` before ARC-DEV-154); `tools/arcanum-local launch terrain --mode area` accepts
an exact ARC-RENDER-007, ARC-INPUT-001, ARC-WORLD-007, ARC-WORLD-009 or ARC-RENDER-008 v2
artifact and nothing broader. The owner's physical check ARC-INPUT-002 passed on 2026-10-17 (checklist and result in the palette contract).

## Click-to-move candidate (ARC-WORLD-007)

ARC-WORLD-007 uses the same endpoint, root and literal task mechanism
(`ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-007`) with exactly the ARC-RENDER-007 gate
set. Its route matrix runs inside the source and exported `area-grid` probes
(`ARC-WORLD-007 AREA route synthetic PASS`, a failure exits non-zero), and its
grid-original reports must carry the keyboard route like ARC-INPUT-001's.

## Cave and return candidate (ARC-WORLD-009)

ARC-WORLD-009 uses the same endpoint, root and literal task mechanism
(`ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-009`) with exactly the ARC-RENDER-007 gate
set. Its builds take one more input role, `caveMobile` (the cave's object file
`modules/Arcanum/maps/rknp rivh uhngp`, 6,698 bytes, pinned like the other roles),
which `./arcanum setup` discovers. The launcher passes `--area-cave-mobile` only when
the launched manifest's task is ARC-WORLD-009 (`launch.TASK_ROLES`); older AREA
builds reject that flag and never receive it. In the export, `area_validate.py --task
ARC-WORLD-009` adds the cave input to both area-original native smokes and requires
`ARC-WORLD-009 native-smoke transition PASS`; its area-original receipts carry
`caveTransition: PASS`, which registration requires for this task and refuses for any
other. A home configured before this role existed must run `./arcanum setup` (or
`configure discover --write-inputs`, or `configure inputs ... --cave-mobile PATH`)
again: launching the ARC-WORLD-009 build otherwise stops with the missing role named,
and before ARC-RENDER-028 `./arcanum status` listed it for the build `area` would choose (`area` is map mode now, which
reads no cave file). Setup writes nothing
unless every pinned role, the cave file included, is found with its exact identity.

## Passability overlay candidate (ARC-RENDER-008)

ARC-RENDER-008 uses the same endpoint, root and literal task mechanism
(`ARCANUM_TERRAIN_EXPORT_TASK=ARC-RENDER-008`) with exactly the ARC-RENDER-007 gate set.
Its builds contain everything above (palette, click-to-move, cave), so like ARC-WORLD-009
they take the `caveMobile` role (`launch.TASK_ROLES`) and their area-original gates require
the cave transition smoke. Its synthetic gates also require the overlay matrix/invalidation
markers, and every native WORLD/AREA observation must print the `ARC-RENDER-008 original overlay PASS`
check ([overlay](../rendering/passability-overlay.md)).

## Universal map-mode candidate (ARC-DEV-015)

ARC-DEV-015 uses the same terrain endpoint and `world-builds` root with literal
`ARCANUM_TERRAIN_EXPORT_TASK=ARC-DEV-015`. It is the build for any installation: its gates are the terrain gates
(locked build, source and exported synthetic self-tests through `world_validate.py --kind synthetic`, export,
deep/strict codesign) plus the focused viewer tests (without the opt-in `RealData` category, ARC-DEV-3581) and the exported host check (`focused-tests`, `dual-hostfxr`), and
none that reads the pinned Crash Site inputs (no world, human, grid or area original gate, no persistence gate), so
neither the export nor its registration needs the pinned installation. The pinned AREA/WORLD tasks keep their gates as
the opt-in regression of the pinned profiles. The viewer tests gate of every terrain task leaves out `RealData`. `tools/arcanum-local launch` runs an ARC-DEV-015 build in map mode only
(`--mode area --area-map NAME`, with or without `--hero`), and `./arcanum map` launches no other task's build (without
a registered one it stops and says to export it); register a newer ARC-DEV-015 build to pick up later viewer changes.

NOT READY: no ARC-DEV-015 gate opens a map in the exported build; the gates prove that the build exports, signs, runs
its synthetic self-tests and loads the hosted runtime. Map mode itself is covered by the viewer tests and its native
smoke in source runs ([map mode](../rendering/area-map-mode.md)). A launch checks the pinned identities only when the
configuration carries the installation record that `setup` writes (`pinnedVerified`); a configuration without it (older,
or `configure inputs`) launches the pinned modes as before, and a malformed record verifies nothing. The pinned-gate
validators (`world_validate.py`, `area_validate.py`) take the configured inputs as they are: only the pinned regression
exports run them, on the pinned installation.

### Routine check of the export (ARC-DEV-3648)

The [daily package build](packaging.md#daily-package-build-arc-dev-062) (`./arcanum daily`, which runs only when `main`
changed since the last package) runs every ARC-DEV-015 export gate on that commit, so a broken export is found within a
day: a failing gate fails the daily run and no package is made. The gates, a full export among them, took 274 s of run
time on 2026-12-03 (queue wait not counted). The step is the endpoint above in its gates-only form,
run in a fresh worktree of the commit:

    ./arcanum run --kind export -- /usr/bin/env ARCANUM_TERRAIN_GATES_DIR=NEW_ABSOLUTE_FOLDER TMPDIR=OWNED_TMP \
      /bin/sh tools/terrain-viewer/Godot/tools/validate-macos.sh

`ARCANUM_TERRAIN_GATES_DIR` (ARC-DEV-015 only; the folder must not exist) puts the exported app and the gate logs there
and needs no local configuration: no root, estimate, lease, manifest or registration, so `./arcanum map` keeps the build
it had and nothing piles up under `artifacts/world-builds`. After the gates it requires the checkout unchanged, as the
finalize phase of a real export does. The daily removes the folder with its temporary worktrees and keeps the gate logs
in `artifacts/packages/logs/daily/export-gates/`. The four synthetic self-test gates of the endpoint get 180 s each (the
graphical one once outgrew the validator's default of 60 s; since
[ARC-DEV-3803](toolchain.md#self-test-without-presentation-arc-dev-3803) it takes under 30 s). NOT checked by this run: the export endpoint's preflight, lease,
observation, manifest writing and registration (their synthetic tests run in `tools/local_dev/run_tests.py`).

## Bounded original grid candidate (ARC-WORLD-003)

WORLD003 uses the existing terrain endpoint, logical tool and world-builds root,
not a new exporter or alias. In an owned `ARCANUM_LOCAL_HOME`, configure all five
input roles (module, terrain resource, actor resource, prototype directory,
source label), root and exact `ROOT_ID:ARC-WORLD-003:<full-head>` selection.
Do not overwrite parent/default homes or delete historical task currents.

    ARCANUM_LOCAL_HOME=OWNED_CONFIG ARCANUM_LOCAL_ROOT_ID=WORLD_ROOT_ID \
      ARCANUM_TERRAIN_EXPORT_TASK=ARC-WORLD-003 TMPDIR=OWNED_TMP \
      tools/terrain-viewer/Godot/tools/validate-macos.sh

After successful immutable export and exact selection:

    ARCANUM_LOCAL_HOME=OWNED_CONFIG tools/arcanum-local launch terrain --mode world-diagnostic --dry-run
    ARCANUM_LOCAL_HOME=OWNED_CONFIG tools/arcanum-local launch terrain --mode world-diagnostic

The actual grid source has no free fallback: a wrong legacy
task/head, malformed or unsafe sibling authorities, and missing inputs reject
before launch. Retain all sixteen parent gates, plus source/exported
`grid-original` reports validated against literal complete traces at all three
required viewports. For WORLD003, every gate also has a timestamped actual-child
exit/digest receipt; writer and registration enforce PASS/exit0/task/head/log
binding. Registration requires both logs and receipts in the sealed evidence
inventory. Synthetic authority fixtures prove fail-closed consumer behavior,
not original graphical acceptance.

Dry-run establishes argv only. Ordinary graphical observation must separately
establish original human Idle/Walk, early return, post-entry finish and visible
blocked destination on the exact exported app with no automation flags. Keep
its PID/argv/viewport/exit/crash and post-run manifest/full payload/evidence/
signature proof outside the seal. A native-smoke PASS cannot replace this lane.
See [bounded grid policy and input mapping](../rendering/terrain-viewer.md#integrated-world-diagnostic-policy).

## Boundaries

A local generated/exported artifact is never implicitly accepted, merged, or published. Real artifact deletion requires a separately accepted fully proven plan; this candidate intentionally performs no deletion. Human review, original-data checks, graphical inspection, physical controller tests, Bluetooth reconnect/drift, all axes/settings, exhaustive stability, and original parity remain separate evidence.
