// The painted look every Toon surface shares (rock, moss, snow, bark,
// leaves): a surface is many flat zones of close tones with crisp edges,
// smaller zones inside bigger ones, and the light steps in a few flat values
// whose edges follow the same shapes. Everything is measured in metres on the
// surface ([at]) and fades to its average before it is a few pixels wide
// ([pixel_m], metres per pixel), so nothing shimmers far away. No fwidth()
// in here: the edges are anti-aliased from the noise's own slope.

// Three numbers -1..1 for a lattice point.
vec3 toon_paint_hash(vec3 p) {
	p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
	return -1.0 + 2.0 * fract(sin(p) * 43758.5453123);
}

// Gradient noise at [p], about -0.8..0.8 (x), with its slope (yzw).
vec4 toon_paint_noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	vec3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	vec3 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
	vec3 ga = toon_paint_hash(i);
	vec3 gb = toon_paint_hash(i + vec3(1.0, 0.0, 0.0));
	vec3 gc = toon_paint_hash(i + vec3(0.0, 1.0, 0.0));
	vec3 gd = toon_paint_hash(i + vec3(1.0, 1.0, 0.0));
	vec3 ge = toon_paint_hash(i + vec3(0.0, 0.0, 1.0));
	vec3 gf = toon_paint_hash(i + vec3(1.0, 0.0, 1.0));
	vec3 gg = toon_paint_hash(i + vec3(0.0, 1.0, 1.0));
	vec3 gh = toon_paint_hash(i + vec3(1.0, 1.0, 1.0));
	float va = dot(ga, f);
	float vb = dot(gb, f - vec3(1.0, 0.0, 0.0));
	float vc = dot(gc, f - vec3(0.0, 1.0, 0.0));
	float vd = dot(gd, f - vec3(1.0, 1.0, 0.0));
	float ve = dot(ge, f - vec3(0.0, 0.0, 1.0));
	float vf = dot(gf, f - vec3(1.0, 0.0, 1.0));
	float vg = dot(gg, f - vec3(0.0, 1.0, 1.0));
	float vh = dot(gh, f - vec3(1.0, 1.0, 1.0));
	float value = va + u.x * (vb - va) + u.y * (vc - va) + u.z * (ve - va) + u.x * u.y * (va - vb - vc + vd) + u.y * u.z * (va - vc - ve + vg) + u.z * u.x * (va - vb - ve + vf) + u.x * u.y * u.z * (-va + vb + vc - vd + ve - vf - vg + vh);
	vec3 slope = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.z * (ge - ga) + u.x * u.y * (ga - gb - gc + gd) + u.y * u.z * (ga - gc - ge + gg) + u.z * u.x * (ga - gb - ge + gf) + u.x * u.y * u.z * (-ga + gb + gc - gd + ge - gf - gg + gh);
	slope += du * (vec3(vb - va, vc - va, ve - va) + u.yzx * vec3(va - vb - vc + vd, va - vc - ve + vg, va - vb - ve + vf) + u.zxy * vec3(va - vb - ve + vf, va - vb - vc + vd, va - vc - ve + vg) + u.yzx * u.zxy * (-va + vb + vc - vd + ve - vf - vg + vh));
	return vec4(value, slope);
}

// How much of a detail [size] metres across still shows at [pixel_m]: all
// of it from 4 pixels, none under 1.5.
float toon_paint_shows(float size, float pixel_m) {
	return smoothstep(1.5, 4.0, size / max(pixel_m, 0.000001));
}

