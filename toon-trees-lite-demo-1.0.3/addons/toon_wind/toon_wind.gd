@tool
@icon("res://addons/toon_wind/toon_wind.svg")
## The wind the plants sway in. Put one in the scene: every frame it writes
## the [code]toon_wind_*[/code] global shader parameters, which the grass (and
## any shader that includes [code]toon_wind.gdshaderinc[/code]) reads. With no
## ToonWind in the tree the globals keep their project defaults, a light
## breeze, so the editor and a scene without one still sway.
##
## Gusts are a noise carried downwind like water along a flow map: patches
## a few dozen metres across, swelling, changing shape and dying down as they
## sweep on, and everything that reads them at the same scale bends as the
## same gust reaches it. A turn map, read in the same noise, veers the wind
## place by place (up to about forty degrees either way), so gusts run side by
## side along curving paths, and it shifts over the minutes.
##
## The gusts are moved here, on the CPU, instead of with [code]TIME[/code] in
## the shaders: a shader that scrolls with [code]TIME * speed[/code] jumps the
## moment the speed changes. Two relays carry the noise in turn (see
## [member drift]): each runs [constant DRIFT_PERIOD] metres and starts over
## from a new place in the noise while the other carries the field, so a new
## speed or direction only changes where the gusts go from now on.
##
## Scripts read the same wind the shaders draw: [method gust_at],
## [method direction_at] and [method velocity_at] on [method current] answer
## for any point, so leaves, smoke, a sail or a gust's sound follow the gusts
## the grass bows under.
##
## When several are in the tree, the one that entered last drives the globals.
## [br][br]
## A flag, a sound or a particle that follows the gusts the grass bows under:
## [codeblock]
## var wind: ToonWind = ToonWind.current()
## if wind != null:
##     var here: Vector2 = Vector2(global_position.x, global_position.z)
##     var gust: float = wind.gust_at(here)  # how strong it blows here now
##     var air: Vector2 = wind.velocity_at(here)  # where the air goes, m/s
## [/codeblock]
class_name ToonWind
extends Node


## The version of this folder, [code]addons/toon_wind[/code]. Every Toon pack
## ships the whole folder. When two packs bring it, keep the one with the
## higher version, and copy it over the other without deleting any file.
const VERSION: String = "1.1.0"

## How far (metres) one relay carries the gusts before it starts over from a
## new place in the noise. Long enough that a gust crosses a good stretch of
## field, short enough that the drift never piles up.
const DRIFT_PERIOD: float = 60.0
## How far the noise moves through its time for each metre the wind blows,
## in tiles of its time axis (one tile is its whole loop): the gusts, and the
## turn map, far slower. A feature of the noise lives about a quarter of a
## tile, so at 3 m/s a gust keeps its shape for a few seconds and the map for
## a minute or so. This one is for the gusts.
const EVOLVE: float = 0.004
## The same as [constant EVOLVE] for the turn map, which changes far slower
## than the gusts.
const MAP_EVOLVE: float = 0.0015
## Noise tiles per metre the grass and the trees read the gusts at: one tile
## every 150 m. This constant and the five below copy the TOON_WIND_*
## constants of toon_wind.gdshaderinc, so scripts read the gusts the shaders
## draw.
const GUST_SCALE: float = 1.0 / 150.0
## How much the gust noise is spread back over 0..1: most of the normalised
## noise lies near the middle.
const FLOW_CONTRAST: float = 1.25
## How many times finer the copy of the noise is that breaks up the edge of
## each gust.
const DETAIL_SCALE: float = 2.3
## How much of a gust that finer copy makes, 0..1.
const DETAIL: float = 0.25
## How many times faster that finer copy changes than the gusts.
const DETAIL_PACE: float = 1.7
## The most the turn map veers the wind either way, in radians (0.7 is about
## 40 degrees).
const TURN: float = 0.7
## Noise tiles per metre of the turn map: one tile every 400 m.
const TURN_SCALE: float = 1.0 / 400.0

