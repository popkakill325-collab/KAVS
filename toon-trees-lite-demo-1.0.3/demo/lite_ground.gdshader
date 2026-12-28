shader_type spatial;
// The demo's ground: a soft pastel lawn in two close greens, in broad patches,
// lit with the same wrapped light as the trees.

uniform vec4 color_a : source_color = vec4(0.44, 0.67, 0.31, 1.0);
uniform vec4 color_b : source_color = vec4(0.53, 0.75, 0.36, 1.0);
uniform sampler2D patches : filter_linear_mipmap, repeat_enable;
// Pattern repeats per metre.
uniform float patch_scale = 0.004;
uniform float light_wrap : hint_range(0.0, 1.0) = 0.4;
uniform float shadow_strength : hint_range(0.0, 1.0) = 0.7;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float pattern = texture(patches, v_world.xz * patch_scale).r;
	vec3 ground = mix(color_a.rgb, color_b.rgb, smoothstep(0.38, 0.62, pattern));
	ALBEDO = ground;
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}

void light() {
	float n_dot_l = dot(NORMAL, LIGHT);
	float wrapped = clamp((n_dot_l + light_wrap) / (1.0 + light_wrap), 0.0, 1.0);
	float shadow = LIGHT_IS_DIRECTIONAL ? mix(1.0, ATTENUATION, shadow_strength) : ATTENUATION;
	DIFFUSE_LIGHT += LIGHT_COLOR * shadow * wrapped / PI;
}