// The painted tone field at [at]: zones [size] metres across, with zones
// [nested] as big inside them, and those again inside (three sizes, each one
// weighing [falloff] of the one before), their outlines bent by a slower
// noise ([wander] of a zone) so none is a plain blob. About -1..1 (x), with
// its slope per metre (yzw).
vec4 toon_paint_field(vec3 at, float size, float nested, float falloff, float wander, float pixel_m) {
	size = max(size, 0.001);
	vec4 bend = toon_paint_noise(at / (size * 2.3) + vec3(4.7, 1.3, 8.2));
	vec4 bend_b = toon_paint_noise(at / (size * 2.3) + vec3(9.1, 6.6, 0.4));
	vec3 bent = at + vec3(bend.x, bend_b.x, bend.x - bend_b.x) * size * wander;
	vec4 field = vec4(0.0);
	float weight = 1.0;
	float total = 0.0;
	float scale = size;
	for (int i = 0; i < 3; i++) {
		float shows = toon_paint_shows(scale, pixel_m);
		vec4 n = toon_paint_noise(bent / scale + vec3(float(i) * 5.3 + 1.1, float(i) * 2.9 + 7.4, float(i) * 8.1 + 3.6));
		field += vec4(n.x, n.yzw / scale) * weight * shows;
		total += weight;
		weight *= falloff;
		scale *= nested;
	}
	return field / max(total, 0.0001) * 1.6;
}

// The brush dab [at] falls in. The surface is cut into flat polygons about
// [size] metres across (a 3D Voronoi pattern, as a crystallize filter
// makes); each takes the colour found at its own centre, so a zone's edge
// runs along polygon sides. Each dab has a weight that makes it bigger or
// smaller than its neighbours ([variety] 0..1, the sides stay straight).
// Gives that centre ([own], metres), the next dab's centre ([next]), how
// much of the next to mix in ([mix_next]: half on their shared side, none a
// pixel in) and one number 0..1 per dab ([numbers]: own, next). Far away the
// dabs fade to [at] itself.
void toon_paint_dabs(vec3 at, float size, float variety, float pixel_m, out vec3 own, out vec3 next, out float mix_next, out vec2 numbers) {
	size = max(size, 0.001);
	vec3 p = at / size;
	vec3 base = floor(p);
	float first = 1e9;
	float second = 1e9;
	vec3 a = p;
	vec3 b = p;
	float number_a = 0.0;
	float number_b = 0.0;
	for (int z = -1; z <= 1; z++) {
		for (int y = -1; y <= 1; y++) {
			for (int x = -1; x <= 1; x++) {
				vec3 cell = base + vec3(float(x), float(y), float(z));
				vec3 h = toon_paint_hash(cell);
				vec3 seed = cell + 0.5 + 0.4 * h;
				vec3 d = seed - p;
				float number = fract(h.x * 13.17 + h.y * 7.31 + h.z * 3.77);
				// The weight: a heavier dab reaches further.
				float score = dot(d, d) - variety * 0.45 * fract(number * 5.71 + 0.13);
				if (score < first) {
					second = first;
					b = a;
					number_b = number_a;
					first = score;
					a = seed;
					number_a = number;
				} else if (score < second) {
					second = score;
					b = seed;
					number_b = number;
				}
			}
		}
	}
	// How far the point lies from the side its dab shares with the next, in
	// metres: the two scores differ by twice that times the gap between the
	// centres.
	float side_m = (second - first) / max(2.0 * length(b - a), 0.0001) * size;
	float shows = toon_paint_shows(size, pixel_m);
	own = mix(at, a * size, shows);
	next = mix(at, b * size, shows);
	mix_next = 0.5 * (1.0 - clamp(side_m / max(pixel_m, 0.000001), 0.0, 1.0)) * shows;
	numbers = vec2(number_a, number_b);
}

// [value] cut into flat steps [step] apart (a posterise), each edge
// anti-aliased over [edge_m] metres given the value's [slope] per metre and
// [pixel_m]: crisp at any distance, never a stair of pixels.
float toon_paint_steps(float value, float step, float slope, float pixel_m) {
	step = max(step, 0.0001);
	float x = value / step;
	float aa = clamp(slope * pixel_m / step, 0.0001, 1.0);
	return (floor(x) + smoothstep(1.0 - aa, 1.0, fract(x))) * step;
}