## Global shader parameter: the direction the wind blows towards on the
## whole, a unit vector in world XZ (see [method direction]).
const GLOBAL_DIRECTION: StringName = &"toon_wind_direction"
## Global shader parameter: [member strength].
const GLOBAL_STRENGTH: StringName = &"toon_wind_strength"
## Global shader parameter: [member gust].
const GLOBAL_GUST: StringName = &"toon_wind_gust"
## Global shader parameter: [member drift].
const GLOBAL_DRIFT: StringName = &"toon_wind_drift"
## Global shader parameter: [member seeds].
const GLOBAL_SEED: StringName = &"toon_wind_seed"
## Global shader parameter: x the gusts' place in the noise's time, y the
## first relay's share of the gusts (the second's is 1 - y), z the turn
## map's place in the noise's time, w 0.
const GLOBAL_PHASE: StringName = &"toon_wind_phase"
## Global shader parameter: the gust noise texture ([constant FLOW]).
const GLOBAL_FLOW: StringName = &"toon_wind_flow"
## Where the gust noise texture is saved: a noise that tiles in all three
## axes, the third one being time.
const FLOW_PATH: String = "res://addons/toon_wind/toon_wind_flow.tres"
## The gust noise texture. The script holds it too, so an export that only
## takes what scenes use keeps it.
const FLOW: NoiseTexture3D = preload("res://addons/toon_wind/toon_wind_flow.tres")
## The rain's globals: toon_wind.gdshaderinc declares them beside the wind's,
## so every project that reads the wind has them, rain or not ([ToonRain]
## writes them). This one: how hard it rains, 0..1
## ([member ToonRain.amount]).
const GLOBAL_RAIN_AMOUNT: StringName = &"toon_rain_amount"
## The rain's global for how wet everything is, 0..1
## ([member ToonRain.wet]).
const GLOBAL_RAIN_WET: StringName = &"toon_rain_wet"
## The rain's global for how full the puddles are, 0..1
## ([member ToonRain.pooled]).
const GLOBAL_RAIN_POOL: StringName = &"toon_rain_pool"

## The direction (degrees, as [member direction_degrees] reads them) the
## globals hold when no ToonWind drives them.
const DEFAULT_DEGREES: float = 250.0
## The strength the globals hold when no ToonWind drives them: the breeze
## the plants are tuned for.
const DEFAULT_STRENGTH: float = 1.0
## The gust lightening the globals hold when no ToonWind drives them (see
## [member gust]).
const DEFAULT_GUST: float = 1.0

## Where the wind blows towards, in degrees about the world's up axis, turned
## the way a node's Y rotation turns its forward: 0 = towards -Z, 90 = towards
## -X.
@export_range(0.0, 360.0, 0.1, "degrees") var direction_degrees: float = DEFAULT_DEGREES
## 1 = the breeze the plants are tuned for, 0 = still air, 2.5 = a storm.
## A script's value stays within that range too: past it the crowns smear.
@export_range(0.0, 2.5, 0.01) var strength: float = DEFAULT_STRENGTH:
	set(value):
		strength = clampf(value, 0.0, 2.5)
## How much a passing gust lightens the grass (1 = each material's own sheen).
@export_range(0.0, 2.0, 0.01) var gust: float = DEFAULT_GUST:
	set(value):
		gust = clampf(value, 0.0, 2.0)
## How fast the gusts travel downwind.
@export_range(0.0, 30.0, 0.1, "suffix:m/s") var speed: float = 2.2:
	set(value):
		speed = clampf(value, 0.0, 30.0)

## How far (metres, world XZ) each relay has carried the gusts since it last
## started over: xy the first, zw the second.
var drift: Vector4 = Vector4.ZERO
## Where (noise tiles) each relay reads the noise: xy the first, zw the
## second. A relay that starts over draws a new place.
var seeds: Vector4 = Vector4.ZERO
## How far (metres) the first relay has run since it last started over,
## 0..DRIFT_PERIOD; the second runs half a period apart.
var run: float = 0.0
## Where the noise is in its time, in tiles of its time axis (0..1, it
## loops): x the gusts, y the turn map.
var phase: Vector2 = Vector2.ZERO

