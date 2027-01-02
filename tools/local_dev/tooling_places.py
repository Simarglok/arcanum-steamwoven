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
    "tools.local_dev.test_disk_blocks": "the clones of APFS",
    "tools.local_dev.test_focus_guard_queue": "the queue's run wrapper of macOS and its signed programs",
    "tools.local_dev.test_local_sweep": "macOS's rename that never replaces",
    "tools.local_dev.test_mac_image": "hdiutil",
    "tools.local_dev.test_main_smoke": "launchd's shell and caffeinate",
    "tools.local_dev.test_menubar": "the menu bar app",
    "tools.local_dev.test_package": "lockf",
    "tools.local_dev.test_run_tests": "lockf",
    "tools.local_dev.test_sleep_state": "macOS's clocks",
    "tools.steamwoven_ui.kit.test_kit_install": "lockf",
}
# The Mac only: module -> why not GitHub's Linux.
MAC_ONLY = {
    "tools.local_dev.test_run_queue": "lockf and libproc; on GitHub's macOS its waits time out (5 of 6 parts, twice)",
    "tools.local_dev.test_run_log": "one test runs the export gates with the pinned Godot of /Applications",
    "tools.hd_pack.test_small_form": "it encodes with cwebp, which the machines of GitHub do not have",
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
        "tools.pad_prototype.test_pad_prototype",
        "tools.research.audio_resource_probe_tests",
        "tools.terrain-viewer.Godot.tools.test_hostfxr_validate",
    ) + _in("local_dev", """
    apt_install area_full_comparator area_metadata area_runner area_validation bar_windows clean_dev copy_hang_reports crash_report daily data_checks data_report elf_file entity_lookup_census ffmpeg_build focus_guard follow_main
    foreign_kill_guard gamepad_export_gates gamepad_matrix_authority git_env github_compare github_tests godot_uids grid_authority grid_dev human_dev
    il_compare kit_copies_tidy launcher_bytecode linux_package local_audit local_dev log_watchdog markdown_reads memory_state merge_turn merge_turn_order move_sources notices owner_checks perf_correlate port_report protected_data qa release render007_dev sdk session_trace smoke smoke_history
    smoke_pair smoke_verify smoke_waits smoke_zones start_check structure_check task_cleanup task_runs temp_folders tidy trash_cleanup ui_tool_folders universal_dev viewer_projects viewer_tests windows_window windowserver_report world_clock_sync
    world_dev world_runner world_zoom_dev
    """) + _in("steamwoven_ui.checks", """
    idle_centre idle_frames painted_controls ring_centre ring_grain round_centres strip_seams tab_fit
    """) + _in("steamwoven_ui.codex", """
    codex_batch
    """) + _in("steamwoven_ui.controls", """
    button_kit disc_kit glyph_cells glyph_tone hardware_kit plate_rim_even ring_button_kit ring_retone small_kit
    """) + _in("steamwoven_ui.inventory", """
    follower_plate
    """) + _in("steamwoven_ui.kit", """
    bake fixtures kit_check production_check
    """) + _in("steamwoven_ui.maps", """
    marker_kit
    """) + _in("steamwoven_ui.materials", """
    plank surface_metrics surface_study
    """) + _in("steamwoven_ui.schematics", """
    schematic schematic_items schematic_made schematic_other schematic_pair schematic_surface schematic_tool schematic_touch
    """) + _in("steamwoven_ui.shared", """
    fit
    """) + _in("steamwoven_ui.sheet", """
    label_parts sheet_backdrop sheet_tab_kit
    """) + _in("steamwoven_ui.strips", """
    gauge_kit lamp_socket socket_arc_clean
    """),
    UI: _in("steamwoven_ui.books", """
    cover_foot logbook_backdrop note_tab_kit reading_backdrop reading_picture red_cover
    """) + _in("steamwoven_ui.checks", """
    centring_check light_check pressed_centre reflection_meter socket_check symbol_centre tab_render_check
    """) + _in("steamwoven_ui.codex", """
    part_batch prompt_library
    """) + _in("steamwoven_ui.controls", """
    flat_button_kit popup_kit ring_kit round_kit stone_sign
    """) + _in("steamwoven_ui.icons", """
    icon_rim icon_rule spell_icon_edge
    """) + _in("steamwoven_ui.inventory", """
    count_icons cycle_ring_build doll_rim family_backdrop follower_plate_build olive_plate pane_faces parchment_kit pit_rim window_parts
    """) + _in("steamwoven_ui.items", """
    item_batch item_census item_core item_edge item_lettering item_twin
    """) + _in("steamwoven_ui.kit", """
    assemble pack_plan
    """) + _in("steamwoven_ui.maps", """
    map_backdrop map_buttons map_cover marker_faces
    """) + _in("steamwoven_ui.materials", """
    brass cutouts rag_paper surface_compose
    """) + _in("steamwoven_ui.menus", """
    big_button_kit menu_backdrop menu_board_clean menu_dome menu_plate_edge menu_ring_build menu_socket_build options_backdrop toggle_kit
    """) + _in("steamwoven_ui.schematics", """
    schem_rounds scroll_arrow_build slot_overlay tab_kit wide_button_kit
    """) + _in("steamwoven_ui.shared", """
    image_archive pinned_source registry_split tone_check venv_guard
    """) + _in("steamwoven_ui.sheet", """
    page_plate page_sockets school_align school_draw school_kit sheet_parts sheet_sockets sheet_tab_signs
    """) + _in("steamwoven_ui.strips", """
    bar_icons board_build bottom_strip_build clock_fresco column_kit follower_frame hardware_build hud_ring_build iron_panes lens_ring_build message_frame_build
    pointer_build slider_end strip_details strip_panes top_round_build top_strip_build top_strip_parts watch_build weapon_ring
    """),
    MAC: tuple(MAC_ONLY),
}
# The tests that may skip themselves: module -> how many and why. The Mac skips the same ones.
SKIPS: dict[str, tuple[int, str]] = {
    "tools.hd_pack.res095.test_fit_guard": (4, "scikit-image is in no locked environment"),
    "tools.steamwoven_ui.checks.test_idle_centre": (2, "opt-in: frames of the owner's own kit"),
    "tools.steamwoven_ui.maps.test_marker_faces": (1, "the measure of a built face reads the original's arts, which only the owner's Mac has"),
    "tools.steamwoven_ui.inventory.test_pane_faces": (5, "the measures of the faces read the original's arts, which only the owner's Mac has"),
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
