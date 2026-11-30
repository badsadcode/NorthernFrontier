// Trees, bushes, grass. Vertex colour = albedo; COLOR.a = "leafiness" (1 leaves, 0 bark) used for season tint & sway.
shader_type spatial;
render_mode diffuse_lambert, specular_disabled, cull_disabled;

uniform float wind = 0.3;
uniform vec3 leaf_tint : source_color = vec3(1.0);     // season tint for deciduous leaves (birch etc.)
uniform float leaf_cut : hint_range(0.0, 1.0) = 0.0;   // 1 = leaves gone (winter birch)
uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;
uniform float deciduous = 0.0;                         // per material: does this species change colour?
uniform float sway_scale = 1.0;

varying float leafy;
varying vec3 wnrm;
varying float wy;

void vertex() {
	leafy = COLOR.a;
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 origin = MODEL_MATRIX[3].xyz;
	float h = max(VERTEX.y, 0.0);
	float ph = origin.x * 0.13 + origin.z * 0.17;
	float sway = wind * sway_scale * (sin(TIME * 1.3 + ph) * 0.6 + sin(TIME * 2.9 + ph * 1.7) * 0.25) * h * 0.012;
	VERTEX.x += sway * (1.0 + leafy * 0.5);
	VERTEX.z += sway * 0.6 * cos(ph);
	if (deciduous > 0.5 && leafy > 0.5 && leaf_cut > 0.5) VERTEX *= 0.0; // bare in winter
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	wy = wp.y;
}

void fragment() {
	vec3 c = COLOR.rgb;
	if (deciduous > 0.5) c = mix(c, c * leaf_tint, leafy);
	float s = smoothstep(0.25, 0.75, wnrm.y) * snow_amount;
	c = mix(c, vec3(0.88, 0.9, 0.94), s * (0.55 + 0.45 * leafy));
	ALBEDO = c;
	ROUGHNESS = 0.9;
	BACKLIGHT = vec3(0.12, 0.14, 0.06) * leafy;
}