// A brush's marks at [at]: long thin streaks [size] metres across, [stretch]
// times as long, laid one way here and another way there (the way changes
// over zones twelve marks wide). About -1..1; it fades to 0 before a mark is
// a few pixels wide.
float toon_paint_strokes(vec3 at, float size, float stretch, float pixel_m) {
	size = max(size, 0.001);
	float squash = 1.0 - 1.0 / max(stretch, 1.0);
	vec3 way_a = vec3(0.79, 0.35, 0.5);
	vec3 way_b = vec3(-0.3, 0.6, 0.74);
	vec3 qa = at - way_a * dot(at, way_a) * squash;
	vec3 qb = at - way_b * dot(at, way_b) * squash;
	float shows = toon_paint_shows(size, pixel_m);
	float fine = toon_paint_shows(size * 0.4, pixel_m);
	float a = toon_paint_noise(qa / size + vec3(3.3, 1.1, 9.4)).x + 0.5 * toon_paint_noise(qa / (size * 0.4) + vec3(6.2, 4.8, 2.2)).x * fine;
	float b = toon_paint_noise(qb / size + vec3(8.6, 5.2, 0.3)).x + 0.5 * toon_paint_noise(qb / (size * 0.4) + vec3(1.7, 9.1, 7.5)).x * fine;
	float which = smoothstep(-0.25, 0.25, toon_paint_noise(at / (size * 12.0) + vec3(4.4, 0.6, 2.9)).x);
	return mix(a, b, which) * 1.1 * shows;
}

// [value] cut into tones [step] apart, the passage from one to the next
// [blend] of a step wide (0 = a crisp edge, 1 = no steps at all), moved by
// [stroke] (-1..1) so brush marks show in it; anti-aliased from [slope] per
// metre and [pixel_m] when it is narrow.
float toon_paint_blend_steps(float value, float step, float blend, float stroke, float slope, float pixel_m) {
	step = max(step, 0.0001);
	float half_w = max(clamp(blend, 0.0, 1.0) * 0.5, clamp(slope * pixel_m / step, 0.0005, 0.5));
	float x = value / step + stroke * half_w;
	return (floor(x) + smoothstep(0.5 - half_w, 0.5 + half_w, fract(x))) * step;
}

// The canvas's grain at [at]: small uneven bumps [size] metres apart, with
// [weave] 0..1 of a regular weave in them (1 = a woven cloth) and
// [stipple] 0..1 of round dots at random places, about -1..1. Bumps
// show down to two pixels wide (the grain is meant to be seen at that size)
// and fade out under one.
// Round dots of several sizes at random places [size] metres apart, with no
// grid in them: a bump field, about -1..1, that a threshold cuts into dots.
float toon_paint_stipple(vec3 at, float size) {
	vec3 q = at / max(size, 0.0005);
	vec3 base = floor(q);
	float nearest = 1e9;
	float number = 0.0;
	for (int z = -1; z <= 1; z++) {
		for (int y = -1; y <= 1; y++) {
			for (int x = -1; x <= 1; x++) {
				vec3 cell = base + vec3(float(x), float(y), float(z));
				vec3 h = toon_paint_hash(cell);
				float d = length(cell + 0.5 + 0.45 * h - q);
				if (d < nearest) {
					nearest = d;
					number = h.x;
				}
			}
		}
	}
	return clamp((0.42 + 0.1 * number - nearest) * 3.2, -1.0, 1.0);
}

float toon_paint_canvas(vec3 at, float size, float weave_share, float stipple_share, float pixel_m) {
	float shows = smoothstep(1.0, 2.5, size / max(pixel_m, 0.000001));
	if (shows <= 0.0) {
		return 0.0;
	}
	vec3 q = at / max(size, 0.0005);
	vec4 n = toon_paint_noise(q * 0.31 + vec3(3.1, 7.2, 1.4));
	vec3 w = (q + n.yzw * 0.35) * 6.2832;
	float weave = (sin(w.x) + sin(w.y) + sin(w.z)) * 0.6;
	float uneven = toon_paint_noise(q * 0.9 + vec3(8.4, 2.6, 5.9)).x * 0.9 + toon_paint_noise(q * 2.3 + vec3(1.6, 5.3, 9.2)).x * 0.45;
	// Not named grain: a shader that includes this may have a uniform so named.
	float bumps = mix(uneven, weave, weave_share);
	if (stipple_share > 0.0) {
		bumps = mix(bumps, toon_paint_stipple(at, size), stipple_share);
	}
	return clamp(bumps, -1.0, 1.0) * shows;
}

