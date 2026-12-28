// Bark of a toon tree, painted rather than photographed: no lines, only a few
// long soft-edged strokes of a lighter and a darker shade of its own colour
// that sway along the wood, as a painter lays bark in with a flat brush. The
// same strokes break the shade's edge, so it runs along the grain in brush marks, and the dark
// ones sink in the shade while the sun washes the bark almost plain. A birch
// adds short dark dashes across the wood (marks). Lit in
// two tones with a cool shade, darker towards its foot, and darker again as
// it goes into the crown, so the limbs melt into the shade under the leaves
// instead of showing where they end (ToonTreeBuilder.into_leaves() runs each
// limb out to a point inside the leaves' core). Same wind as the leaves: the
// limbs inside a crown move with its cards.
//
// ToonTreeBuilder lays the bark's UVs in metres (BARK_TILE per repeat, round
// and up the wood), writes in UV2.x how many repeats go round each tube (the
// strokes close round it without a seam), in UV2.y how deep each vertex lies
// in the leaves (ToonTreeBuilder.leaf_depth(): 1 = on their core) and in
// CUSTOM0.xy the leaves' gradient (where the crown starts and how tall it
// is). A piece cut off its tree (ToonTreeFelling: a log, a stick) carries a
// negative height: no crown, no wind, and no foot to darken wherever it lies.
// A piece with no crown (a log, a stick, a stump: a height of 0 or less) lies
// in the open, so its shade takes open_fill: the sky and the ground light it.
// ToonTreeBuilder and ToonTreeFelling come with the full pack.
shader_type spatial;
render_mode cull_back;

#include "res://addons/toon_wind/toon_wind.gdshaderinc"

// Metres per repeat of the bark: ToonTreeBuilder.BARK_TILE.
const float BARK_TILE = 1.2;
// ToonTreeBuilder.DEPTH_FAR: the depth of wood far from any leaves.
const float DEPTH_FAR = 4.0;

group_uniforms strokes;
uniform vec4 bark_color : source_color = vec4(0.47, 0.37, 0.32, 1.0);
// Strokes per repeat round the wood (whole numbers), and metres each runs.
uniform float strokes_round : hint_range(1.0, 12.0, 1.0) = 5.0;
uniform float stroke_length : hint_range(0.3, 6.0) = 1.6;
// How far the strokes sway from side to side as they run (in strokes).
uniform float stroke_sway : hint_range(0.0, 2.0) = 0.8;
// How much of the bark the light and the dark strokes cover (0 = none, 1 =
// about half each)...
uniform float light_strokes : hint_range(0.0, 1.0) = 0.45;
uniform float dark_strokes : hint_range(0.0, 1.0) = 0.38;
// ...and how much lighter and darker than the bark they are. Only its value
// changes, never its hue.
uniform float light_value : hint_range(0.0, 0.5) = 0.1;
uniform float dark_value : hint_range(0.0, 0.5) = 0.12;
// How crisp a stroke's edge is (0 = a hard painted edge).
uniform float stroke_softness : hint_range(0.0, 0.3) = 0.05;
// How far the strokes move the shade's edge, and how much darker the dark
// ones are in the shade.
uniform float stroke_shade : hint_range(0.0, 0.4) = 0.16;
uniform float dark_in_shade : hint_range(0.0, 1.0) = 0.18;
// The wood darkens towards its foot, this much over this many metres.
uniform float root_shade : hint_range(0.0, 0.6) = 0.2;
uniform float root_height : hint_range(0.1, 4.0) = 1.4;
group_uniforms;

group_uniforms marks;
// Short dark dashes across the wood, as on a birch: how much of the bark
// they mark (0 = none) and how much darker they are (only its value
// changes)...
uniform float marks : hint_range(0.0, 1.0) = 0.0;
uniform float mark_value : hint_range(0.0, 1.0) = 0.6;
// ...how long they run round the wood and how tall they are, and how far
// apart their rows are up it, in metres.
uniform float mark_length : hint_range(0.02, 1.0) = 0.16;
uniform float mark_height : hint_range(0.005, 0.2) = 0.03;
uniform float mark_rows : hint_range(0.03, 1.0) = 0.14;
group_uniforms;

group_uniforms crown;
// The colour the wood leans to inside the crown, where the leaves shade it,
// and how far.
uniform vec4 crown_color : source_color = vec4(0.2, 0.18, 0.22, 1.0);
uniform float crown_tint : hint_range(0.0, 1.0) = 0.12;
// Share of the sun still reaching the wood inside the crown.
uniform float crown_light : hint_range(0.0, 1.0) = 0.72;
// Metres below the crown's lowest leaves it starts.
uniform float crown_fade : hint_range(0.0, 4.0) = 0.6;
// Metres into the crown before the wood is wholly in its shade.
uniform float crown_depth : hint_range(0.1, 6.0) = 1.5;
// The wood is in the leaves' shade from this leaf depth in (1 = their core).
uniform float leaf_shade_from : hint_range(1.0, 3.0) = 1.7;
group_uniforms;

