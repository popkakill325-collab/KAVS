@tool
## Registers the shader globals the leaves and the bark read: the wind
## (toon_wind_*) and the rain beside it (toon_rain_*), declared by ToonWind.
extends EditorPlugin

const GLOBAL_INCLUDES: PackedStringArray = ["res://addons/toon_wind/toon_wind.gdshaderinc"]


func _enable_plugin() -> void:
	_register_globals()


func _enter_tree() -> void:
	_register_globals()


# Declares the shader globals; when they were missing, the shaders already
# loaded (a scene open before the plugin was on) failed without them and are
# compiled again, so nothing needs a restart.
func _register_globals() -> void:
	if ToonWind.register_project_globals():
		ToonWind.recompile_including(GLOBAL_INCLUDES)
