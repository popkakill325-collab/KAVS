// The leaf shader of Toon Trees Lite, the body of toon_foliage.gdshader: what
// every card does is described at the top of that file. ToonTreeBuilder, which
// the comments name, grows the meshes in the full pack.

#include "res://addons/toon_wind/toon_wind.gdshaderinc"

// A = the cutout mask. RGB = the colour, used with use_texture_color.
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
// Off: the gradient below colours the mask. On: the texture's own colours.
uniform bool use_texture_color = false;
// How much the mask's grey (its red channel: the soft underside of a puff)
// darkens the colour. A white mask is unaffected.
uniform float mask_shading : hint_range(0.0, 1.0) = 1.0;
// Brightness of the cores seen through the gaps between cards, against the
// cards' colour: a little under 1 reads as leaves further in.
uniform float core_shade : hint_range(0.0, 1.0) = 0.85;
// A core's outline is broken into leaves (the mask, tiled at this share of
// the card size, laid on the screen round the puff's centre) over this share
// of its edge: seen against the sky its rim reads as leaves, not as the
// straight sides of a polygon. 0 = the core's plain outline.
uniform float core_rim : hint_range(0.0, 1.0) = 0.55;
uniform float core_rim_leaf : hint_range(0.2, 2.0) = 0.7;
uniform vec4 color_base : source_color = vec4(0.2, 0.45, 0.18, 1.0);
uniform vec4 color_top : source_color = vec4(0.55, 0.8, 0.3, 1.0);
// Where the gradient starts and how tall it is, for a mesh that does not
// carry its own (CUSTOM1.w = 0).
uniform float gradient_start = 0.0;
uniform float gradient_height = 1.0;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.333;
// 0 = the cards as modelled, 1 = every card faces the camera, at
// billboard_scale times its size.
uniform float billboard_blend : hint_range(0.0, 1.0) = 1.0;
uniform float billboard_scale : hint_range(0.25, 2.0) = 1.25;
// A card on the outline of its puff, seen from the camera, moves this share
// of its half size in towards the puff: its leaves stay against the leaves
// behind them instead of standing alone against the sky.
uniform float rim_tuck : hint_range(0.0, 1.0) = 0.5;
// Closer than this (metres), rim cards tuck in up to twice as far: up close a
// card is big on screen and the sky between it and its mass shows.
uniform float rim_near : hint_range(0.0, 40.0, 0.5) = 10.0;
// In a shadow map the cards face the light and move this far away from it:
// a card turned to the light and the same card turned to the camera cross
// along a line, and without the offset each would shadow half of itself
// (hard straight splits across the crown). Moving a caster along the light's
// rays leaves its shadow where it was.
uniform float shadow_self_offset : hint_range(0.0, 4.0) = 2.0;
// How dark the leaves get in a shadow (0 = they ignore shadows).
uniform float shadow_strength : hint_range(0.0, 1.0) = 0.75;
// 0 = the cards' own normals, 1 = the ellipsoid's.
uniform float normal_sphere_blend : hint_range(0.0, 1.0) = 1.0;
// 0 = a card is lit by the ellipsoid where the card is. 1 = every pixel is
// lit where the eye's ray through it meets its clump's ellipsoid: cards in
// front of each other agree there, so the light and the colour run smoothly
// from leaf to leaf across the crown, and the cards only cut its outline.
uniform float volume_shading : hint_range(0.0, 1.0) = 1.0;
// With volume_shading, how soft the glint's and the rim's edges are: they
// run across the leaves instead of round whole cards.
uniform float volume_softness : hint_range(0.0, 0.5) = 0.04;
// How much darker a thin line round each leaf of the mask is, and how wide
// (pixels): with volume_shading it is what tells the leaves apart, the same
// tone on every card. It fades out on a card under LEAF_LINE_FULL pixels.
uniform float leaf_line : hint_range(0.0, 1.0) = 0.0;
uniform float leaf_line_width : hint_range(0.5, 4.0) = 1.5;
// With volume_shading, how much of the light goes by the whole crown's
// ellipsoid rather than the clump's: the crown's side away from the sun and
// its underside darker as a whole, the clumps still round within it. It is
// what shades the crown's far side where a shadow map would (shadow_strength
// 0): a shadow's edge is a line across the leaves.
uniform float crown_light : hint_range(0.0, 1.0) = 0.5;
// Width of the whole crown's ellipsoid for its height, as the light sees it
// (crown_light, clump_edge, meshes without CUSTOM2). Narrower than the crown:
// seen from under it, its sides still turn to the sun.
uniform float canopy_squash : hint_range(0.2, 2.0) = 0.75;
// 0 = every clump shades as its own ball, as the mesh says. Above 0, only the
// clumps round the crown's outline do, over that share of its radius: inside
// it the crown shades as one volume, so a crown of clumps keeps its bumpy
// outline without a mosaic of little balls across its face.
uniform float clump_edge : hint_range(0.0, 1.0) = 0.0;
// 0 = those normals, 1 = every card faces up (flat, evenly lit crowns).
uniform float normal_up_blend : hint_range(0.0, 1.0) = 0.0;
// Colour of the light that comes through a card lit from behind.
uniform vec4 backlight_color : source_color = vec4(0.25, 0.5, 0.2, 1.0);
uniform float roughness : hint_range(0.0, 1.0) = 0.9;
uniform float specular_amount : hint_range(0.0, 1.0) = 0.05;
// Grading: grey mixed back in, the brightest leaves held down a little (a
// painted look never blows out), a tint over all of it.
uniform float saturation : hint_range(0.0, 2.0) = 0.9;
uniform float highlight_soften : hint_range(0.0, 1.0) = 0.25;
uniform vec4 tint : source_color = vec4(1.0, 0.99, 0.96, 1.0);
// How far the light wraps round the crown (0 = a hard terminator, 1 = the
// back half lit too).
uniform float light_wrap : hint_range(0.0, 1.0) = 0.5;
group_uniforms toon_steps;
// Over the smooth light, this much of three flat steps: band_dark under
// band_edges.x (the light wrapped round the crown), band_mid to
// band_edges.y, full over it. A card is in a step or not as a whole, from
// the light at its middle shifted by up to half band_jitter, so the border
// between two steps runs round leaves, never along a line. Shadows darken
// the steps softly, never as a step of their own: a shadow map's edge would
// draw straight lines across the crown.
uniform float toon_bands : hint_range(0.0, 1.0) = 1.0;
// How much a leaf turned from the eye (towards the crown's outline) goes
// further its own way: towards the full step on the sun's side, the dark one
// on the other. The step is then the leaf's slant to the sun and to the eye,
// and the crown rounds off at its outline.
uniform float step_view : hint_range(0.0, 1.0) = 0.35;
// How far down the steps a leaf goes when the other clumps hide it from the
// eye (CUSTOM3.y, which ToonTreeBuilder bakes from every side): what shows
// through a gap is never lighter than the leaves in front of it and takes
// their step or a darker one. The crown's outer clumps, hidden by nothing,
// keep their own steps.
uniform float depth_steps : hint_range(0.0, 4.0) = 1.2;
// How hidden a leaf may be before it goes down at all.
uniform float burial_from : hint_range(0.0, 0.95) = 0.25;
// How far down the steps a leaf goes when its clump faces the ground (past
// underside_from, the cosine with straight down): the crown's underside a
// dark, crisp band, each card in it as a whole.
uniform float underside_steps : hint_range(0.0, 2.0) = 0.7;
uniform float underside_from : hint_range(-1.0, 1.0) = 0.5;
// With the steps, how much of the sun behind the leaves comes through them
// (backlight_color): per pixel through the clump's volume, so it swells
// towards the side away from a low sun. A buried card lets none through,
// nor the underside.
uniform float through_strength : hint_range(0.0, 1.0) = 0.7;
uniform float band_jitter : hint_range(0.0, 0.5) = 0.07;
uniform vec2 band_edges = vec2(0.4, 0.72);
uniform float band_dark : hint_range(0.0, 1.0) = 0.3;
uniform float band_mid : hint_range(0.0, 1.0) = 0.68;
uniform float band_softness : hint_range(0.0, 0.2) = 0.02;
group_uniforms glint;
// The sun's glint: cards facing the sun more than glint_from (the cosine)
// take this much more light of this colour. Each card is lit or not as a
// whole, jittered by up to glint_jitter, so the edge goes round leaves.
uniform float glint_strength : hint_range(0.0, 2.0) = 0.9;
uniform vec4 glint_color : source_color = vec4(1.0, 0.88, 0.5, 1.0);
uniform float glint_from : hint_range(-1.0, 1.0) = 0.45;
uniform float glint_jitter : hint_range(0.0, 1.0) = 0.35;
uniform float glint_softness : hint_range(0.0, 0.3) = 0.04;
// With volume_shading, the glint is a touch on the part of the full step
// facing the sun most: past this cosine instead of glint_from.
uniform float highlight_from : hint_range(-1.0, 1.0) = 0.82;
// The rim: where the crown turns away from the eye past rim_from, this much
// light of this colour, rim_shade of it on the side away from the sun.
uniform float rim_strength : hint_range(0.0, 2.0) = 0.7;
uniform vec4 rim_color : source_color = vec4(0.9, 1.0, 0.75, 1.0);
uniform float rim_from : hint_range(0.0, 1.0) = 0.65;
uniform float rim_shade : hint_range(0.0, 1.0) = 0.35;
group_uniforms;
group_uniforms rain;
// How much darker and how much more colourful the leaves get when soaked
// (toon_rain_wet, written by the ToonRain of Toon Trees or Toon Grass). A
// soaked crown is darker and deeper, never shiny; the bark wets the same way.
uniform float wet_darken : hint_range(0.0, 1.0) = 0.2;
uniform float wet_richer : hint_range(0.0, 1.0) = 0.3;
group_uniforms;
// Sway in metres at the top of the crown in a breeze (toon_wind_strength 1),
// at this many radians per second. 0 = still.
uniform float wind_strength : hint_range(0.0, 0.5) = 0.12;
uniform float wind_speed : hint_range(0.0, 4.0) = 0.8;
// Metres each card bobs on its own, out of step with its neighbours.
uniform float leaf_flutter : hint_range(0.0, 0.1) = 0.015;
// A mass of leaves shorter than this (its gradient's height, in metres)
// sways that much less: a pile on the ground hardly moves.
uniform float sway_height : hint_range(0.1, 10.0) = 4.0;