var _starts: Vector2i = Vector2i.ZERO

static var _active: Array[ToonWind] = []
## The gust noise for scripts: one byte per texel, x fastest, then y, then
## the time axis, built from the same noise as the texture the shaders read.
static var _flow: PackedByteArray = PackedByteArray()
static var _flow_size: Vector3i = Vector3i.ZERO
static var _flow_task: int = -1
static var _globals_found: bool = false


## The wind driving the globals, or null when there is none in the tree.
static func current() -> ToonWind:
	if _active.is_empty():
		return null
	return _active[_active.size() - 1]


## Unit XZ vector for [param degrees] (0 = towards -Z, 90 = towards -X).
static func direction_from_degrees(degrees: float) -> Vector2:
	var forward: Vector3 = Vector3.FORWARD.rotated(Vector3.UP, deg_to_rad(degrees))
	return Vector2(forward.x, forward.z)


## The first relay's share of the gusts after running [param distance] metres
## of its period (the second's is one minus it): nothing as it starts over,
## all of it half way.
static func relay_share(distance: float) -> float:
	return 1.0 - absf(2.0 * fposmod(distance, DRIFT_PERIOD) / DRIFT_PERIOD - 1.0)


## Where (noise tiles) relay [param relay] reads the noise after starting over
## [param starts] times: spread over the tile so no two runs read alike.
static func seed_of(relay: int, starts: int) -> Vector2:
	return Vector2(fposmod(starts * 0.618034 + relay * 0.31, 1.0), fposmod(starts * 0.381966 + relay * 0.77, 1.0))


## Starts building the scripts' copy of the gust noise on a worker thread
## (a few hundred kilobytes), so the first [method gust_at] does not stall a
## frame. A running ToonWind calls it as it is ready; nothing else needs to.
static func prepare_cpu_flow() -> void:
	if _flow_task >= 0 or not _flow.is_empty():
		return
	_flow_task = WorkerThreadPool.add_task(_flow_job(), false, "ToonWind gust noise")


## Whether the project declares the globals the shaders read (the wind's
## and the rain's, see [ToonRain]).
static func has_project_globals() -> bool:
	for name: StringName in [GLOBAL_DIRECTION, GLOBAL_STRENGTH, GLOBAL_GUST, GLOBAL_DRIFT, GLOBAL_SEED, GLOBAL_PHASE, GLOBAL_FLOW, GLOBAL_RAIN_AMOUNT, GLOBAL_RAIN_WET, GLOBAL_RAIN_POOL]:
		if not ProjectSettings.has_setting("shader_globals/" + name):
			return false
	return true


## Whether the globals can be written: looked up until they are there (a
## plugin turned on while a scene is open adds them), never again after.
## Without them every write would be an error, every frame.
static func globals_ready() -> bool:
	if not _globals_found:
		_globals_found = has_project_globals()
	return _globals_found


## Compiles again the shaders that include the files in [param includes]
## and are already loaded: the ones that failed for want of the globals
## (a scene opened before the plugin was on) then draw at once, without
## reloading the project. The editor plugins call it once they added the
## globals.
static func recompile_including(includes: PackedStringArray) -> void:
	for path: String in includes:
		if not ResourceLoader.has_cached(path):
			continue
		var include: ShaderInclude = load(path) as ShaderInclude
		if include != null:
			include.emit_changed()


