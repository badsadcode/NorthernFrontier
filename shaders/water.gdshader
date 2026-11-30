// Lakes and rivers. Depth per vertex (COLOR.r = depth 0..1 over 4 m), flow along UV.y for rivers.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, specular_schlick_ggx;

uniform vec3 deep_color : source_color = vec3(0.06, 0.16, 0.2);
uniform vec3 shallow_color : source_color = vec3(0.22, 0.38, 0.38);
uniform float flow_speed = 0.0;
uniform float ice : hint_range(0.0, 1.0) = 0.0;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec3 sky_tint : source_color = vec3(0.6, 0.7, 0.8);

varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float t = TIME;
	VERTEX.y += (1.0 - ice) * 0.04 * sin(wpos.x * 0.35 + t * 1.3) * cos(wpos.z * 0.29 + t * 1.1);
}

void fragment() {
	float depth = COLOR.r;
	vec2 flow = vec2(0.0, -TIME * flow_speed);
	vec2 uv1 = wpos.xz * 0.045 + vec2(TIME * 0.012, TIME * 0.008);
	vec2 uv2 = wpos.xz * 0.07 - vec2(TIME * 0.01, -TIME * 0.013);
	if (flow_speed > 0.0) { uv1 = UV * vec2(0.08, 0.04) + flow * 0.04; uv2 = UV * vec2(0.13, 0.07) + flow * 0.07; }
	float n1 = texture(noise_tex, uv1).r, n2 = texture(noise_tex, uv2).r;
	vec3 nrm = normalize(vec3((n1 - 0.5) * 0.5, 1.0, (n2 - 0.5) * 0.5));
	NORMAL = (VIEW_MATRIX * vec4(nrm, 0.0)).xyz;
	vec3 col = mix(shallow_color, deep_color, smoothstep(0.0, 1.0, depth));
	float fres = pow(1.0 - clamp(dot(normalize(VIEW), NORMAL), 0.0, 1.0), 4.0);
	col = mix(col, sky_tint * 0.8, fres * 0.7);
	float foam = flow_speed > 0.0 ? smoothstep(0.72, 0.9, n1 * n2 * 1.8) * (1.0 - depth) * 0.5 : 0.0;
	col += vec3(foam);
	vec3 icecol = vec3(0.78, 0.86, 0.9) * (0.85 + 0.25 * n1);
	ALBEDO = mix(col, icecol, ice);
	ROUGHNESS = mix(0.06, 0.6, ice);
	METALLIC = 0.0;
	SPECULAR = 0.6;
	ALPHA = mix(clamp(0.55 + depth * 0.5 + fres * 0.3, 0.0, 0.97), 0.98, ice);
}