// Brush strokes. The surface (its normal [normal]) is cut into cells
// [size] metres across, and a stroke starts in [share] of them: from a third
// as long to about 1.4 cells and [stretch] times narrower, laid along a way
// that turns slowly over the surface and a little from one stroke to the
// next ([lean], a direction in the same space, pulls that way towards it as
// much as its length), the strokes one over the other in no order. A stroke
// ends round and is a little narrower at one end. Its edge is no line: over
// [soft] of a cell it is ragged, in round lobes (a soft round brush,
// [bristles] 0) or in strands along its bristles (a stiff one, [bristles] 1),
// and bitten by the canvas's grain there ([canvas], how much it bites
// already in), by [grain] 0..1; [feather] 0..1 of that width is a soft
// passage, the rest crisp dots. Gives how much the top stroke covers [at],
// with its centre (xyz, metres) and a number 0..1 (w) in [top]; the stroke
// under it in [under] (w < 0: none); the top stroke's streaks there and its
// tone along it (about -1..1) in [streak]. Strokes fade out before they are a
// few pixels wide.
float toon_paint_brush(vec3 at, vec3 normal, float size, float stretch, float share, float bristles, float soft, float grain, float feather, float canvas, vec3 lean, float pixel_m, out vec4 top, out vec4 under, out float streak) {
	size = max(size, 0.001);
	top = vec4(at, 0.5);
	under = vec4(at, -1.0);
	streak = 0.0;
	float shows = toon_paint_shows(size, pixel_m);
	if (shows <= 0.0) {
		return 0.0;
	}
	vec3 p = at / size;
	vec3 n = normalize(normal);
	// The way: a slow field laid flat on the surface.
	vec3 field = vec3(toon_paint_noise(p * 0.3 + vec3(1.3, 7.7, 4.2)).x, toon_paint_noise(p * 0.3 + vec3(8.1, 2.6, 5.5)).x, toon_paint_noise(p * 0.3 + vec3(3.9, 6.4, 9.8)).x) + vec3(0.31, 0.12, -0.2) + lean;
	vec3 way = field - n * dot(field, n);
	way = dot(way, way) > 0.000001 ? normalize(way) : normalize(cross(n, vec3(0.37, 0.81, 0.45)));
	vec3 across_way = cross(n, way);
	vec3 base = floor(p);
	float top_rank = -1.0;
	float top_cover = 0.0;
	float under_rank = -1.0;
	float edge = max(pixel_m / size, 0.0001);
	float band = max(soft, edge);
	float crisp = max(edge, band * feather);
	float fine_shows = smoothstep(1.0, 2.5, size * 0.06 / max(pixel_m, 0.000001));
	for (int z = -1; z <= 1; z++) {
		for (int y = -1; y <= 1; y++) {
			for (int x = -1; x <= 1; x++) {
				vec3 cell = base + vec3(float(x), float(y), float(z));
				vec3 h = toon_paint_hash(cell);
				vec3 r = fract(h * vec3(13.17, 7.31, 3.77) + h.yzx * vec3(5.13, 9.71, 2.39) + 0.5);
				vec3 r2 = fract(r.yzx * 17.3 + r.zxy * 3.1);
				if (r2.x > share) {
					continue;
				}
				vec3 seed = cell + 0.5 + 0.4 * h;
				vec3 d = p - seed;
				// A stroke reaches at most a cell from its seed (with its ragged
				// edge), so the cells round the point's own always hold it.
				float half_len = 0.72 * (0.35 + 0.65 * r.x);
				float half_wide = min(half_len / max(stretch, 1.0) * (0.8 + 0.4 * r.y), 0.42);
				// How far off the surface the seed lies narrows its slice.
				float off = dot(d, n);
				float wide2 = half_wide * half_wide - off * off;
				if (wide2 <= 0.0) {
					continue;
				}
				float turn = (r.z - 0.5) * 0.9;
				vec3 along_way = cos(turn) * way + sin(turn) * across_way;
				vec3 side_way = cos(turn) * across_way - sin(turn) * way;
				float along = dot(d, along_way);
				float across = dot(d, side_way);
				float wide = sqrt(wide2) * (1.0 - 0.3 * smoothstep(-half_len, half_len, along));
				if (abs(along) > half_len + 0.2 || abs(across) > wide + 0.2) {
					continue;
				}
				float b = toon_paint_noise(vec3(across / half_wide * 2.5, along / half_len * 0.35, r2.y * 31.0)).x + 0.5 * toon_paint_noise(vec3(across / half_wide * 7.0, along / half_len * 0.8, r2.z * 29.0)).x;
				float fray = b * bristles;
				float round_r = 0.6 * wide;
				vec2 q = vec2(abs(across) - (wide - round_r) - fray * half_wide * 0.4, abs(along) - (half_len - round_r) - fray * half_len * 0.3);
				float inside = round_r - (length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0));
				// Round lobes or fine streaks along the bristles break the edge.
				float rag = (toon_paint_noise(p * 4.0 + r2 * 7.0).x + 0.5 * toon_paint_noise(p * 9.0 + r * 5.0).x) * fine_shows;
				float fine = (toon_paint_noise(vec3(across / half_wide * 9.0, along / half_len * 1.2, r2.z * 17.0 + 3.1)).x + 0.5 * toon_paint_noise(vec3(across / half_wide * 21.0, along / half_len * 2.5, r2.y * 13.0 + 7.7)).x) * fine_shows;
				float cover = smoothstep(-crisp, crisp, inside + (mix(rag, fine * 0.7, bristles) + canvas) * grain * band * 1.3);
				if (cover <= 0.0) {
					continue;
				}
				float rank = r2.y;
				float number = fract(r.x * 7.7 + r.y * 3.3 + r.z * 1.9);
				if (rank > top_rank) {
					if (top_cover >= 0.5 && top_rank > under_rank) {
						under = top;
						under_rank = top_rank;
					}
					top = vec4(seed * size, number);
					top_rank = rank;
					top_cover = cover;
					streak = 0.5 * b + 0.7 * fine + 0.5 * along / half_len;
				} else if (cover >= 0.5 && rank > under_rank) {
					under = vec4(seed * size, number);
					under_rank = rank;
				}
			}
		}
	}
	return top_cover * shows;
}