// How far a core sits back from the eye with the steps, in its puff's radii.
const float CORE_SINK = 0.45;
// A card the other clumps hide this well from the sun casts no shadow of its
// own: theirs already falls where it would.
const float SHADOW_BURIED = 0.99;

// The single numbers travel together in an interpolator (there are only so
// many); the names below stand for them.
varying vec2 v_numbers;
varying flat vec3 v_card;
#define v_height v_numbers.x
// 1 on a core.
#define v_core v_numbers.y
// A share of glint_jitter that is the card's own (flat: the interpolation's
// last bits would come out as speckles).
#define v_card_jitter v_card.x
// How far down the steps the other clumps take a card (a core), from its
// burial (depth_steps).
#define v_card_depth v_card.y
// 1 when the eye sees it, 0 in a shadow map: a shadow only needs the
// leaves' outline.
#define v_eye v_card.z
varying vec2 v_gradient;
// Ellipsoid normal, view space.
varying vec3 v_sphere;
// The ellipsoid volume_shading traces: its centre in view space and its
// height on the tree (w), the tree's up in view space, as long as its scale
// (xyz) with the crown's centre height (w), the crown's centre in view space
// with its half height (w), and the ellipsoid's radii in the tree's metres.
varying vec4 v_vol_centre;
varying vec4 v_vol_axis;
varying vec4 v_vol_whole;
varying vec2 v_vol_radii;
// A core's puff centre (view space) and the size of its leaves on screen;
// on a card, the share of its clump's look it keeps (clump_edge).
varying vec3 v_anchor;
varying float v_leaf;
// The sphere's normal at the card's centre (view space; on a core, its own).
varying vec3 v_card_sphere;

