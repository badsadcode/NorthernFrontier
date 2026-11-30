// Terrain: albedo baked per vertex on the CPU (grass/rock/dirt/region tint), seasons and snow added here.
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;   // global snow cover (season + weather)
uniform float snow_line = 9999.0;                         // altitude above which snow stays (summer peaks)
uniform vec3 grass_tint : source_color = vec3(1.0);         // season tint for grassy areas
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform sampler2D detail_tex : filter_linear_mipmap, repeat_enable;

varying vec3 wpos;
varying vec3 wnrm;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 base = COLOR.rgb;
	float grassy = COLOR.a;
	base = mix(base, base * grass_tint, grassy);
	float d1 = texture(detail_tex, wpos.xz * 0.11).r;
	float d2 = texture(detail_tex, wpos.xz * 0.013).r;
	base *= 0.82 + 0.3 * d1 * (0.6 + 0.8 * d2);
	float flatness = smoothstep(0.55, 0.85, wnrm.y);
	float alt = smoothstep(snow_line, snow_line + 80.0, wpos.y);
	float cover = clamp(max(snow_amount, alt) * 1.25 - 0.25 + (d2 - 0.5) * 0.5, 0.0, 1.0);
	float s = clamp(cover * flatness * 1.6 - d1 * 0.25 * (1.0 - cover), 0.0, 1.0);
	vec3 snow = vec3(0.86, 0.89, 0.93) * (0.93 + 0.1 * d1);
	base = mix(base, snow, s);
	base *= 1.0 - wetness * 0.25 * (1.0 - s);
	ALBEDO = base;
	ROUGHNESS = mix(0.95, 0.55, wetness * (1.0 - s));
}
