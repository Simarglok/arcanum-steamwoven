#!/bin/sh
# Candidate-bound local macOS validation for closed ARC-GPAD-003/005. No publication.
set -eu

candidate_root=$(git rev-parse --show-toplevel)
lab_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
common_dir=$(git rev-parse --path-format=absolute --git-common-dir)
main_root=$(dirname "$common_dir")
head=$(git rev-parse HEAD)
task=${ARCANUM_GAMEPAD_EXPORT_TASK:-ARC-GPAD-003}
case "$task" in
  ARC-GPAD-003) artifact_dir=builds ;;
  ARC-GPAD-005) artifact_dir=gamepad-builds ;;
  *) printf '%s\n' 'Gamepad export task must be ARC-GPAD-003 or ARC-GPAD-005.' >&2; exit 2 ;;
esac
export ARCANUM_GAMEPAD_EXPORT_TASK="$task"
build_root=${ARCANUM_BUILD_ROOT:-"$main_root/artifacts/$artifact_dir/$task/$head"}
case "$build_root" in "$main_root"/artifacts/"$artifact_dir"/"$task"/"$head") ;; *) printf '%s\n' 'ARCANUM_BUILD_ROOT must be the exact closed task/head root.' >&2; exit 2 ;; esac
if test -n "$(git status --porcelain)"; then printf '%s\n' 'Candidate must be clean and committed before validating.' >&2; exit 2; fi
if test "${ARCANUM_EXPORT_LEASE_HELD:-}" != 1; then
  : "${ARCANUM_LOCAL_ROOT_ID:?ARCANUM_LOCAL_ROOT_ID must identify the configured ignored artifact root}"
  : "${TMPDIR:?TMPDIR must identify the effective temporary destination}"
  set --
  if test -n "${ARCANUM_OUTPUT_BYTES:-}"; then
    : "${ARCANUM_ESTIMATE_MANIFEST:?a single complete measured payload manifest is required}"
    set -- --output-bytes "$ARCANUM_OUTPUT_BYTES" --estimate-manifest "$ARCANUM_ESTIMATE_MANIFEST"
  fi
  cd "$candidate_root"
  exec /usr/bin/env ARCANUM_EXPORT_LEASE_HELD=1 /usr/bin/python3 -B -m tools.local_dev.export_endpoint \
    --tool gamepad --root-id "$ARCANUM_LOCAL_ROOT_ID" --task "$task" --candidate "$head" \
    --manifest "$build_root/manifest.json" --temporary-root "$TMPDIR" \
    --write-root "$candidate_root" --write-root "$HOME/.nuget/packages" \
    --write-root "$HOME/Library/Application Support/Godot" "$@" -- /bin/sh "$0"
fi
if test "$task" = ARC-GPAD-005 && test "${ARCANUM_EXPORT_PHASE:-}" = validate; then
  exec /usr/bin/python3 -B "$lab_root/tools/validate_presets.py" "$candidate_root" "$lab_root" "$build_root" "$head"
fi
case "${ARCANUM_EXPORT_PHASE:-}" in
  finalize)
    executable=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$build_root/GamepadLab.app/Contents/Info.plist")
    exec /usr/bin/python3 -B "$lab_root/tools/write_manifest.py" "$candidate_root" "$main_root" "$build_root" "$head" "$build_root/GamepadLab.app/Contents/MacOS/$executable" ;;
  validate) ;;
  *) printf '%s\n' 'Endpoint validate/finalize phase required.' >&2; exit 2 ;;
esac

DOTNET_ROOT=$(/usr/bin/python3 -B "$candidate_root/tools/local_dev/sdk.py") || exit 2
SDK_VERSION=$(/usr/bin/python3 -B "$candidate_root/tools/local_dev/sdk.py" --version) || exit 2
DOTNET="$DOTNET_ROOT/dotnet"
GODOT=/Applications/Godot_mono.app/Contents/MacOS/Godot
export DOTNET_ROOT
export PATH="$DOTNET_ROOT:/usr/bin:/bin:/usr/sbin:/sbin"
export __GODOT_SHELL_ENV_SET=1
if test ! -x "$DOTNET" || test ! -x "$GODOT"; then printf '%s\n' "Canonical SDK $SDK_VERSION or Godot 4.7.2 mono is unavailable." >&2; exit 2; fi
mkdir -p "$build_root/evidence"
settings_test_path="$build_root/evidence/isolated-settings.json"
rm -f "$settings_test_path"
# Source self-test, exported smoke, and restart probes use this exact ignored lab
# file. The trap removes it on both success and failure, so validation neither
# reads nor replaces a local user's normal user:// preference.
trap 'rm -f "$settings_test_path"' EXIT HUP INT TERM
export GAMEPAD_LAB_SETTINGS_TEST_PATH="$settings_test_path"
run_log() { name=$1; shift; "$@" >"$build_root/evidence/$name" 2>&1; }