vec3 grade(vec3 colour) {
	float luma = dot(colour, vec3(0.2126, 0.7152, 0.0722));
	vec3 graded = mix(vec3(luma), colour, saturation);
	graded *= 1.0 - highlight_soften * smoothstep(0.45, 1.0, luma);
	return graded * tint.rgb;
}

// Within GROUND_HOLD_FROM metres of the ground a card is not moved in on the
// outline (tucked()), all of it again from GROUND_HOLD_TO: there is no sky
// under a crown that comes down to the grass to stand alone against, and its lowest leaves moved up would
// bare the core along the grass, a smooth band under the leaves.
// A card fewer pixels across than LEAF_LINE_FROM draws no leaf line, one
// LEAF_LINE_FULL across all of it: far off, lines round every leaf would
// only darken the crown.
const float LEAF_LINE_FROM = 50.0;
const float LEAF_LINE_FULL = 120.0;

const float GROUND_HOLD_FROM = 0.4;
const float GROUND_HOLD_TO = 1.2;

// [middle] moved in towards the ellipsoid ([centre], [radii]) where it lies on
// the outline seen from the camera ([back]: the camera's axis in object
// space): outwards on the ellipsoid, less what points at the camera, so by
// nothing on the face turned to it and by [reach] on the outline; up to twice
// as far when nearer than rim_near ([distance] to the eye), less near the
// ground (GROUND_HOLD_FROM).
vec3 tucked(vec3 middle, vec3 centre, vec3 radii, vec3 back, float reach, float distance) {
	vec3 outwards = normalize((middle - centre) / (radii * radii));
	float near = 1.0 - smoothstep(rim_near * 0.3, rim_near, distance);
	float hold = smoothstep(GROUND_HOLD_FROM, GROUND_HOLD_TO, middle.y);
	return middle - (outwards - back * dot(outwards, back)) * reach * (1.0 + near) * hold;
}

