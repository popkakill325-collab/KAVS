// The wind a ToonWind node drives, read as global shader parameters
// (Project Settings > Shader Globals). Without a ToonWind in the scene they
// keep their defaults: a light breeze.
//
//   toon_wind_direction  unit XZ vector the wind blows towards, on the whole
//                        (the turn map veers it place by place,
//                        toon_wind_direction_at)
//   toon_wind_strength   1 = the breeze every material is tuned for,
//                        0 = still air, 2.5 = a storm
//   toon_wind_gust       how much a passing gust lightens the grass
//   toon_wind_flow       the gust noise: it tiles in all three axes, the
//                        third one being time
//   toon_wind_drift      how far (metres, world XZ) the gusts have been
//                        carried: xy by the first of two relays, zw by the
//                        second
//   toon_wind_seed       where (noise tiles) each relay reads the noise:
//                        xy the first, zw the second
//   toon_wind_phase      x = the noise's time, y = the first relay's share
//                        (the second's is 1 - y), z = the turn map's time
//
// A gust is the noise carried downwind, the way a flow map carries water:
// each point reads the noise as far upwind of itself as the gusts have
// travelled, along the wind as the turn map veers it there (up to
// TOON_WIND_TURN either way). So gusts sweep along curving paths, side by
// side in different directions, and those paths shift over the minutes. Two
// relays carry the noise in turn: each runs ToonWind.DRIFT_PERIOD metres,
// then starts over from a new place in the noise while the other one carries
// the field, so the drift never piles up and nothing jumps. Meanwhile the
// noise moves on through its time axis: a gust swells, changes shape and dies
// down as it travels, and new ones rise. Everything moves on the CPU
// (ToonWind), never with TIME * speed in a shader, so a change of speed or
// direction never makes the pattern jump.
//
// Read toon_wind_gust_at at TOON_WIND_GUST_SCALE and your own plants bend as
// the same gust that lights the grass reaches them, towards
// toon_wind_direction_at.
//
// The rain a ToonRain node drives (0 without one):
//   toon_rain_amount     how hard it rains now, 0 dry .. 1 a downpour
//   toon_rain_wet        how soaked the world is: it follows the rain slowly,
//                        wetting within seconds of a downpour and drying a
//                        while after it stops
//   toon_rain_pool       how full the puddles are: it follows the wet slower
//                        still, so water stands only once the ground is soaked

#ifndef TOON_WIND_INCLUDED
#define TOON_WIND_INCLUDED

global uniform vec2 toon_wind_direction;
global uniform float toon_wind_strength;
global uniform float toon_wind_gust;
global uniform sampler3D toon_wind_flow : filter_linear, repeat_enable;
global uniform vec4 toon_wind_drift;
global uniform vec4 toon_wind_seed;
global uniform vec4 toon_wind_phase;
global uniform float toon_rain_amount;
global uniform float toon_rain_wet;
global uniform float toon_rain_pool;

// Noise tiles per metre the grass reads by default (one tile every 150 m:
// a gust is a patch some twenty to forty metres across).
const float TOON_WIND_GUST_SCALE = 1.0 / 150.0;
// The flow noise is normalised but most of it lies near the middle: this
// spreads it back over 0..1.
const float TOON_WIND_FLOW_CONTRAST = 1.25;
// A finer copy of the noise breaks each gust's edge up: how much finer, how
// much of the gust it makes, and how much faster it changes.
const float TOON_WIND_DETAIL_SCALE = 2.3;
const float TOON_WIND_DETAIL = 0.25;
const float TOON_WIND_DETAIL_PACE = 1.7;
// The turn map: how far (radians) it veers the wind either way at most, and
// its tiles per metre (one every 400 m).
const float TOON_WIND_TURN = 0.7;
const float TOON_WIND_TURN_SCALE = 1.0 / 400.0;

// The flow noise at [uv] (noise tiles) and [time] (tiles of its time axis):
// 0..1.
float toon_wind_flow_at(vec2 uv, float time) {
	float n = textureLod(toon_wind_flow, vec3(uv, time), 0.0).r;
	return clamp(0.5 + (n - 0.5) * TOON_WIND_FLOW_CONTRAST, 0.0, 1.0);
}

// How far (radians) the turn map veers the wind over [xz] (world), positive
// turning it the way toon_wind_turned does.
float toon_wind_turn_at(vec2 xz) {
	float n = toon_wind_flow_at(xz * TOON_WIND_TURN_SCALE + vec2(0.37, 0.71), toon_wind_phase.z);
	return (n - 0.5) * 2.0 * TOON_WIND_TURN;
}

// [v] (XZ) turned by [turn] radians.
vec2 toon_wind_turned(vec2 v, float turn) {
	float c = cos(turn);
	float s = sin(turn);
	return vec2(v.x * c - v.y * s, v.x * s + v.y * c);
}

// The way the wind blows over [xz] (world): a unit XZ vector.
vec2 toon_wind_direction_at(vec2 xz) {
	return toon_wind_turned(toon_wind_direction, toon_wind_turn_at(xz));
}

// One relay's noise over [xz] (world), carried [drift] metres and read from
// [seed], [scale] tiles per metre, at [time].
float toon_wind_relay(vec2 xz, vec2 drift, vec2 seed, float scale, float time) {
	vec2 at = (xz - drift) * scale;
	float gust = toon_wind_flow_at(at + seed, time);
	float detail = toon_wind_flow_at(at * TOON_WIND_DETAIL_SCALE + seed.yx, time * TOON_WIND_DETAIL_PACE + 0.25);
	return mix(gust, detail, TOON_WIND_DETAIL);
}

// The gust over [xz] (world) where the turn map veers the wind by [turn]
// (toon_wind_turn_at; read it once when you also need the direction):
// 0 = a lull, 1 = the heart of a gust.
float toon_wind_gust_turned(vec2 xz, float scale, float turn) {
	float first = toon_wind_relay(xz, toon_wind_turned(toon_wind_drift.xy, turn), toon_wind_seed.xy, scale, toon_wind_phase.x);
	float second = toon_wind_relay(xz, toon_wind_turned(toon_wind_drift.zw, turn), toon_wind_seed.zw, scale, toon_wind_phase.x + 0.5);
	float share = clamp(toon_wind_phase.y, 0.0, 1.0);
	// Half of one noise and half of another is flatter than either: spread
	// the blend back out so the gusts keep their strength while it changes.
	float blend = share * (first - 0.5) + (1.0 - share) * (second - 0.5);
	return clamp(0.5 + blend * inversesqrt(share * share + (1.0 - share) * (1.0 - share)), 0.0, 1.0);
}

// The gust over [xz] (world), [scale] noise tiles per metre
// (TOON_WIND_GUST_SCALE to sway with the grass): 0 = a lull, 1 = the heart
// of a gust.
float toon_wind_gust_at(vec2 xz, float scale) {
	return toon_wind_gust_turned(xz, scale, toon_wind_turn_at(xz));
}

// [rgb] (linear) as wet as the world is: [darken] = share of its brightness
// a soaked surface loses, [richer] = how much more colourful it turns. Every
// Toon material wets the same way, so the grass and the ground under it stay
// one colour.
vec3 toon_rain_wet_color(vec3 rgb, float darken, float richer) {
	float wet = clamp(toon_rain_wet, 0.0, 1.0);
	if (wet <= 0.0) {
		return rgb;
	}
	float grey = dot(rgb, vec3(0.2126, 0.7152, 0.0722));
	vec3 rich = max(mix(vec3(grey), rgb, 1.0 + richer * wet), vec3(0.0));
	return rich * (1.0 - darken * wet);
}

#endif