run_log sdk-info.log "$DOTNET" --info
run_log locked-restore.log "$DOTNET" restore "$lab_root/GamepadLab.csproj" --locked-mode
run_log locked-tests-restore.log "$DOTNET" restore "$lab_root/Tests/GamepadLab.Tests.csproj" --locked-mode
run_log release-build.log "$DOTNET" build "$lab_root/GamepadLab.csproj" -c Release --no-restore
run_log core-harness.log "$DOTNET" run --project "$lab_root/Tests/GamepadLab.Tests.csproj" -c Release --no-restore -- --all
run_log editor-import.log "$GODOT" --headless --editor --path "$lab_root" --quit
git -C "$candidate_root" restore -- experiments/gamepad-lab/packages.lock.json experiments/gamepad-lab/Core/packages.lock.json
run_log debug-build.log "$DOTNET" build "$lab_root/GamepadLab.csproj" -c Debug --no-restore
run_log godot-self-test.log "$GODOT" --headless --path "$lab_root" -- --self-test
git -C "$candidate_root" restore -- experiments/gamepad-lab/packages.lock.json experiments/gamepad-lab/Core/packages.lock.json
run_log export.log "$GODOT" --headless --path "$lab_root" --export-debug macOS "$build_root/GamepadLab.app"
git -C "$candidate_root" restore -- experiments/gamepad-lab/packages.lock.json experiments/gamepad-lab/Core/packages.lock.json
executable=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$build_root/GamepadLab.app/Contents/Info.plist")
app="$build_root/GamepadLab.app/Contents/MacOS/$executable"
test -x "$app"
run_log exported-smoke.log "$app" --headless -- --smoke "$build_root/evidence/exported-smoke.json"
run_log persistence-write.log "$app" --headless -- --persistence write "$build_root/evidence/persistence-write.json"
run_log persistence-verify-nondefault.log "$app" --headless -- --persistence verify-nondefault "$build_root/evidence/persistence-verify-nondefault.json"
run_log persistence-verify-default.log "$app" --headless -- --persistence verify-default "$build_root/evidence/persistence-verify-default.json"
# This bounded non-headless capture is automated evidence, not ordinary launch.
run_log automated-capture.log /usr/bin/python3 "$lab_root/tools/run_with_timeout.py" 30 "$app" -- --capture 1280x800 "$build_root/evidence/automated-capture.png"
test -s "$build_root/evidence/automated-capture.png"
if /usr/bin/grep -q '^ERROR:' "$build_root/evidence/automated-capture.log"; then printf '%s\n' 'Automated exported-app capture logged an engine error.' >&2; exit 1; fi
printf '%s\n' '{"schema":"arcanum-ordinary-launch-v1","outcome":"NOT_VERIFIED","reason":"bounded capture uses --capture and is not ordinary-launch evidence"}' >"$build_root/evidence/ordinary-launch-not-verified.json"
run_log plist-lint.log /usr/bin/plutil -lint "$build_root/GamepadLab.app/Contents/Info.plist"
run_log codesign.log /usr/bin/codesign --verify --deep --strict --verbose=2 "$build_root/GamepadLab.app"
# The isolated settings file is validation-only state, never durable evidence.
# Remove it before manifest inventory; the EXIT trap still covers early failures.
rm -f "$settings_test_path"
if test -e "$settings_test_path"; then printf '%s\n' 'Isolated settings cleanup failed.' >&2; exit 1; fi
git diff --check
printf '%s\n' "Validated $head; endpoint will freeze observation before manifest finalization."