// How far the wind moves the place [at] of the tree (object space), the
// card [card_centre] belongs to shivering on its own when [card].
vec3 sway_of(vec3 at, vec3 card_centre, bool card, vec2 gradient, mat4 model, float time) {
	float weight = clamp((at.y - gradient.x) / max(gradient.y, 0.001), 0.0, 1.0);
	float breeze = max(toon_wind_strength, 0.0);
	if (breeze <= 0.0 || !((wind_strength > 0.0 && weight > 0.0) || (leaf_flutter > 0.0 && card))) {
		return vec3(0.0);
	}
	vec3 origin = model[3].xyz;
	// The wind where the tree stands (the direction map veers it) and the
	// gust over it, the same one the grass round it bows under: it leans the
	// crown downwind and makes it sway wider.
	float turn = toon_wind_turn_at(origin.xz);
	vec2 direction = toon_wind_turned(toon_wind_direction, turn);
	vec3 downwind = vec3(direction.x, 0.0, direction.y);
	float gust = toon_wind_gust_turned(origin.xz, TOON_WIND_GUST_SCALE, turn);
	// Neighbours out of step (phase from the position), two frequencies so
	// it never reads as a metronome. The pace stays the tree's own; only
	// the reach grows with the wind.
	float phase = time * wind_speed + dot(origin.xz, vec2(0.37, 0.61));
	float wave = sin(phase) * 0.7 + sin(phase * 2.3 + 1.7) * 0.3;
	float bend = gust * 0.6 + wave * (0.6 + 0.6 * gust);
	float tall = clamp(gradient.y / max(sway_height, 0.001), 0.0, 1.0);
	vec3 sway = downwind * (bend * wind_strength * breeze * weight * weight * tall);
	if (leaf_flutter > 0.0 && card) {
		// The whole card moves as one, mostly up and down.
		float flicker = time * wind_speed * 3.7 + dot(card_centre, vec3(3.1, 5.7, 4.3));
		float shiver = sin(flicker) * 0.75 + sin(flicker * 1.9 + 0.8) * 0.25;
		sway += (vec3(0.0, 1.0, 0.0) + downwind * 0.4) * (shiver * leaf_flutter * breeze * (0.5 + gust));
	}
	// World space back to object space (inverse = transpose / scale^2).
	mat3 rotation = mat3(model);
	return (transpose(rotation) * sway) / max(dot(rotation[0], rotation[0]), 0.0001);
}

// How much of its clump's shading a place keeps under clump_edge: none
// where the whole crown's normal [whole] (view space) faces the eye, all of
// it on the crown's outline. [at] is the place, view space.
float clump_share(vec3 whole, vec3 at) {
	float facing = abs(dot(whole, normalize(-at)));
	float out_from_middle = sqrt(max(1.0 - facing * facing, 0.0));
	return smoothstep(1.0 - clump_edge, 1.0 - clump_edge * 0.4, out_from_middle);
}

// How much the other clumps hide a card from [towards] (the tree's space):
// [packed] holds four bits per side (+X, -X, +Y, -Y, +Z, -Z from the lowest,
// ToonTreeBuilder.pack_burials()), blended by how much [towards] faces each.
float burial_towards(float packed, vec3 towards) {
	uint bits = uint(max(packed, 0.0) + 0.5);
	vec3 along = towards / max(length(towards), 0.0001);
	vec3 share = along * along;
	float x = float((bits >> (along.x >= 0.0 ? 0u : 4u)) & 15u);
	float y = float((bits >> (along.y >= 0.0 ? 8u : 12u)) & 15u);
	float z = float((bits >> (along.z >= 0.0 ? 16u : 20u)) & 15u);
	return dot(share, vec3(x, y, z)) / 15.0;
}