// Fine blades standing out of a surface (moss, short grass), seen from
// above: in cells [size] metres apart, [share] 0..1 of them hold a tuft of
// three blades fanned from one root, each up to [len] cells long and [width]
// of a cell wide at its root, narrowing to a point and bending a little.
// They run along a slow field on the surface pulled towards [lean]. A root
// takes only where [inside] + dot([inside_slope], root - at) > 0 (how far
// inside a patch's edge the root lies, from that distance and its slope per
// metre at [at]), so the blades at a patch's edge stand out past it. Gives
// how much a blade covers [at], with the blade's root (xyz, metres) and a
// number 0..1 (w) in [blade]. Blades fade out before they are two pixels
// wide, and the loop is skipped then.
float toon_paint_blades(vec3 at, vec3 normal, float size, float share, float len, float width, vec3 lean, float inside, vec3 inside_slope, float pixel_m, out vec4 blade) {
	size = max(size, 0.001);
	blade = vec4(at, 0.5);
	float shows = smoothstep(1.0, 2.5, width * size / max(pixel_m, 0.000001));
	if (shows <= 0.0 || share <= 0.0) {
		return 0.0;
	}
	vec3 p = at / size;
	vec3 n = normalize(normal);
	vec3 field = vec3(toon_paint_noise(p * 0.25 + vec3(6.3, 1.9, 4.4)).x, toon_paint_noise(p * 0.25 + vec3(2.7, 8.5, 0.6)).x, toon_paint_noise(p * 0.25 + vec3(9.2, 4.8, 7.1)).x) + lean;
	vec3 way = field - n * dot(field, n);
	way = dot(way, way) > 0.000001 ? normalize(way) : normalize(cross(n, vec3(0.37, 0.81, 0.45)));
	vec3 side = cross(n, way);
	vec3 base = floor(p);
	float edge = max(pixel_m / size, 0.0001);
	float best = 0.0;
	float best_rank = -1.0;
	for (int z = -1; z <= 1; z++) {
		for (int y = -1; y <= 1; y++) {
			for (int x = -1; x <= 1; x++) {
				vec3 cell = base + vec3(float(x), float(y), float(z));
				vec3 h = toon_paint_hash(cell + vec3(3.7, 1.1, 5.9));
				vec3 r = fract(h * vec3(11.3, 5.7, 3.1) + h.zxy * vec3(7.9, 2.3, 9.4) + 0.31);
				if (r.x > share) {
					continue;
				}
				vec3 d = p - (cell + 0.5 + 0.45 * h);
				// Only roots in a slab one cell thick round the surface, so
				// there is about one per cell of surface.
				float off = dot(d, n);
				if (abs(off) > 0.5) {
					continue;
				}
				vec3 flat_d = d - n * off;
				if (inside - dot(inside_slope, flat_d) * size <= 0.0) {
					continue;
				}
				float turn = (r.y - 0.5) * 1.4;
				for (int b = 0; b < 3; b++) {
					float fan = turn + float(b - 1) * 0.6;
					float l = len * (b == 1 ? 1.0 : 0.6 + 0.25 * r.z);
					vec3 dir = cos(fan) * way + sin(fan) * side;
					vec3 dir_side = cos(fan) * side - sin(fan) * way;
					float along = dot(flat_d, dir);
					if (along < 0.0 || along > l) {
						continue;
					}
					float t = along / l;
					float across = dot(flat_d, dir_side) - (r.z - 0.5) * 0.5 * l * t * t;
					float c = clamp((width * 0.5 * (1.0 - t) - abs(across)) / edge + 0.5, 0.0, 1.0);
					float rank = fract(r.y * 13.7 + r.z * 5.3 + float(b) * 0.37);
					if (c > best + 0.01 || (c > 0.0 && c >= best - 0.01 && rank > best_rank)) {
						best = c;
						best_rank = rank;
						blade = vec4((cell + 0.5 + 0.45 * h) * size, rank);
					}
				}
			}
		}
	}
	return best * shows;
}

