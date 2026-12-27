# ARC-DEV-6398: writes the licence of this Godot and the notices of everything compiled into it, as the engine itself holds them
# (Engine.get_license_text, get_copyright_info, get_license_info). Run by tools/local_dev/licences.py while a package is built:
#   Godot --headless --path EMPTY_PROJECT --script licences.gd -- LICENCE_FILE NOTICES_FILE
extends SceneTree


func _init() -> void:
	var files := OS.get_cmdline_user_args()
	var notices := PackedStringArray(["Third-party notices of Godot Engine " + str(Engine.get_version_info().string), ""])
	for component in Engine.get_copyright_info():
		notices.append("== " + component.name)
		for part in component.parts:
			for holder in part.copyright:
				notices.append("Copyright (c) " + holder)
			notices.append("Licence: " + part.license)
		notices.append("")
	var texts := Engine.get_license_info()
	for name in texts:
		notices.append_array(["== Licence text: " + name, "", texts[name], ""])
	var written := write(files[0], Engine.get_license_text()) and write(files[1], "\n".join(notices))
	print("ARC-DEV-6398 licences ", "PASS" if written else "FAIL")
	quit(0 if written else 1)


func write(path: String, text: String) -> bool:
	var file := FileAccess.open(path, FileAccess.WRITE)
	return file != null and file.store_string(text)