// Where the eye's [ray] (view space, from the camera) meets an upright
// ellipsoid ([centre] in view space, [axis] the tree's up in view space as
// long as its scale, [radii] across and up in the tree's metres): the normal
// there (xyz, view space) and how high over the centre it is (w, the tree's
// metres). A ray that misses takes the outline's nearest point, so the light
// is continuous where cards stick out past the ellipsoid; from inside, the
// far side. Squashing the ellipsoid along its axis by across / up makes it a
// sphere of radius across.
vec4 volume_hit(vec3 centre, vec3 axis, vec2 radii, vec3 ray) {
	float scale = max(length(axis), 0.0001);
	vec3 u = axis / scale;
	float across = max(radii.x * scale, 0.0001);
	float squash = across / max(radii.y * scale, 0.0001) - 1.0;
	vec3 from = -centre;
	vec3 from_q = from + squash * dot(from, u) * u;
	vec3 ray_q = ray + squash * dot(ray, u) * u;
	float qa = max(dot(ray_q, ray_q), 0.0001);
	float qb = dot(from_q, ray_q);
	float qc = dot(from_q, from_q) - across * across;
	float disc = qb * qb - qa * qc;
	vec3 q;
	if (disc >= 0.0) {
		float root = sqrt(disc);
		q = from_q + max(qc > 0.0 ? (-qb - root) / qa : (-qb + root) / qa, 0.0) * ray_q;
	} else {
		q = from_q - (qb / qa) * ray_q;
		q *= across / max(length(q), 0.0001);
	}
	float along = dot(q, u);
	return vec4(normalize(q + squash * along * u), along / (1.0 + squash) / scale);
}