## Declares the globals in the project settings (and in the running
## renderer) when they are missing, and saves the project. Returns whether
## anything was added. The editor plugins of the Toon addons call it.
static func register_project_globals() -> bool:
	var wanted: Array[Dictionary] = [
		{"name": GLOBAL_DIRECTION, "type": "vec2", "server": RenderingServer.GLOBAL_VAR_TYPE_VEC2, "value": direction_from_degrees(DEFAULT_DEGREES)},
		{"name": GLOBAL_STRENGTH, "type": "float", "server": RenderingServer.GLOBAL_VAR_TYPE_FLOAT, "value": DEFAULT_STRENGTH},
		{"name": GLOBAL_GUST, "type": "float", "server": RenderingServer.GLOBAL_VAR_TYPE_FLOAT, "value": DEFAULT_GUST},
		{"name": GLOBAL_DRIFT, "type": "vec4", "server": RenderingServer.GLOBAL_VAR_TYPE_VEC4, "value": Vector4.ZERO},
		{"name": GLOBAL_SEED, "type": "vec4", "server": RenderingServer.GLOBAL_VAR_TYPE_VEC4, "value": Vector4.ZERO},
		{"name": GLOBAL_PHASE, "type": "vec4", "server": RenderingServer.GLOBAL_VAR_TYPE_VEC4, "value": Vector4.ZERO},
		{"name": GLOBAL_FLOW, "type": "sampler3D", "server": RenderingServer.GLOBAL_VAR_TYPE_SAMPLER3D, "value": FLOW_PATH},
		{"name": GLOBAL_RAIN_AMOUNT, "type": "float", "server": RenderingServer.GLOBAL_VAR_TYPE_FLOAT, "value": 0.0},
		{"name": GLOBAL_RAIN_WET, "type": "float", "server": RenderingServer.GLOBAL_VAR_TYPE_FLOAT, "value": 0.0},
		{"name": GLOBAL_RAIN_POOL, "type": "float", "server": RenderingServer.GLOBAL_VAR_TYPE_FLOAT, "value": 0.0},
	]
	var known: Array[StringName] = RenderingServer.global_shader_parameter_get_list()
	var added: bool = false
	for entry: Dictionary in wanted:
		var name: StringName = entry["name"]
		var setting: String = "shader_globals/" + name
		if ProjectSettings.has_setting(setting):
			continue
		ProjectSettings.set_setting(setting, {"type": entry["type"], "value": entry["value"]})
		added = true
		if not known.has(name):
			var value: Variant = entry["value"]
			if value is String:
				var path: String = value
				value = load(path)
			var server_type: RenderingServer.GlobalShaderParameterType = entry["server"]
			RenderingServer.global_shader_parameter_add(name, server_type, value)
	if added:
		ProjectSettings.save()
	return added


## Puts the globals back to their defaults (a scene leaving must not hand its
## storm to the next one, nor to the editor).
static func reset_globals() -> void:
	if not globals_ready():
		return
	RenderingServer.global_shader_parameter_set(GLOBAL_DIRECTION, direction_from_degrees(DEFAULT_DEGREES))
	RenderingServer.global_shader_parameter_set(GLOBAL_STRENGTH, DEFAULT_STRENGTH)
	RenderingServer.global_shader_parameter_set(GLOBAL_GUST, DEFAULT_GUST)
	RenderingServer.global_shader_parameter_set(GLOBAL_DRIFT, Vector4.ZERO)
	RenderingServer.global_shader_parameter_set(GLOBAL_SEED, Vector4.ZERO)
	RenderingServer.global_shader_parameter_set(GLOBAL_PHASE, Vector4.ZERO)


func _ready() -> void:
	if not globals_ready():
		push_error("ToonWind: the toon_wind_* shader globals are missing. Turn on the Toon plugin you use (Project > Project Settings > Plugins).")
	if not Engine.is_editor_hint():
		prepare_cpu_flow()


func _enter_tree() -> void:
	_active.append(self)


func _exit_tree() -> void:
	_active.erase(self)
	if _active.is_empty():
		reset_globals()
		_collect_flow_task()


func _process(delta: float) -> void:
	if current() != self:
		return
	advance(delta)
	apply_globals()


## The direction the wind blows towards, a unit vector in world XZ.
func direction() -> Vector2:
	return direction_from_degrees(direction_degrees)


## How far (radians) the turn map veers the wind over [param xz] (world),
## at most [constant TURN] either way, the way [method Vector2.rotated] turns.
func turn_at(xz: Vector2) -> float:
	_ensure_flow()
	return (_flow_at(xz * TURN_SCALE + Vector2(0.37, 0.71), phase.y) - 0.5) * 2.0 * TURN


