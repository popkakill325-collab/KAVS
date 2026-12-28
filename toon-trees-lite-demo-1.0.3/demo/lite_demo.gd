extends Node3D
## The Lite demo: the oak and the sakura on a lawn under the toon sky. The camera turns slowly round them at eye level; drag with the left
## mouse button to look round them yourself, scroll to come closer.

@export var camera: Camera3D
## What the camera looks at.
@export var focus: Vector3 = Vector3(0.0, 4.5, 0.0)
@export var eye_height: float = 1.7
@export var distance: float = 30.0
@export var min_distance: float = 12.0
@export var max_distance: float = 60.0
## Degrees a second while nobody drags.
@export var drift_degrees: float = 3.0

var _yaw: float = 0.35
var _dragging: bool = false


func _ready() -> void:
	assert(camera != null, "LiteDemo needs its camera")
	_place_camera()


func _process(delta: float) -> void:
	if not _dragging:
		_yaw += deg_to_rad(drift_degrees) * delta
	_place_camera()


func _unhandled_input(event: InputEvent) -> void:
	var button: InputEventMouseButton = event as InputEventMouseButton
	if button != null:
		if button.button_index == MOUSE_BUTTON_LEFT:
			_dragging = button.pressed
		elif button.pressed and button.button_index == MOUSE_BUTTON_WHEEL_UP:
			distance = maxf(distance * 0.92, min_distance)
		elif button.pressed and button.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			distance = minf(distance / 0.92, max_distance)
		return
	var motion: InputEventMouseMotion = event as InputEventMouseMotion
	if motion != null and _dragging:
		_yaw -= motion.relative.x * 0.005


func _place_camera() -> void:
	var at: Vector3 = Vector3(focus.x + sin(_yaw) * distance, eye_height, focus.z + cos(_yaw) * distance)
	camera.look_at_from_position(at, focus)
