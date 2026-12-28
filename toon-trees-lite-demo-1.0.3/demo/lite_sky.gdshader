shader_type sky;
// The demo's pastel sky: a soft gradient, a sun with its glow, and puffy
// clouds in two flat tones, lit on the side facing the sun like a cel
// painting.

uniform vec3 zenith_color : source_color = vec3(0.30, 0.60, 0.88);
uniform vec3 horizon_color : source_color = vec3(0.72, 0.88, 0.94);
uniform vec3 below_color : source_color = vec3(0.70, 0.82, 0.78);
uniform float gradient_curve : hint_range(0.1, 2.0) = 0.6;
uniform vec3 sun_color : source_color = vec3(1.0, 0.96, 0.85);
uniform float sun_size : hint_range(0.0, 0.2) = 0.04;
uniform float halo_amount : hint_range(0.0, 2.0) = 0.2;
uniform sampler2D cloud_noise : filter_linear_mipmap, repeat_enable;
uniform float cloud_scale = 0.1;
uniform float cloud_cover : hint_range(0.0, 1.0) = 0.6;
uniform float cloud_edge : hint_range(0.001, 0.2) = 0.02;
uniform vec3 cloud_lit : source_color = vec3(1.0, 0.99, 0.95);
uniform vec3 cloud_shade : source_color = vec3(0.74, 0.80, 0.93);
// How far towards the sun a cloud must thin out for its edge to be lit.
uniform float cloud_light_reach = 0.05;
uniform vec2 cloud_drift = vec2(0.004, 0.0015);

float cloud_density(vec2 uv) {
	float clusters = texture(cloud_noise, uv * 0.21 + vec2(0.31, 0.67)).r;
	float puffs = texture(cloud_noise, uv).r;
	return puffs * 0.6 + clusters * 0.5 - 0.05;
}

void sky() {
	vec3 dir = EYEDIR;
	vec3 colour = mix(horizon_color, zenith_color, pow(max(dir.y, 0.0), gradient_curve));
	colour = mix(colour, below_color, smoothstep(0.0, -0.25, dir.y));
	if (LIGHT0_ENABLED) {
		float facing = max(dot(dir, LIGHT0_DIRECTION), 0.0);
		colour += sun_color * halo_amount * (pow(facing, 48.0) + 0.12 * pow(facing, 10.0));
		float disc = smoothstep(cos(sun_size), cos(sun_size * 0.85), facing);
		colour = mix(colour, sun_color * 1.6, disc);
	}
	if (dir.y > 0.0) {
		vec2 uv = dir.xz / (dir.y + 0.12) * cloud_scale + TIME * cloud_drift;
		float density = cloud_density(uv);
		// A pixel or so of edge wherever the cloud is, as crisp as the trees.
		float edge = min(max(fwidth(density) * 1.5, 0.0005), cloud_edge);
		float mask = smoothstep(cloud_cover - edge, cloud_cover + edge, density);
		mask *= smoothstep(0.0, 0.1, dir.y);
		vec2 towards_sun = normalize(LIGHT0_DIRECTION.xz + vec2(0.0001)) * cloud_light_reach;
		float lit = smoothstep(-0.015, 0.015, density - cloud_density(uv + towards_sun) + 0.03);
		vec3 cloud = mix(cloud_shade, cloud_lit, lit);
		// Low clouds melt into the haze on the horizon.
		cloud = mix(horizon_color, cloud, 0.45 + 0.55 * smoothstep(0.0, 0.3, dir.y));
		colour = mix(colour, cloud, mask);
	}
	COLOR = colour;
}