## The way the wind blows over [param xz] (world): a unit vector in world XZ.
func direction_at(xz: Vector2) -> Vector2:
	return direction().rotated(turn_at(xz))


## The gust over [param xz] (world): 0 in a lull, 1 in the heart of a gust.
## [param scale] is in noise tiles per metre: [constant GUST_SCALE] gives the
## gust the grass and the trees bow under, a larger one smaller gusts. The
## same value the shaders' [code]toon_wind_gust_at()[/code] gives, for this
## frame's wind.
func gust_at(xz: Vector2, scale: float = GUST_SCALE) -> float:
	return gust_turned(xz, scale, turn_at(xz))


## [method gust_at] where the turn map veers the wind by [param turn]
## ([method turn_at]): read the turn once when you need the direction too.
func gust_turned(xz: Vector2, scale: float, turn: float) -> float:
	_ensure_flow()
	var first: float = _relay(xz, Vector2(drift.x, drift.y).rotated(turn), Vector2(seeds.x, seeds.y), scale, phase.x)
	var second: float = _relay(xz, Vector2(drift.z, drift.w).rotated(turn), Vector2(seeds.z, seeds.w), scale, phase.x + 0.5)
	var share: float = relay_share(run)
	# As in the shader: two half-blended noises are flatter than either.
	var blend: float = share * (first - 0.5) + (1.0 - share) * (second - 0.5)
	return clampf(0.5 + blend / sqrt(share * share + (1.0 - share) * (1.0 - share)), 0.0, 1.0)


## The air's velocity over [param xz] (world XZ, m/s): along
## [method direction_at], [member speed] times [member strength], from half of
## it in a lull to one and a half times it in the heart of a gust. Still air
## (strength 0) gives zero. For leaves, smoke, a flag or a sail.
func velocity_at(xz: Vector2) -> Vector2:
	var turn: float = turn_at(xz)
	return direction().rotated(turn) * speed * strength * (0.5 + gust_turned(xz, GUST_SCALE, turn))


## Carries the gusts downwind for [param delta] seconds and moves the noise
## on through its time. A relay that runs out of its period starts over from
## a new place in the noise, at the moment its share is nothing.
func advance(delta: float) -> void:
	var travel: float = speed * delta
	var step: Vector2 = direction() * travel
	for relay: int in 2:
		var before: float = fposmod(run + relay * DRIFT_PERIOD * 0.5, DRIFT_PERIOD)
		var carried: Vector2 = Vector2(drift[relay * 2], drift[relay * 2 + 1]) + step
		if before + travel >= DRIFT_PERIOD:
			_starts[relay] += 1
			carried = direction() * fposmod(before + travel, DRIFT_PERIOD)
			var place: Vector2 = seed_of(relay, _starts[relay])
			seeds[relay * 2] = place.x
			seeds[relay * 2 + 1] = place.y
		drift[relay * 2] = carried.x
		drift[relay * 2 + 1] = carried.y
	run = fposmod(run + travel, DRIFT_PERIOD)
	phase = Vector2(fposmod(phase.x + EVOLVE * travel, 1.0), fposmod(phase.y + MAP_EVOLVE * travel, 1.0))


## One relay's noise over [param xz] (world), carried [param carried]
## metres and read from [param place], [param scale] tiles per metre, at
## [param time] (toon_wind_relay in the shader).
static func _relay(xz: Vector2, carried: Vector2, place: Vector2, scale: float, time: float) -> float:
	var at: Vector2 = (xz - carried) * scale
	var body: float = _flow_at(at + place, time)
	var detail: float = _flow_at(at * DETAIL_SCALE + Vector2(place.y, place.x), time * DETAIL_PACE + 0.25)
	return lerpf(body, detail, DETAIL)


