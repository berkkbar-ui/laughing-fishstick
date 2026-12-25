# Writes the licences of the engine and of everything in it to the file named after "--":
#   godot --headless --script tools/licences.gd -- FILE
extends SceneTree

func _init() -> void:
	var file := FileAccess.open(OS.get_cmdline_user_args()[0], FileAccess.WRITE)
	file.store_line("This game uses Godot Engine, available under the following license:\n")
	file.store_line(Engine.get_license_text())
	file.store_line("\nGodot Engine contains the following works.\n")
	for work: Dictionary in Engine.get_copyright_info():
		file.store_line(work.name)
		for part: Dictionary in work.parts:
			for holder: String in part.copyright:
				file.store_line("  Copyright " + holder)
			file.store_line("  License: " + part.license)
		file.store_line("")
	var texts := Engine.get_license_info()
	for title: String in texts:
		file.store_line("License: " + title + "\n\n" + texts[title] + "\n")
	quit()