// Small crisp spots (lichen, flecks): [share] of the surface (0..0.3) in
// spots about [size] metres across, outlined irregularly. 0..1.
float toon_paint_spots(vec3 at, float size, float share, float pixel_m) {
	if (share <= 0.0) {
		return 0.0;
	}
	size = max(size, 0.001);
	vec4 n = toon_paint_noise(at / size + vec3(2.2, 8.4, 5.1));
	vec4 m = toon_paint_noise(at / (size * 0.5) + vec3(7.7, 0.9, 3.3));
	float v = n.x + 0.2 * m.x;
	float slope = length(n.yzw / size + 0.2 * m.yzw / (size * 0.5));
	// The noise spreads as measured for the snow's holes: 1 % of it above
	// 0.49, 30 % above 0.11.
	float threshold = 0.55 - 0.45 * sqrt(clamp(share / 0.3, 0.0, 1.0));
	float aa = max(slope * pixel_m, 0.0001);
	return smoothstep(threshold - aa, threshold + aa, v) * toon_paint_shows(size * 0.4, pixel_m);
}

// Tiny specks, lighter (+) and darker (-), [size] metres across, in [share]
// of the surface each (0..0.3): the fine grain a painted stone keeps inside
// its strokes. About -1..1.
float toon_paint_speckle(vec3 at, float size, float share, float pixel_m) {
	return toon_paint_spots(at + vec3(4.1, 9.7, 2.3), size, share, pixel_m) - toon_paint_spots(at + vec3(8.8, 1.2, 6.6), size, share, pixel_m);
}

// The light a painted surface takes from the sun: [facing] 0..1 (how square
// it faces the light, already wrapped), moved by [paint] (the tone field,
// times how far it moves the edges) so the steps follow the zones, cut into
// [steps] flat values from [low] (the shade) up to 1, each edge [softness]
// wide: with 4 steps, under a quarter is shade, past three quarters full light.
float toon_paint_light(float facing, float paint, float steps, float low, float softness) {
	steps = max(steps, 2.0);
	float x = clamp(facing + paint, 0.0, 1.0) * steps;
	float stepped = floor(x) + smoothstep(1.0 - max(softness * steps, 0.001), 1.0, fract(x));
	return mix(low, 1.0, clamp(stepped / (steps - 1.0), 0.0, 1.0));
}
