// Rain streaks / snowflakes as billboards. INSTANCE_CUSTOM unused; size by uniform.
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;
uniform vec4 tint : source_color = vec4(0.8, 0.85, 0.9, 0.45);
uniform float stretch = 1.0;
void vertex() {
	// billboard around Y for rain, full billboard for snow
	mat4 m = MODELVIEW_MATRIX;
	vec3 scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	if (stretch > 1.5) {
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], MODEL_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
		MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(1, 0, 0, 0), vec4(0, stretch, 0, 0), vec4(0, 0, 1, 0), vec4(0, 0, 0, 1));
	} else {
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	}
}
void fragment() {
	vec2 c = UV - 0.5;
	float a = stretch > 1.5 ? (1.0 - smoothstep(0.1, 0.5, abs(c.x) * 2.0)) : (1.0 - smoothstep(0.2, 0.5, length(c)));
	ALBEDO = tint.rgb;
	ALPHA = tint.a * a;
}
