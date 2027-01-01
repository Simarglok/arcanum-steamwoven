#!/bin/sh
# Bounded exact-head terrain export and success-only registration.
set -eu

candidate_root=$(git rev-parse --show-toplevel)
project_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
common_dir=$(git rev-parse --path-format=absolute --git-common-dir)
main_root=$(dirname "$common_dir")
head=$(git rev-parse HEAD)
task=${ARCANUM_TERRAIN_EXPORT_TASK:-ARC-DEV-015}
case "$task" in ARC-WORLD-001|ARC-GPAD-004|ARC-RENDER-006|ARC-WORLD-003|ARC-RENDER-007|ARC-INPUT-001|ARC-WORLD-007|ARC-WORLD-009|ARC-RENDER-008|ARC-DEV-015) ;; *) printf '%s\n' 'Unsupported terrain export task.' >&2; exit 2 ;; esac
# ARC-DEV-015: a universal map-mode build runs the synthetic gates, the focused tests and the exported host check, and
# none of the gates that read the pinned Crash Site inputs (world/human/grid/area original, persistence).
pinned=1
case "$task" in ARC-DEV-015) pinned=0 ;; esac
build_root=${ARCANUM_BUILD_ROOT:-"$main_root/artifacts/world-builds/$task/$head"}
regression_task=$task
# ARC-INPUT-001 (diagnostic palette) is delivered on the whole-core AREA build and
# keeps every ARC-RENDER-007 gate; its palette matrices run in the synthetic gates.
# ARC-WORLD-007 (LMB click-to-move) likewise; its route matrix runs in the area-grid probe.
# ARC-WORLD-009 (cave and return) likewise; area_validate.py adds the cave input and its transition smoke.
# ARC-RENDER-008 (passability overlay) likewise; its matrices run in the synthetic gates and its
# original check in the native WORLD/AREA observations.
area_task=0
case "$task" in ARC-RENDER-007|ARC-INPUT-001|ARC-WORLD-007|ARC-WORLD-009|ARC-RENDER-008) area_task=1; regression_task=ARC-WORLD-003 ;; esac
# ARC-DEV-3648: ARCANUM_TERRAIN_GATES_DIR runs every gate of the universal export into that new folder and nothing else: no
# local configuration, lease, manifest or registration (the daily package build's routine check of the export).
gates_dir=${ARCANUM_TERRAIN_GATES_DIR:-}
if test -n "$gates_dir"; then
  if test "$task" != ARC-DEV-015; then printf '%s\n' 'The gates-only run is the universal ARC-DEV-015 export.' >&2; exit 2; fi
  case "$gates_dir" in /*) ;; *) printf '%s\n' 'The gates-only folder must be an absolute path.' >&2; exit 2 ;; esac
  if test -e "$gates_dir"; then printf '%s\n' 'The gates-only folder must not exist yet.' >&2; exit 2; fi
  build_root=$gates_dir
elif test "$build_root" != "$main_root/artifacts/world-builds/$task/$head"; then printf '%s\n' 'Build root must bind the closed exact-head terrain task.' >&2; exit 2; fi
if test -n "$(git status --porcelain)"; then printf '%s\n' 'Candidate must be clean and committed before exporting.' >&2; exit 2; fi
if test -z "$gates_dir" && test "${ARCANUM_EXPORT_LEASE_HELD:-}" != 1; then
  : "${ARCANUM_LOCAL_ROOT_ID:?ARCANUM_LOCAL_ROOT_ID must identify the configured ignored artifact root}"
  : "${TMPDIR:?TMPDIR must identify the effective temporary destination}"
  set --
  if test -n "${ARCANUM_OUTPUT_BYTES:-}" && test -n "${ARCANUM_FIRST_EXPORT_BYTES:-}"; then
    printf '%s\n' 'Use either ARCANUM_OUTPUT_BYTES with ARCANUM_ESTIMATE_MANIFEST or ARCANUM_FIRST_EXPORT_BYTES, not both.' >&2; exit 2
  fi
  if test -n "${ARCANUM_OUTPUT_BYTES:-}"; then
    : "${ARCANUM_ESTIMATE_MANIFEST:?a single complete measured payload manifest is required}"
    set -- --output-bytes "$ARCANUM_OUTPUT_BYTES" --estimate-manifest "$ARCANUM_ESTIMATE_MANIFEST"
  elif test -n "${ARCANUM_FIRST_EXPORT_BYTES:-}"; then
    # ARC-DEV-026: no terrain payload survives to measure; the owner states the output estimate.
    set -- --output-bytes "$ARCANUM_FIRST_EXPORT_BYTES" --first-export
  fi
  cd "$candidate_root"
  exec /usr/bin/env ARCANUM_EXPORT_LEASE_HELD=1 /usr/bin/python3 -B -m tools.local_dev.export_endpoint \
    --tool terrain --root-id "$ARCANUM_LOCAL_ROOT_ID" --task "$task" --candidate "$head" \
    --manifest "$build_root/manifest.json" --temporary-root "$TMPDIR" \
    --write-root "$candidate_root" --write-root "$HOME/.nuget/packages" \
    --write-root "$HOME/Library/Application Support/Godot" "$@" -- /bin/sh "$0"
fi
phase=${ARCANUM_EXPORT_PHASE:-}
if test -n "$gates_dir"; then phase=validate; fi
case "$phase" in
  finalize)
    exec /usr/bin/python3 -B "$project_root/tools/terrain_write_manifest.py" "$candidate_root" "$main_root" "$build_root" "$head" "$build_root/ArcanumTerrainViewer.app/Contents/MacOS/Arcanum Terrain Viewer" "$task" ;;
  validate) ;;
  *) printf '%s\n' 'Endpoint validate/finalize phase required.' >&2; exit 2 ;;
esac

DOTNET_ROOT=$(/usr/bin/python3 -B "$candidate_root/tools/local_dev/sdk.py") || exit 2
SDK_VERSION=$(/usr/bin/python3 -B "$candidate_root/tools/local_dev/sdk.py" --version) || exit 2
DOTNET="$DOTNET_ROOT/dotnet"
GODOT=/Applications/Godot_mono.app/Contents/MacOS/Godot
export DOTNET_ROOT PATH="$DOTNET_ROOT:/usr/bin:/bin:/usr/sbin:/sbin" __GODOT_SHELL_ENV_SET=1
if test ! -x "$DOTNET" || test ! -x "$GODOT"; then printf '%s\n' "Canonical SDK $SDK_VERSION or Godot 4.7.2 mono is unavailable." >&2; exit 2; fi
mkdir -p "$build_root/evidence"
cleanup_candidate() {
  # The runtime-specific export adds a RID entry to the lock files of every project the viewer references; the candidate
  # was clean before the export, so they are all restored (ARC-DEV-3581: a list of names missed newer projects).
  git -C "$candidate_root" restore -- 'src/*/packages.lock.json' 'tools/terrain-viewer/*/packages.lock.json'
  # Godot .uid files are tracked; the export must leave them unchanged. ARC-DEV-015: Godot also writes a .uid beside
  # every script whose .uid is not tracked yet. The candidate was clean before the export, so every untracked .uid there
  # is such a generated file; git removes those (untracked only, never a tracked file) so the finalize phase finds the
  # candidate clean.
  git -C "$candidate_root" clean -f -q -- 'tools/terrain-viewer/Godot/*.uid'
  # The fonts and the kit copied for the export (untracked too).
  git -C "$candidate_root" clean -f -d -q -- tools/terrain-viewer/Godot/hd-text
  git -C "$candidate_root" clean -f -d -q -- tools/terrain-viewer/Godot/pad-kit
}
trap cleanup_candidate EXIT HUP INT TERM
# Each step's whole output goes to its evidence log; the synthetic and persistence WORLD validations also keep the raw
# Godot output beside it as NAME.godot.log (ARC-DEV-043), so a timed-out child shows the stage it waited in.
# ARC-DEV-041: the export's own output (the launch queue's run log) names each step as it starts and, when one fails,
# its exit code, evidence log and last 20 lines (and the raw log's, when there is one), then stops.
run_log() {
  name=$1; shift
  printf 'validate-macos: step %s\n' "$name"
  step_exit=0
  if test "$task" = ARC-WORLD-003 || test "$area_task" = 1; then
    (cd "$candidate_root" && /usr/bin/python3 -B -m tools.local_dev.grid_export_gates \
      --evidence "$build_root/evidence" --head "$head" --task "$task" --log "$name" -- "$@") || step_exit=$?
  else
    "$@" >"$build_root/evidence/$name" 2>&1 || step_exit=$?
  fi
  if test "$step_exit" -ne 0; then
    printf 'validate-macos: step %s FAILED exit=%s log=%s\n' "$name" "$step_exit" "$build_root/evidence/$name"
    /usr/bin/tail -n 20 "$build_root/evidence/$name" 2>/dev/null || true
    raw="$build_root/evidence/${name%.log}.godot.log"
    if test -f "$raw"; then
      printf 'validate-macos: step %s raw Godot output %s (last 20 lines)\n' "$name" "$raw"
      /usr/bin/tail -n 20 "$raw" 2>/dev/null || true
    fi
    exit "$step_exit"
  fi
}
# One opt-in native AREA probe per call, with owned isolated preferences.
area_probe() {
  log=$1; probe=$2; oracle_variable=$3; oracle=$4; shift 4
  preferences=$(/usr/bin/mktemp -d "$TMPDIR/area-probe.XXXXXX")
  run_log "$log" /usr/bin/env "$probe=1" "$oracle_variable=$oracle" \
    "WORLD_DIAGNOSTIC_SETTINGS_TEST_PATH=$preferences/input.json" "WORLD_DIAGNOSTIC_ZOOM_TEST_PATH=$preferences/zoom.json" \
    "$@" -- --self-test
}
# ARC-DEV-3648: the synthetic self-test of the whole viewer once grew past the validator's default of 60 s, so the four
# synthetic gates get the validator's largest limit (graphical: under 30 s since ARC-DEV-3803).
synthetic_seconds=180
run_log locked-restore.log "$DOTNET" restore "$project_root/Arcanum.TerrainViewer.Tools.sln" --locked-mode
run_log locked-build.log "$DOTNET" build "$project_root/Arcanum.TerrainViewer.Tools.sln" --no-restore
# ARC-DEV-3581: the opt-in real-data tests fail without DAT_ROOT and are no export gate (the pinned gates below read
# the configured inputs themselves).
run_log tests.log "$DOTNET" test "$candidate_root/tests/Arcanum.TerrainViewer.Tests/Arcanum.TerrainViewer.Tests.csproj" --no-build \
    --filter 'TestCategory!=RealData'
run_log source-headless.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --kind synthetic --timeout "$synthetic_seconds" --headless \
    --raw-log "$build_root/evidence/source-headless.godot.log"
run_log source-graphical.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --kind synthetic --timeout "$synthetic_seconds" \
    --raw-log "$build_root/evidence/source-graphical.godot.log"
if test "$pinned" = 1; then
  run_log source-world-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root"
  run_log source-world-persistence.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --kind persistence \
    --raw-log "$build_root/evidence/source-world-persistence.godot.log"
fi
if test "$task" = ARC-RENDER-006 || test "$task" = ARC-WORLD-003 || test "$area_task" = 1; then
  run_log source-human-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --task "$regression_task" --kind human --timeout 180
  run_log human-metadata.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --task "$regression_task" --kind human-metadata --timeout 180
fi
if test "$task" = ARC-WORLD-003 || test "$area_task" = 1; then
  run_log source-grid-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --task "$regression_task" --kind grid-original --timeout 180
fi
if test "$area_task" = 1; then
  run_log source-area-original.log /usr/bin/python3 -B "$project_root/tools/area_validate.py" --candidate-root "$candidate_root" --task "$task"
  # Independent frozen oracles are generated before any native readback.
  oracles=$(/usr/bin/mktemp -d "$TMPDIR/area-oracles.XXXXXX")
  /usr/bin/python3 -B "$project_root/tools/area_motion_oracle.py" --output "$oracles/motion.json" >/dev/null
  /usr/bin/python3 -B "$project_root/tools/area_owner_seam_oracle.py" --output "$oracles/seams.json" >/dev/null
  /usr/bin/python3 -B "$project_root/tools/area_nearest_oracle.py" --output "$oracles/nearest.json" >/dev/null
  area_probe source-area-grid.log ARC_AREA_GRID_PROBE ARC_AREA_MOTION_ORACLE "$oracles/motion.json" "$GODOT" --path "$project_root"
  area_probe source-area-seams.log ARC_AREA_OWNER_SEAM_PROBE ARC_AREA_SEAM_ORACLE "$oracles/seams.json" "$GODOT" --path "$project_root"
  area_probe source-area-nearest.log ARC_AREA_NEAREST_PROBE ARC_AREA_NEAREST_ORACLE "$oracles/nearest.json" "$GODOT" --path "$project_root"
fi
# Release export (ARC-RENDER-009): optimized assemblies halve the original-data load; every gate below runs on it.
# ARC-DEV-6587: the package's fonts, copied by the same code, so the exported self-test sees what a player's build has.
/usr/bin/python3 -B "$candidate_root/tools/local_dev/text_fonts.py" "$candidate_root" tools/terrain-viewer/Godot
run_log export.log "$GODOT" --verbose --headless --path "$project_root" --export-release 'macOS' "$build_root/ArcanumTerrainViewer.app"
/usr/bin/grep -F "$DOTNET" "$build_root/evidence/export.log" >/dev/null
/usr/bin/grep -F "$SDK_VERSION" "$build_root/evidence/export.log" >/dev/null
app="$build_root/ArcanumTerrainViewer.app/Contents/MacOS/Arcanum Terrain Viewer"
test -x "$app"
run_log exported-headless.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app" --kind synthetic --timeout "$synthetic_seconds" --headless \
    --raw-log "$build_root/evidence/exported-headless.godot.log"
run_log exported-graphical.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app" --kind synthetic --timeout "$synthetic_seconds" \
    --raw-log "$build_root/evidence/exported-graphical.godot.log"
if test "$pinned" = 1; then
  run_log exported-world-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app"
  run_log exported-world-persistence.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app" --kind persistence \
    --raw-log "$build_root/evidence/exported-world-persistence.godot.log"
fi
run_log hostfxr.log /usr/bin/python3 -B "$project_root/tools/hostfxr_validate.py" "$build_root/ArcanumTerrainViewer.app"
if test "$task" = ARC-RENDER-006 || test "$task" = ARC-WORLD-003 || test "$area_task" = 1; then
  run_log exported-human-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app" --task "$regression_task" --kind human --timeout 180
fi
if test "$task" = ARC-WORLD-003 || test "$area_task" = 1; then
  run_log exported-grid-original.log /usr/bin/python3 -B "$project_root/tools/world_validate.py" --candidate-root "$candidate_root" --app "$app" --task "$regression_task" --kind grid-original --timeout 180
fi
if test "$area_task" = 1; then
  run_log exported-area-original.log /usr/bin/python3 -B "$project_root/tools/area_validate.py" --candidate-root "$candidate_root" --app "$app" --task "$task"
  area_probe exported-area-grid.log ARC_AREA_GRID_PROBE ARC_AREA_MOTION_ORACLE "$oracles/motion.json" "$app"
  area_probe exported-area-seams.log ARC_AREA_OWNER_SEAM_PROBE ARC_AREA_SEAM_ORACLE "$oracles/seams.json" "$app"
  area_probe exported-area-nearest.log ARC_AREA_NEAREST_PROBE ARC_AREA_NEAREST_ORACLE "$oracles/nearest.json" "$app"
fi
run_log codesign.log /usr/bin/codesign --verify --deep --strict --verbose=2 "$build_root/ArcanumTerrainViewer.app"
cleanup_candidate
if test -n "$gates_dir"; then
  # What the finalize phase of a real export requires (ARC-DEV-3581: lock files left changed failed only there).
  left=$(git -C "$candidate_root" status --porcelain)
  if test -n "$left"; then
    printf 'validate-macos: step clean-tree FAILED exit=1: the export left the checkout changed\n%s\n' "$left"
    exit 1
  fi
  printf '%s\n' "validate-macos: step done: every export gate passed on $head (gates only, nothing registered)."
  exit 0
fi
printf '%s\n' "Validated $head; observation and manifest finalization pending."