group_uniforms light;
// Where the shade begins (on the wrapped light), and how soft its edge is.
uniform float shade_edge : hint_range(0.0, 1.0) = 0.42;
uniform float shade_softness : hint_range(0.0, 0.5) = 0.06;
// Some of the sun comes round into the shade, this colour.
uniform vec4 shade_fill : source_color = vec4(0.15, 0.13, 0.19, 1.0);
// The same on wood in the open, with no crown over it (a log, a stump):
// much lighter, the sky and the grass light its shade.
uniform vec4 open_fill : source_color = vec4(0.6, 0.56, 0.64, 1.0);
uniform float light_wrap : hint_range(0.0, 1.0) = 0.35;
uniform float shadow_strength : hint_range(0.0, 1.0) = 0.62;
uniform float saturation : hint_range(0.0, 2.0) = 0.9;
uniform float highlight_soften : hint_range(0.0, 1.0) = 0.25;
uniform vec4 tint : source_color = vec4(1.0, 0.99, 0.96, 1.0);
uniform float roughness : hint_range(0.0, 1.0) = 0.95;
uniform float specular_amount : hint_range(0.0, 1.0) = 0.1;
group_uniforms;

group_uniforms rain;
// How much darker and how much more colourful the wood gets when soaked.
uniform float wet_darken : hint_range(0.0, 1.0) = 0.32;
uniform float wet_richer : hint_range(0.0, 1.0) = 0.2;
group_uniforms;

group_uniforms wind;
// Keep these equal to the leaves' material, or the limbs part from them.
uniform float wind_strength : hint_range(0.0, 0.5) = 0.12;
uniform float wind_speed : hint_range(0.0, 4.0) = 0.8;
// A crown shorter than this (in metres) sways that much less, its twigs
// with it: a bush hardly moves.
uniform float sway_height : hint_range(0.1, 10.0) = 4.0;
group_uniforms;

varying float v_crown;
varying float v_repeats;
varying float v_depth;
varying float v_height;
varying float v_sun;
varying float v_stroke;
varying float v_open;
varying float v_dark;

float hash1(vec2 cell) {
	return fract(sin(dot(cell, vec2(41.7, 289.3))) * 23421.631);
}

// Gradient noise that repeats every [period] cells along x, about -0.7..0.7.
float wrapped_noise(vec2 p, float period) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	float x0 = mod(i.x, period);
	float x1 = mod(i.x + 1.0, period);
	float a = hash1(vec2(x0, i.y)) * TAU;
	float b = hash1(vec2(x1, i.y)) * TAU;
	float c = hash1(vec2(x0, i.y + 1.0)) * TAU;
	float d = hash1(vec2(x1, i.y + 1.0)) * TAU;
	float na = dot(vec2(cos(a), sin(a)), f);
	float nb = dot(vec2(cos(b), sin(b)), f - vec2(1.0, 0.0));
	float nc = dot(vec2(cos(c), sin(c)), f - vec2(0.0, 1.0));
	float nd = dot(vec2(cos(d), sin(d)), f - vec2(1.0, 1.0));
	return mix(mix(na, nb, u.x), mix(nc, nd, u.x), u.y);
}

// How much a dash covers the bark at [uv] (in repeats round and up the
// wood, [repeats] round it), [pixel] metres per pixel. One dash at most per
// cell, cells twice mark_length wide round the wood and mark_rows tall: they
// close round it without a seam. Too small to draw, they fade.
float mark_cover(vec2 uv, float repeats, float pixel) {
	float cells_round = max(round(BARK_TILE / (mark_length * 2.0)), 1.0);
	float cell_width = BARK_TILE / cells_round;
	vec2 p = vec2(uv.x * cells_round, uv.y * BARK_TILE / mark_rows);
	vec2 cell = floor(p);
	vec2 f = fract(p);
	float column = mod(cell.x, cells_round * repeats);
	float there = step(hash1(vec2(column, cell.y)), marks);
	float size = hash1(vec2(column + 31.7, cell.y - 11.3));
	float place = hash1(vec2(column - 7.1, cell.y + 53.9));
	// Mostly short, now and then a long band.
	float half_length = mix(0.06, 0.45, size * size);
	float bold = hash1(vec2(column + 3.3, cell.y + 91.1));
	vec2 centre = vec2(mix(half_length + 0.05, 0.95 - half_length, place), mix(0.2, 0.8, fract(place * 7.31)));
	vec2 d = (f - centre) * vec2(cell_width, mark_rows);
	float thickness = mark_height * 0.5 * mix(0.5, 1.6, bold * bold);
	float gap = length(vec2(max(abs(d.x) - half_length * cell_width, 0.0), d.y)) - thickness;
	float edge = pixel * 0.75;
	float cover = 1.0 - smoothstep(-edge, edge, gap);
	return there * cover * smoothstep(0.5, 2.0, mark_height / pixel);
}

vec3 grade(vec3 colour) {
	float luma = dot(colour, vec3(0.2126, 0.7152, 0.0722));
	vec3 graded = mix(vec3(luma), colour, saturation);
	graded *= 1.0 - highlight_soften * smoothstep(0.45, 1.0, luma);
	return graded * tint.rgb;
}

