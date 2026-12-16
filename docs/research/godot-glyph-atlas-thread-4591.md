# Empty image updates with the separate rendering thread (ARC-DEV-4591)

[#4591](https://github.com/Simarglok/arcanum-steamwoven/issues/4591), 2026-12-16. Follows the
[correlation study](perf-correlation-4597.md), which tied the errors to the separate rendering thread.
The fix scope is [#4708](https://github.com/Simarglok/arcanum-steamwoven/issues/4708).

## Result

The errors (`Condition "p_image.is_null() || p_image->is_empty()" is true`, `_texture_2d_update`,
`texture_storage.cpp:1617`) come from Godot's text server, not from a viewer control. A minimal Godot project with one
`Label` reproduces them. The quantity windows, the save window and the performance overlay only draw text that was not
drawn before.

Tested: Godot 4.7.2.stable.mono.official.ed1daf0bf (editor binary), macOS 27.2, Apple M4 Pro, Metal 4.0, Forward Mobile.

## Submitting path and image lifetime

Read from the engine source at `4.7.2-stable`:

- `TextServerAdvanced::_font_draw_glyph` (`modules/text_server_adv/text_server_adv.cpp`) rasterizes a new glyph into the
  atlas `tex.image` and, at the draw, calls `tex.texture->update(img)` where `img` is that same `Image`.
- With the separate rendering thread, `texture_2d_update` queues a reference to the `Image`, not a copy.
- The next new glyph writes into the same `Image` through `ptrw()`. While the render thread still holds the pixel buffer
  of an earlier upload, this is a copy-on-write (`CowData::_copy_to_new_buffer_exact`, `core/templates/cowdata.h`): the
  buffer pointer is cleared for the allocation, then points at a new buffer of size zero until the pixels are copied. A
  queued update checked in that window can read an empty image and is dropped.

The last point is a reading of the source; no native backtrace was taken. What the runs show is that the errors need the
separate thread and newly drawn glyphs. The text server code on Godot `master` still passes `tex.image` itself
(read 2026-12-16). No upstream report was found in a narrow search.

Effect, by the same reading: a dropped upload is made up only if a later draw finds the atlas marked dirty and uploads it
again. Whether a glyph can stay missing on screen was not checked visually.

## Runs

All through `./arcanum run --kind window` (the smoke through `./arcanum smoke pr`).

| Run | Separate thread | Safe thread |
| --- | --- | --- |
| Minimal project below, 4 runs of 100 frames | 97, 69, 63, 79 errors | 0, 0, 0, 0 |
| Viewer, smoke stages `report` and `inv-ui` (both PASS) | 8 empty updates | 0 |

In the viewer run, five of the eight empty updates are right after the first performance overlay show and none at the
later shows of the same process; two are at the first inventory window and one at the first character window. The quantity question of
`inv-ui` gave none in this order, its text being cached by then. The controlled run of the correlation study, with the
quantity windows first, had its errors there.

Smaller projects gave no error (one new glyph a frame, 94 glyphs every third frame, an `ImageTexture` updated every
frame with a fresh image): the race needs many new glyphs written while uploads of a large atlas are still queued.

## Repeatable check

A folder outside the checkout with these three files.

`project.godot`:

```ini
config_version=5
[application]
run/main_scene="res://main.tscn"
[rendering]
renderer/rendering_method="mobile"
```

`main.tscn`:

```ini
[gd_scene load_steps=2 format=3]
[ext_resource type="Script" path="res://main.gd" id="1"]
[node name="Main" type="Node2D"]
script = ExtResource("1")
```

`main.gd`:

```gdscript
extends Node2D

var frame := 0
var label := Label.new()

func _ready() -> void:
	var font := SystemFont.new()
	font.font_names = PackedStringArray(["Menlo"])
	label.add_theme_font_override("font", font)
	add_child(label)

func _process(_delta: float) -> void:
	frame += 1
	if frame >= 30 and frame < 130:
		# A new size each frame: a new atlas, then hundreds of glyphs written into it while its uploads are queued.
		label.add_theme_font_size_override("font_size", 14 + frame - 30)
		var all := ""
		for c in range(33, 600):
			all += String.chr(c) + ("\n" if c % 60 == 0 else "")
		label.text = all
	elif frame >= 150:
		print("GLYPH4591 done")
		get_tree().quit()
```

Run `Godot --path FOLDER --render-thread separate` (then `safe` as the control) with a wrapper script through
`./arcanum run --kind window`, and count the lines with `texture_storage.cpp` in the output.

In the viewer: add `driver/threads/thread_model=2` under `[rendering]` in `tools/terrain-viewer/Godot/project.godot`
locally (never committed), run `./arcanum smoke pr --stages report,inv-ui`, count `is_empty` in the stage log, and
restore the file.
