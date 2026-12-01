// Noor's NoorForm tree wind (assets/noor/NoorTreeWind.gdshader) adapted for Northern Frontier:
// - same wind model (UV2.x branch bend, UV2.y leaf flutter, height-based trunk sway, phase per instance)
// - seasons: snow on upward faces, autumn tint and winter bareness for deciduous leaves
// - works for the textured billboard LOD as well (alpha cutoff)
shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

uniform bool use_albedo_texture = false;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform vec4 albedo_tint : source_color = vec4(1.0);
uniform bool use_alpha_cutoff = false;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.5;
uniform float keep_coverage : hint_range(0.0, 1.0) = 0.25;
uniform float backlight : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.85;
uniform bool use_normal_texture = false;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float normal_strength : hint_range(0.0, 4.0) = 1.0;
uniform bool vertex_shading = true;
uniform bool wind_enabled = true;
uniform vec3 wind_direction = vec3(1.0, 0.0, 0.3);
uniform float wind_strength : hint_range(0.0, 3.0) = 1.0;
uniform float wind_speed : hint_range(0.0, 5.0) = 1.0;
uniform float tree_height = 8.0;
uniform float sway_amount = 0.025;
uniform float bend_amount = 0.18;
uniform float flutter_amount = 0.05;
// seasons
uniform bool leaves = false;          // this surface is foliage
uniform bool deciduous = false;       // changes colour / drops leaves
uniform vec3 leaf_tint : source_color = vec3(1.0);
uniform float leaf_cut : hint_range(0.0, 1.0) = 0.0;
uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;
uniform bool billboard = false;

varying vec3 wnrm;

void vertex() {
	if (wind_enabled) {
		float t = TIME * wind_speed;
		vec3 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		float phase = fract(sin(dot(origin.xz, vec2(12.9898, 78.233))) * 43758.5453) * 6.2832;
		float sway = pow(clamp(VERTEX.y / max(tree_height, 0.01), 0.0, 1.0), 2.0);
		vec2 bend_flutter = billboard ? vec2(0.0) : UV2;
		float gust = 0.65 + 0.35 * sin(t * 0.37 + phase) * sin(t * 0.23 + 1.3);
		vec3 dir = normalize(wind_direction);
		vec3 offset = dir * sway * tree_height * sway_amount * (1.0 + 0.35 * sin(t * 0.9 + phase));
		offset += (dir * 0.8 + vec3(0.0, -0.25, 0.0)) * bend_flutter.x * bend_amount * sin(t * 1.9 + phase + bend_flutter.x * 2.0);
		offset += NORMAL * bend_flutter.y * flutter_amount * sin(t * 9.0 + phase * 7.0 + dot(VERTEX, vec3(3.1, 1.7, 2.3)));
		// world offset -> local (instances are uniformly scaled and only rotated about Y)
		vec3 sx = MODEL_MATRIX[0].xyz;
		float s2 = max(dot(sx, sx), 1e-4);
		VERTEX += (transpose(mat3(MODEL_MATRIX)) * (offset * wind_strength * gust)) / s2;
	}
	if (leaves && deciduous && leaf_cut > 0.5) VERTEX *= 0.0;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec4 tex = (use_albedo_texture ? texture(albedo_texture, UV) : vec4(1.0)) * albedo_tint;
	if (use_alpha_cutoff && use_albedo_texture) {
		vec2 px = UV * vec2(textureSize(albedo_texture, 0));
		float lod = max(0.0, 0.5 * log2(max(dot(dFdx(px), dFdx(px)), dot(dFdy(px), dFdy(px)))));
		tex.a *= 1.0 + lod * keep_coverage;
		if (tex.a < alpha_cutoff) discard;
	}
	vec3 c = tex.rgb * (vertex_shading ? COLOR.rgb : vec3(1.0));
	if (leaves && deciduous) c *= leaf_tint;
	// billboards: everything green-ish is foliage
	if (billboard && deciduous) { float g = smoothstep(0.0, 0.08, c.g - max(c.r, c.b) * 0.8); if (leaf_cut > 0.5 && g > 0.5) discard; c = mix(c, c * leaf_tint, g); }
	float up = billboard ? 0.6 : smoothstep(0.2, 0.8, wnrm.y);
	float s = up * snow_amount * (leaves || billboard ? 0.9 : 0.5);
	c = mix(c, vec3(0.86, 0.89, 0.93), s);
	ALBEDO = c;
	ROUGHNESS = roughness;
	if (use_normal_texture) { NORMAL_MAP = texture(normal_texture, UV).rgb; NORMAL_MAP_DEPTH = normal_strength; }
	if (backlight > 0.0) BACKLIGHT = ALBEDO * backlight;
}