void vertex() {
	v_repeats = max(UV2.x, 1.0);
	// 0: a mesh built before the depth was written.
	v_depth = UV2.y > 0.0 ? UV2.y : DEPTH_FAR;
	vec2 gradient = CUSTOM0.xy;
	v_height = gradient.y < 0.0 ? root_height : VERTEX.y;
	v_open = gradient.y > 0.0 ? 0.0 : 1.0;
	v_crown = gradient.y > 0.0 ? smoothstep(gradient.x - crown_fade, gradient.x + crown_depth, VERTEX.y) : 0.0;
	v_crown = max(v_crown, 1.0 - smoothstep(1.0, leaf_shade_from, v_depth));
	float breeze = max(toon_wind_strength, 0.0);
	if (gradient.y > 0.0 && wind_strength > 0.0 && breeze > 0.0) {
		float weight = clamp((VERTEX.y - gradient.x) / gradient.y, 0.0, 1.0);
		vec3 origin = MODEL_MATRIX[3].xyz;
		float turn = toon_wind_turn_at(origin.xz);
		vec2 direction = toon_wind_turned(toon_wind_direction, turn);
		vec3 downwind = vec3(direction.x, 0.0, direction.y);
		float gust = toon_wind_gust_turned(origin.xz, TOON_WIND_GUST_SCALE, turn);
		float phase = TIME * wind_speed + dot(origin.xz, vec2(0.37, 0.61));
		float wave = sin(phase) * 0.7 + sin(phase * 2.3 + 1.7) * 0.3;
		float bend = gust * 0.6 + wave * (0.6 + 0.6 * gust);
		float tall = clamp(gradient.y / max(sway_height, 0.001), 0.0, 1.0);
		vec3 sway = downwind * (bend * wind_strength * breeze * weight * weight * tall);
		mat3 rotation = mat3(MODEL_MATRIX);
		VERTEX += (transpose(rotation) * sway) / max(dot(rotation[0], rotation[0]), 0.0001);
	}
}

void fragment() {
	float columns = max(round(strokes_round), 1.0);
	float period = columns * v_repeats;
	vec2 p = vec2(UV.x * columns, UV.y * BARK_TILE / stroke_length);
	// The strokes sway as they run, each its own way.
	p.x += stroke_sway * wrapped_noise(vec2(p.x, p.y * 0.35) + vec2(0.0, 17.0), period);
	float n = wrapped_noise(p, period) + 0.45 * wrapped_noise(p * vec2(2.0, 1.7) + vec2(0.0, 7.3), period * 2.0);

	// Far away a stroke is a few pixels wide: the bark goes plain before it
	// shimmers.
	float pixel = max(max(fwidth(UV.x), fwidth(UV.y)) * BARK_TILE, 0.00001);
	float detail = smoothstep(3.0, 9.0, BARK_TILE / columns / pixel);

	float edge = max(fwidth(n) * 0.75, stroke_softness);
	float light_level = mix(0.75, 0.0, light_strokes);
	float dark_level = mix(0.75, 0.0, dark_strokes);
	float light = smoothstep(light_level - edge, light_level + edge, n) * detail;
	float dark = (1.0 - smoothstep(-dark_level - edge, -dark_level + edge, n)) * detail;
	float mark = marks > 0.0 ? mark_cover(UV, v_repeats, pixel) : 0.0;
	v_dark = max(dark, mark);
	v_stroke = clamp(n, -1.0, 1.0) * detail;

	vec3 colour = bark_color.rgb * (1.0 + light * light_value) * (1.0 - dark * dark_value);
	colour *= 1.0 - mark * mark_value;
	colour *= 1.0 - root_shade * (1.0 - smoothstep(0.0, root_height, v_height));

	// Inside the crown the leaves' shade takes over.
	colour = mix(colour, crown_color.rgb, v_crown * crown_tint);
	v_sun = mix(1.0, crown_light, v_crown);

	ALBEDO = toon_rain_wet_color(grade(colour), wet_darken, wet_richer);
	AO = 1.0 - v_dark * dark_in_shade;
	AO_LIGHT_AFFECT = 0.0;
	ROUGHNESS = roughness;
	SPECULAR = specular_amount;
}

void light() {
	float n_dot_l = dot(NORMAL, LIGHT);
	float wrapped = clamp((n_dot_l + light_wrap) / (1.0 + light_wrap) + v_stroke * stroke_shade, 0.0, 1.0);
	float lit = smoothstep(shade_edge - shade_softness, shade_edge + shade_softness, wrapped);
	// A sun's ATTENUATION is only its shadow, softened like the leaves'. A
	// lamp's also falls off with distance and must apply whole.
	lit *= LIGHT_IS_DIRECTIONAL ? mix(1.0, ATTENUATION, shadow_strength) : ATTENUATION;
	// The dark strokes sink in the shade.
	vec3 fill = LIGHT_IS_DIRECTIONAL ? mix(shade_fill.rgb, open_fill.rgb, v_open) * (1.0 - lit) * (1.0 - v_dark * dark_in_shade) : vec3(0.0);
	DIFFUSE_LIGHT += LIGHT_COLOR * (lit + fill) * v_sun / PI;
}
