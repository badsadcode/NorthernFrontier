// Trees, bushes and shrubs (NoorForm packs and Tom's vegetation packs), adapted from Noor's NoorTreeWind:
// - wind: UV2.x branch bend, UV2.y leaf flutter (or derived when a mesh has no wind UVs), height-based sway
// - crowns shade as one soft volume: leaf normals lean toward an ellipsoid round the crown, inner and lower
//   leaves are darker (crown occlusion), and sunlight shines through leaves seen against the sun
// - every tree gets its own slight shade, so a forest isn't one copy-pasted green
// - seasons: snow on top of the crown, autumn tint and winter bareness for deciduous leaves
// - works for the far billboard too (alpha to coverage, no crown maths)
shader_type spatial;
render_mode cull_disabled, depth_draw_opaque, diffuse_burley;

uniform bool use_albedo_texture = false;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 albedo_tint : source_color = vec4(1.0);
uniform bool use_alpha_cutoff = false;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.5;
uniform float keep_coverage : hint_range(0.0, 1.0) = 0.25;
uniform float backlight : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.85;
uniform float specular_amount : hint_range(0.0, 1.0) = 0.5;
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
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform bool billboard = false;
uniform bool auto_flutter = false;    // meshes without NoorForm's wind UVs: derive bend/flutter from height and leafiness
// look
uniform float crown_normals : hint_range(0.0, 1.0) = 0.7;   // 0 = raw card normals, 1 = pure crown ellipsoid
uniform float crown_occlusion : hint_range(0.0, 1.0) = 0.55;
uniform float crown_radius = 0.0;     // 0 = guess from the height (conifers are narrow, about a third)
uniform vec3 transmit_tint : source_color = vec3(0.85, 1.0, 0.45);
uniform float variation : hint_range(0.0, 0.5) = 0.12;      // per-tree brightness / hue spread
uniform vec3 foliage_grade : source_color = vec3(1.0);      // global leaf colour balance (SkySystem: warmer at dusk, greyer in fog)

#include "res://shaders/cloud_shadow.gdshaderinc"

varying vec3 wnrm;
varying vec3 v_wpos;
varying vec3 v_crown;     // crown ellipsoid normal (view space)
varying float v_occl;     // crown occlusion 0 (deep inside) .. 1 (outer shell)
varying vec3 v_var;       // per-tree colour multiplier

float hash1(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void vertex() {
	vec3 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = hash1(origin.xz) * 6.2832;
	if (wind_enabled) {
		float t = TIME * wind_speed;
		float sway = pow(clamp(VERTEX.y / max(tree_height, 0.01), 0.0, 1.0), 2.0);
		vec2 bend_flutter = billboard ? vec2(0.0) : UV2;
		if (auto_flutter && !billboard) bend_flutter = vec2(sway * 0.6, leaves ? 0.6 : 0.0);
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
	v_wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;

	// crown volume: an ellipsoid round the trunk, centred a little above mid-height
	float h = max(tree_height, 0.5);
	float rad = crown_radius > 0.0 ? crown_radius : h * 0.32;
	vec3 c = vec3(0.0, h * 0.58, 0.0);
	vec3 q = (VERTEX - c) / vec3(rad, h * 0.5, rad);
	vec3 cn = normalize(vec3(q.x, q.y * 0.55 + 0.25, q.z));     // biased up: crowns are lit from the sky
	v_crown = normalize((MODELVIEW_MATRIX * vec4(cn, 0.0)).xyz);
	float shell = clamp(length(q.xz) * 1.15, 0.0, 1.0);
	float top = clamp(VERTEX.y / h, 0.0, 1.0);
	v_occl = (leaves && !billboard) ? clamp(mix(0.35, 1.0, shell) * mix(0.75, 1.0, top), 0.0, 1.0) : 1.0;
	// per-tree shade: brightness and a nudge between blue-green and yellow-green
	float r1 = hash1(origin.xz + 17.0), r2 = hash1(origin.zx + 3.0);
	v_var = vec3(1.0) + vec3(r2 - 0.5, (r1 - 0.5) * 0.6, -(r2 - 0.5)) * variation;
	v_var *= 1.0 + (r1 - 0.5) * variation;
}

void fragment() {
	vec4 tex = (use_albedo_texture ? texture(albedo_texture, UV) : vec4(1.0)) * albedo_tint;
	// CUTOUT_BEGIN (NoorFlora strips this block for opaque wood and rocks: writing ALPHA anywhere in a shader makes
	// Godot compile it as cut-out, and with alpha-to-coverage that left trunks and rocks see-through)
	if (use_alpha_cutoff && use_albedo_texture) {
		// far leaves keep their coverage as the mips blur (otherwise crowns thin out and sparkle)
		vec2 px = UV * vec2(textureSize(albedo_texture, 0));
		float lod = max(0.0, 0.5 * log2(max(dot(dFdx(px), dFdx(px)), dot(dFdy(px), dFdy(px)))));
		tex.a *= 1.0 + lod * keep_coverage;
		// alpha-to-coverage with MSAA (Forward+): soft, stable leaf edges instead of a hard discard that crawls
		ALPHA = tex.a;
		ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
		ALPHA_ANTIALIASING_EDGE = 0.35;
		ALPHA_TEXTURE_COORDINATE = px;
	}
	// CUTOUT_END
	vec3 c = tex.rgb * (vertex_shading ? COLOR.rgb : vec3(1.0));
	bool foliage = leaves || billboard;
	if (foliage) c *= v_var * foliage_grade;
	if (leaves && deciduous) c *= leaf_tint;
	// billboards: everything green-ish is foliage
	if (billboard && deciduous) { float g = smoothstep(0.0, 0.08, c.g - max(c.r, c.b) * 0.8); if (leaf_cut > 0.5 && g > 0.5) discard; c = mix(c, c * leaf_tint, g); }

	// normals: double-sided cards turn round when seen from behind, then lean toward the crown volume so the
	// whole crown shades as one soft shape instead of a thousand flat cards each catching light differently
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	if (leaves && !billboard) n = normalize(mix(n, v_crown, crown_normals));
	NORMAL = n;
	vec3 up_world = (INV_VIEW_MATRIX * vec4(n, 0.0)).xyz;
	float up = billboard ? 0.6 : smoothstep(0.2, 0.8, leaves ? up_world.y : wnrm.y * (FRONT_FACING ? 1.0 : -1.0));
	float s = up * snow_amount * (foliage ? 0.9 : 0.5);
	c = mix(c, vec3(0.80, 0.84, 0.9), s);
	c *= mix(1.0, 0.75, wetness * (1.0 - s));
	// crown occlusion: inner and lower leaves sit in each other's shade
	float occl = mix(1.0, v_occl, crown_occlusion);
	ALBEDO = c * mix(1.0, occl, 0.5) * cloud_light(v_wpos);
	AO = occl;
	AO_LIGHT_AFFECT = 0.35;
	ROUGHNESS = foliage ? mix(0.92, 0.65, wetness) : roughness;
	SPECULAR = foliage ? mix(0.05, 0.15, wetness) : specular_amount;
	if (use_normal_texture && !leaves) { NORMAL_MAP = texture(normal_texture, UV).rgb; NORMAL_MAP_DEPTH = normal_strength; }
	// thin leaves: light from behind comes through, yellow-green
	if (foliage) BACKLIGHT = c * transmit_tint * (0.35 + backlight) * (1.0 - s) * occl;
}