void vertex() {
	vec2 gradient = CUSTOM1.w > 0.0 ? CUSTOM1.zw : vec2(gradient_start, gradient_height);
	v_gradient = gradient;
	// The whole crown over the gradient, as the light sees it.
	float whole_half = max(gradient.y * 0.5, 0.001);
	vec3 light_radii = vec3(canopy_squash, 1.0, canopy_squash) * whole_half;
	// Down the steps by how hidden from the eye its middle is: the same for
	// its whole card (a core: its puff's middle).
	vec3 eye_side = transpose(mat3(MODELVIEW_MATRIX)) * -(MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz;
	float buried = clamp((burial_towards(CUSTOM3.y, eye_side) - burial_from) / max(1.0 - burial_from, 0.001), 0.0, 1.0);
	bool card = CUSTOM1.y > 0.5 && CUSTOM1.y < 1.5;
	bool core = CUSTOM1.y < -0.5;
	v_core = core ? 1.0 : 0.0;
	v_anchor = (MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz;
	v_leaf = card ? 1.0 : max(CUSTOM0.w * length(MODEL_MATRIX[0].xyz), 0.01);
	bool main_view = distance(INV_VIEW_MATRIX[3].xyz, MAIN_CAM_INV_VIEW_MATRIX[3].xyz) < 0.001
			&& dot(INV_VIEW_MATRIX[2].xyz, MAIN_CAM_INV_VIEW_MATRIX[2].xyz) > 0.9999;
	v_eye = main_view ? 1.0 : 0.0;
	// A number of the card's own (a core's: its puff's), from its centre.
	float seed = fract(sin(dot(CUSTOM0.xyz, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
	// The card's middle (moved in towards its puff on the outline) and the
	// offset of this corner, along the camera's axes in object space
	// (rotation and uniform scale: the transpose is the inverse up to a
	// scale, normalised away).
	mat3 to_object = transpose(mat3(MODEL_MATRIX));
	vec3 right = normalize(to_object * INV_VIEW_MATRIX[0].xyz);
	vec3 up = normalize(to_object * INV_VIEW_MATRIX[1].xyz);
	vec2 corner = vec2(CUSTOM0.w, CUSTOM1.x) * billboard_scale;
	vec3 middle = CUSTOM0.xyz;
	if (billboard_blend > 0.0 && card) {
		if (rim_tuck > 0.0 && CUSTOM2.w > 0.0) {
			// Outwards on the puff's ellipsoid, less what points at the camera:
			// nothing on the face turned to it, all of it on the outline.
			vec3 back = normalize(to_object * INV_VIEW_MATRIX[2].xyz);
			vec3 puff_radii = max(vec3(CUSTOM2.w, CUSTOM3.x, CUSTOM2.w), vec3(0.001));
			float distance_to_eye = length((MODELVIEW_MATRIX * vec4(middle, 1.0)).xyz);
			middle = tucked(middle, CUSTOM2.xyz, puff_radii, back, length(corner) * 0.7 * rim_tuck, distance_to_eye);
		}
		VERTEX = mix(VERTEX, middle + right * corner.x - up * corner.y, billboard_blend);
	}
	if (!main_view && shadow_self_offset > 0.0 && (card || core)) {
		// Cores too: they sit inside the cards and would shade themselves.
		vec3 away = normalize(transpose(mat3(MODEL_MATRIX)) * -INV_VIEW_MATRIX[2].xyz);
		VERTEX += away * shadow_self_offset / max(length(MODEL_MATRIX[0].xyz), 0.0001);
	}
	if (!main_view && card) {
		vec3 sunward = transpose(mat3(MODEL_MATRIX)) * INV_VIEW_MATRIX[2].xyz;
		if (burial_towards(CUSTOM3.y, sunward) >= SHADOW_BURIED) {
			VERTEX = CUSTOM0.xyz;
		}
	}
	if (core && main_view && toon_bands > 0.0 && CUSTOM2.w > 0.0) {
		// Back from the eye by a share of its puff: the cards in front cover
		// it wherever they cross it, so where it shows in another step its
		// border is a leaf's, never the straight line a card's plane cuts.
		vec3 away = normalize(transpose(mat3(MODEL_MATRIX)) * -INV_VIEW_MATRIX[2].xyz);
		VERTEX += away * CUSTOM2.w * CORE_SINK * toon_bands;
	}
	vec3 centre = vec3(0.0, gradient.x + gradient.y * 0.5, 0.0);
	vec3 radii = light_radii;
	if (CUSTOM2.w > 0.0) {
		centre = CUSTOM2.xyz;
		radii = max(vec3(CUSTOM2.w, CUSTOM3.x, CUSTOM2.w), vec3(0.001));
	}
	v_sphere = normalize((MODELVIEW_MATRIX * vec4((VERTEX - centre) / (radii * radii), 0.0)).xyz);
	v_card_sphere = v_sphere;
	v_vol_centre = vec4((MODELVIEW_MATRIX * vec4(centre, 1.0)).xyz, centre.y);
	v_vol_axis = vec4((MODELVIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz, gradient.x + whole_half);
	v_vol_whole = vec4((MODELVIEW_MATRIX * vec4(0.0, gradient.x + whole_half, 0.0, 1.0)).xyz, whole_half);
	v_vol_radii = radii.xy;
	v_card_jitter = 0.0;
	v_card_depth = 0.0;
	if (card) {
		vec3 from_centre = CUSTOM0.xyz - centre + vec3(0.0, 0.0001, 0.0);
		v_card_sphere = normalize((MODELVIEW_MATRIX * vec4(from_centre / (radii * radii), 0.0)).xyz);
		v_card_jitter = seed - 0.5;
		if (volume_shading > 0.0) {
			// Traced through the card's middle: cards that overlap there agree,
			// and the whole card takes one answer, so a step's border runs
			// round leaves and no leaf comes out on its own.
			vec3 ray = normalize((MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz);
			vec3 traced = volume_hit(v_vol_centre.xyz, v_vol_axis.xyz, v_vol_radii.xy, ray).xyz;
			if (crown_light > 0.0) {
				vec3 crown = volume_hit(v_vol_whole.xyz, v_vol_axis.xyz, vec2(canopy_squash, 1.0) * v_vol_whole.w, ray).xyz;
				traced = normalize(mix(traced, crown, crown_light));
			}
			v_card_sphere = normalize(mix(v_card_sphere, traced, volume_shading));
		}
		v_card_depth = buried;
	}
	if (clump_edge > 0.0 && CUSTOM2.w > 0.0 && (card || core)) {
		vec3 whole_centre = vec3(0.0, gradient.x + gradient.y * 0.5, 0.0);
		vec3 whole = normalize((MODELVIEW_MATRIX * vec4((VERTEX - whole_centre) / (light_radii * light_radii), 0.0)).xyz);
		v_sphere = normalize(mix(whole, v_sphere, clump_share(whole, (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz)));
		if (card) {
			// The glint and the rim go by the card's centre: one share per card.
			vec3 card_whole = normalize((MODELVIEW_MATRIX * vec4((CUSTOM0.xyz - whole_centre + vec3(0.0, 0.0001, 0.0)) / (light_radii * light_radii), 0.0)).xyz);
			float share = clump_share(card_whole, (MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz);
			v_card_sphere = normalize(mix(card_whole, v_card_sphere, share));
			v_leaf = share;
		} else {
			v_card_sphere = v_sphere;
		}
	}
	if (core && CUSTOM2.w > 0.0 && toon_bands > 0.0) {
		// A core is no leaf: it takes one step as a whole, by its puff's place
		// on the crown, so no step's border runs across it. The cards round it
		// draw the borders.
		vec3 crown_centre = vec3(0.0, gradient.x + gradient.y * 0.5, 0.0);
		v_card_sphere = normalize((MODELVIEW_MATRIX * vec4((CUSTOM2.xyz - crown_centre + vec3(0.0, 0.0001, 0.0)) / (light_radii * light_radii), 0.0)).xyz);
		// Buried a little more than its cards: it shows through their gaps
		// no lighter than they are.
		v_card_depth = buried;
	}
	v_height = VERTEX.y;
	VERTEX += sway_of(VERTEX, CUSTOM0.xyz, card, gradient, MODEL_MATRIX, TIME);
}

void fragment() {
	vec4 mask = v_core > 0.5 ? vec4(vec3(core_shade), 1.0) : texture(albedo_texture, UV);
	// A shadow map keeps a core whole: from the sun the cards round it draw
	// the outline.
	if (v_core > 0.5 && core_rim > 0.0 && v_eye > 0.5) {
		// Where the core turns away from the eye, keep only what lies under
		// a leaf of the pattern. The pattern sits on a plane through the
		// puff's centre facing the camera, so the front and the back of the
		// core agree at each pixel and the leaves turn with the cards.
		float edge = smoothstep(1.0 - core_rim, 1.0, 1.0 - abs(dot(normalize(NORMAL), VIEW))) * 0.95;
		vec2 on_plane = VERTEX.xy * (v_anchor.z / min(VERTEX.z, -0.001)) - v_anchor.xy;
		vec2 p = on_plane / (v_leaf * core_rim_leaf);
		// Two grids at an angle, so the leaves never line up along the rim.
		vec2 q = mat2(vec2(0.79, 0.61), vec2(-0.61, 0.79)) * p * 1.37 + vec2(0.31, 0.57);
		float leafy = max(texture(albedo_texture, p + vec2(0.5)).a, texture(albedo_texture, q).a);
		mask.a = clamp(leafy - edge + alpha_cutoff, 0.0, 1.0);
	}
	vec3 up = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	// The light's normal and the gradient's height, traced (volume_shading):
	// the same for every card at this pixel.
	vec3 sphere = normalize(v_sphere);
	float height = v_height;
	if (volume_shading > 0.0) {
		vec3 ray = normalize(VERTEX);
		vec4 hit = volume_hit(v_vol_centre.xyz, v_vol_axis.xyz, v_vol_radii.xy, ray);
		vec3 traced = hit.xyz;
		float traced_height = v_vol_centre.w + hit.w;
		if (clump_edge > 0.0) {
			vec4 whole = volume_hit(v_vol_whole.xyz, v_vol_axis.xyz, vec2(canopy_squash, 1.0) * v_vol_whole.w, ray);
			float share = clump_share(whole.xyz, VERTEX);
			traced = normalize(mix(whole.xyz, traced, share));
			traced_height = mix(v_vol_axis.w + whole.w, traced_height, share);
		}
		if (crown_light > 0.0) {
			vec4 crown = volume_hit(v_vol_whole.xyz, v_vol_axis.xyz, vec2(canopy_squash, 1.0) * v_vol_whole.w, ray);
			traced = normalize(mix(traced, crown.xyz, crown_light));
		}
		sphere = normalize(mix(sphere, traced, volume_shading));
		height = mix(height, traced_height, volume_shading);
	}
	float t = clamp((height - v_gradient.x) / max(v_gradient.y, 0.001), 0.0, 1.0);
	vec3 colour = mask.rgb;
	if (!use_texture_color || v_core > 0.5) {
		// Inside the crown a card under clump_edge drops its own shading too:
		// cards that overlap there come out the same colour, one volume.
		// Traced, a card's own shading (and a core's) is a step at its
		// outline wherever it overlaps another: it fades with
		// volume_shading, and only the leaf lines tell the leaves apart.
		float own = 1.0 - volume_shading;
		colour = mix(color_base.rgb, color_top.rgb, t) * mix(1.0, mask.r, (v_core > 0.5 ? 1.0 : mask_shading * v_leaf) * own);
	}
	if (leaf_line > 0.0 && v_core < 0.5) {
		// leaf_line_width pixels in from the edge of the mask's leaves, while
		// a card is big enough on screen for its leaves to be told apart.
		float inside = (mask.a - alpha_cutoff) / max(fwidth(mask.a), 0.0001);
		float card_pixels = 1.0 / max(max(fwidth(UV.x), fwidth(UV.y)), 0.0001);
		float line = (1.0 - smoothstep(0.0, leaf_line_width, inside)) * smoothstep(LEAF_LINE_FROM, LEAF_LINE_FULL, card_pixels);
		colour *= 1.0 - leaf_line * line;
	}
	ALBEDO = toon_rain_wet_color(grade(colour), wet_darken, wet_richer);
	vec3 facing = FRONT_FACING ? NORMAL : -NORMAL;
	facing = normalize(mix(facing, sphere, normal_sphere_blend));
	NORMAL = normalize(mix(facing, up, normal_up_blend));
	ROUGHNESS = roughness;
	SPECULAR = specular_amount;
	ALPHA = mask.a;
	ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
}

void light() {
	float n_dot_l = dot(NORMAL, LIGHT);
	float wrapped = clamp((n_dot_l + light_wrap) / (1.0 + light_wrap), 0.0, 1.0);
	// A sun's ATTENUATION is only its shadow, softened here. A lamp's also
	// falls off with distance and must apply whole, or it would light every
	// leaf of its screen tile however far.
	float shadow = LIGHT_IS_DIRECTIONAL ? mix(1.0, ATTENUATION, shadow_strength) : ATTENUATION;
	float lit = shadow * wrapped;
	float top = 1.0;
	float under = 0.0;
	if (toon_bands > 0.0) {
		float s = band_softness;
		float to_sun = dot(v_card_sphere, LIGHT);
		float turned_away = 1.0 - clamp(dot(v_card_sphere, VIEW), 0.0, 1.0);
		float slant = to_sun + step_view * turned_away * clamp(to_sun * 3.0, -1.0, 1.0) - depth_steps * v_card_depth;
		float downward = -(mat3(INV_VIEW_MATRIX) * v_card_sphere).y;
		under = smoothstep(underside_from, underside_from + 0.3, downward);
		slant -= underside_steps * under;
		float card_wrapped = clamp((slant + v_card_jitter * band_jitter + light_wrap) / (1.0 + light_wrap), 0.0, 1.0);
		float stepped = mix(band_dark, band_mid, smoothstep(band_edges.x - s, band_edges.x + s, card_wrapped));
		top = smoothstep(band_edges.y - s, band_edges.y + s, card_wrapped);
		stepped = mix(stepped, 1.0, top);
		lit = mix(lit, stepped * shadow, toon_bands);
		top = mix(1.0, top, toon_bands);
	}
	DIFFUSE_LIGHT += LIGHT_COLOR * lit / PI;
	// Sun behind the card: some of it comes through, tinted.
	float through = clamp(-n_dot_l, 0.0, 1.0);
	if (toon_bands > 0.0) {
		// Nothing comes through the crown's underside: it stays dark.
		float s = band_softness;
		float open = (1.0 - smoothstep(0.5 - s, 0.5 + s, v_card_depth)) * (1.0 - under);
		through *= mix(1.0, through_strength * open, toon_bands);
	}
	DIFFUSE_LIGHT += LIGHT_COLOR * shadow * through * backlight_color.rgb / PI;
	// The glint and the rim go by the card's normal, not the pixel's, a
	// card lit or not as a whole: their edges run round leaves.
	vec3 card = normalize(mix(NORMAL, v_card_sphere, mix(normal_sphere_blend, 1.0, volume_shading)));
	float card_l = dot(card, LIGHT);
	float jitter = v_card_jitter * mix(glint_jitter, band_jitter, volume_shading);
	float soft = mix(glint_softness, volume_softness, volume_shading);
	float from = mix(glint_from, highlight_from, volume_shading);
	// A core takes no glint nor rim with the steps: its one normal would
	// light it all at once.
	float leafy = v_core > 0.5 ? 1.0 - toon_bands : 1.0;
	float glint = smoothstep(from - soft, from + soft, card_l + jitter) * top * leafy;
	// A shadow puts the glint out (a lamp's falloff too).
	DIFFUSE_LIGHT += LIGHT_COLOR * glint * shadow * glint_color.rgb * glint_strength / PI;
	float turned = 1.0 - abs(dot(card, VIEW));
	float rim = smoothstep(rim_from - soft, rim_from + soft, turned + jitter * 0.5);
	rim *= mix(rim_shade, 1.0, smoothstep(-0.3, 0.3, card_l)) * leafy;
	DIFFUSE_LIGHT += LIGHT_COLOR * rim * shadow * rim_color.rgb * rim_strength / PI;
}
