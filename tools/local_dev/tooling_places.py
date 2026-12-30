"""ARC-DEV-5856: where each module of run_tests.py runs for a merge: a job on GitHub, or the owner's Mac.

`run_tests.py --on PLACE` runs the modules of one place. It refuses to run while a module is in no place or in two, so a new test module
gets its place here, and it fails when a module skips more tests than `SKIPS` names. github_tests.py reads the same lists to know which
results a job's log must hold. Everything that Linux can run runs there; the two jobs share the image modules by their seconds.
The rule and the seconds are in docs/workflow/toolchain.md#tests-on-github-arc-dev-5855.
"""
from __future__ import annotations

from collections.abc import Iterable

TOOLING, UI, MAC = "tooling", "tooling-ui", "mac"
DAILY_MACOS = "daily-macos"  # ALSO_DAILY, by .github/workflows/daily.yml
ALL = "all"  # every place, for the time GitHub gives no answer (`smoke tooling-tests`)
GITHUB = (TOOLING, UI)  # each is also the name of its job in .github/workflows/tests.yml; both on Linux


def _in(folder: str, names: str) -> tuple[str, ...]:
    return tuple(f"tools.{folder}.test_{name}" for name in names.split())


# Module -> why not GitHub's Linux. These pass on GitHub's macOS too, but its few machines let a push wait for more than 11 minutes (2026-12-25)
# and on the Mac they add 5 s: they count for a merge from the Mac, and GitHub runs them once a day (owner decision 2026-12-25).
ALSO_DAILY = {
    "tools.local_dev.test_clean_failed": "the boot session of macOS",
    "tools.local_dev.test_focus_guard_queue": "the queue's run wrapper of macOS and its signed programs",
    "tools.local_dev.test_local_sweep": "macOS's rename that never replaces",
    "tools.local_dev.test_mac_image": "hdiutil",
    "tools.local_dev.test_main_smoke": "launchd's shell and caffeinate",
    "tools.local_dev.test_menubar": "the menu bar app",
    "tools.local_dev.test_package": "lockf",
    "tools.local_dev.test_run_tests": "lockf",
    "tools.local_dev.test_sleep_state": "macOS's clocks",
    "tools.steamwoven_ui.test_kit_install": "lockf",
}
# The Mac only: module -> why not GitHub's Linux.
MAC_ONLY = {
    "tools.local_dev.test_run_queue": "lockf and libproc; on GitHub's macOS its waits time out (5 of 6 parts, twice)",
    "tools.local_dev.test_run_log": "one test runs the export gates with the pinned Godot of /Applications",
    "tools.local_dev.test_launcher_sync": "one test reads old commits, and a checkout on GitHub has no history",
    "tools.local_dev.test_zone_origins": "it reads the diff against origin/main, and a checkout on GitHub has no history",
    **ALSO_DAILY,
}
PLACES: dict[str, tuple[str, ...]] = {
    TOOLING: (
        "tools.code_questions.test_code_questions",
        "tools.font_pilot.test_font_pilot",
        "tools.load_scenario.test_scenario",
        "tools.hd_font.test_frame_edges",
        "tools.hd_font.test_hd_font",
        "tools.hd_pack.res095.test_fit_guard",
        "tools.hd_pack.res095.test_hd_paths",
        "tools.hd_pack.res095.test_lens_ring",
        "tools.hd_pack.test_gap_census",
        "tools.hd_pack.test_hd_archive",
        "tools.hd_pack.test_hd_pack",
        "tools.hd_pack.test_pack_fonts",
        "tools.hd_pack.test_town_render",
        "tools.research.audio_resource_probe_tests",
        "tools.terrain-viewer.Godot.tools.test_hostfxr_validate",
    ) + _in("local_dev", """
    area_full_comparator area_metadata area_runner area_validation bar_windows clean_dev copy_hang_reports crash_report daily data_checks entity_lookup_census ffmpeg_build focus_guard follow_main
    foreign_kill_guard gamepad_export_gates gamepad_matrix_authority git_env github_compare github_tests godot_uids grid_authority grid_dev human_dev
    il_compare kit_copies_tidy launcher_bytecode local_audit local_dev log_watchdog memory_state merge_turn merge_turn_order move_sources notices owner_checks perf_correlate port_report qa release render007_dev sdk session_trace smoke smoke_history
    smoke_pair smoke_verify smoke_waits smoke_zones start_check structure_check temp_folders tidy universal_dev viewer_projects viewer_tests windowserver_report world_clock_sync
    world_dev world_runner world_zoom_dev
    """) + _in("steamwoven_ui", """
    bake button_kit codex_batch disc_kit fit fixtures follower_plate gauge_kit glyph_cells glyph_tone hardware_kit idle_centre idle_frames kit_check
    label_parts lamp_socket marker_kit painted_controls plank plate_rim_even ring_button_kit ring_centre ring_grain ring_retone
    round_centres schematic schematic_items schematic_made schematic_other schematic_pair schematic_surface schematic_tool sheet_backdrop sheet_tab_kit small_kit socket_arc_clean strip_seams surface_metrics surface_study
    tab_fit
    """),
    UI: _in("steamwoven_ui", """
    assemble bar_icons big_button_kit board_build bottom_strip_build brass centring_check clock_fresco column_kit count_icons cover_foot cutouts cycle_ring_build doll_rim
    family_backdrop flat_button_kit follower_frame follower_plate_build hardware_build hud_ring_build icon_rim icon_rule image_archive iron_panes item_batch item_census item_core item_edge item_lettering item_twin lens_ring_build
    light_check logbook_backdrop map_backdrop map_cover marker_faces menu_backdrop menu_board_clean menu_dome menu_plate_edge menu_ring_build menu_socket_build
    message_frame_build note_tab_kit olive_plate options_backdrop pack_plan page_plate page_sockets pane_faces parchment_kit part_batch pinned_source pit_rim popup_kit pressed_centre
    prompt_library rag_paper reading_backdrop reading_picture red_cover reflection_meter ring_kit round_kit schem_rounds school_align school_draw school_kit
    scroll_arrow_build sheet_parts sheet_sockets sheet_tab_signs slot_overlay socket_check spell_icon_edge stone_sign strip_details strip_panes surface_compose symbol_centre tab_kit
    tab_render_check toggle_kit tone_check top_round_build top_strip_build top_strip_parts venv_guard weapon_ring wide_button_kit window_parts
    """),
    MAC: tuple(MAC_ONLY),
}
# The tests that may skip themselves: module -> how many and why. The Mac skips the same ones.
SKIPS: dict[str, tuple[int, str]] = {
    "tools.hd_pack.res095.test_fit_guard": (4, "scikit-image is in no locked environment"),
    "tools.steamwoven_ui.test_idle_centre": (2, "opt-in: frames of the owner's own kit"),
    "tools.steamwoven_ui.test_marker_faces": (1, "the measure of a built face reads the original's arts, which only the owner's Mac has"),
    "tools.steamwoven_ui.test_pane_faces": (5, "the measures of the faces read the original's arts, which only the owner's Mac has"),
}


def modules(place: str, known: Iterable[str]) -> list[str]:
    """The modules `run_tests.py --on place` runs; `known` are all there are."""
    return list(known) if place == ALL else list(ALSO_DAILY) if place == DAILY_MACOS else list(PLACES[place])


def problems(modules: Iterable[str]) -> list[str]:
    """The modules without a place or with two, and the places' names that are no module: every line must be gone before a place runs."""
    known, placed = set(modules), [name for names in PLACES.values() for name in names]
    return ([f"{name} has no place in tools/local_dev/tooling_places.py" for name in sorted(known - set(placed))]
            + [f"{name} is in two places" for name in sorted({name for name in placed if placed.count(name) > 1})]
            + [f"{name} is no test module" for name in sorted((set(placed) | set(SKIPS)) - known)])