## The gust noise at [param uv] (noise tiles) and [param time] (tiles of its
## time axis), 0..1, read as the shaders read the texture: tiling, linear
## between texels, its contrast spread back out.
static func _flow_at(uv: Vector2, time: float) -> float:
	var x: float = uv.x * _flow_size.x - 0.5
	var y: float = uv.y * _flow_size.y - 0.5
	var z: float = time * _flow_size.z - 0.5
	var x0: int = floori(x)
	var y0: int = floori(y)
	var z0: int = floori(z)
	var fx: float = x - x0
	var fy: float = y - y0
	var fz: float = z - z0
	var row: int = _flow_size.x
	var plane: int = _flow_size.x * _flow_size.y
	var xa: int = posmod(x0, _flow_size.x)
	var xb: int = posmod(x0 + 1, _flow_size.x)
	var ya: int = posmod(y0, _flow_size.y) * row
	var yb: int = posmod(y0 + 1, _flow_size.y) * row
	var za: int = posmod(z0, _flow_size.z) * plane
	var zb: int = posmod(z0 + 1, _flow_size.z) * plane
	var near: float = lerpf(
		lerpf(_flow[za + ya + xa], _flow[za + ya + xb], fx),
		lerpf(_flow[za + yb + xa], _flow[za + yb + xb], fx), fy)
	var far: float = lerpf(
		lerpf(_flow[zb + ya + xa], _flow[zb + ya + xb], fx),
		lerpf(_flow[zb + yb + xa], _flow[zb + yb + xb], fx), fy)
	var n: float = lerpf(near, far, fz) / 255.0
	return clampf(0.5 + (n - 0.5) * FLOW_CONTRAST, 0.0, 1.0)


## Makes sure the scripts' copy of the gust noise is there: waits for the
## worker building it, or builds it now.
static func _ensure_flow() -> void:
	_collect_flow_task()
	if _flow.is_empty():
		_flow_job().call()


# Waits for the worker building the noise, if one runs: the pool keeps a task
# (and what it holds) until it is waited for.
static func _collect_flow_task() -> void:
	if _flow_task >= 0:
		WorkerThreadPool.wait_for_task_completion(_flow_task)
		_flow_task = -1


# The build of the scripts' copy of the noise, bound to the texture's noise
# and settings and never to the texture itself, whose pixels the renderer
# owns.
static func _flow_job() -> Callable:
	var texture: NoiseTexture3D = FLOW
	var size: Vector3i = Vector3i(texture.width, texture.height, texture.depth)
	var skirt: float = texture.seamless_blend_skirt if texture.seamless else -1.0
	return ToonWind._build_flow.bind(texture.noise, size, skirt, texture.invert, texture.normalize)


## Builds the scripts' copy of the noise the way a NoiseTexture3D builds its
## own, one byte per texel: [param noise] over [param size] texels, seamless
## with a [param skirt] (below 0: not seamless).
static func _build_flow(noise: Noise, size: Vector3i, skirt: float, invert: bool, normalize: bool) -> void:
	var images: Array[Image] = []
	if skirt >= 0.0:
		images = noise.get_seamless_image_3d(size.x, size.y, size.z, invert, skirt, normalize)
	else:
		images = noise.get_image_3d(size.x, size.y, size.z, invert, normalize)
	var texels: PackedByteArray = PackedByteArray()
	for image: Image in images:
		if image.get_format() != Image.FORMAT_L8:
			image.convert(Image.FORMAT_L8)
		texels.append_array(image.get_data())
	_flow_size = size
	_flow = texels


## Writes the globals the shaders read.
func apply_globals() -> void:
	if not globals_ready():
		return
	RenderingServer.global_shader_parameter_set(GLOBAL_DIRECTION, direction())
	RenderingServer.global_shader_parameter_set(GLOBAL_STRENGTH, strength)
	RenderingServer.global_shader_parameter_set(GLOBAL_GUST, gust)
	RenderingServer.global_shader_parameter_set(GLOBAL_DRIFT, drift)
	RenderingServer.global_shader_parameter_set(GLOBAL_SEED, seeds)
	RenderingServer.global_shader_parameter_set(GLOBAL_PHASE, Vector4(phase.x, relay_share(run), phase.y, 0.0))
