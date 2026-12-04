// Grass, ferns, reeds and the procedural fallback plants. Vertex colour = albedo (sRGB); COLOR.a = "leafiness"
// (1 leaves, 0 bark) used for season tint & sway.
// Blending in: blade normals lean toward straight up so grass shades like the ground it grows from (not each blade
// catching the sun on its own), roots sit in shadow, colour drifts in patches, and light shines through from behind.
shader_type spatial;
render_mode diffuse_burley, cull_disabled;

uniform float wind = 0.3;
uniform vec3 leaf_tint : source_color = vec3(1.0);     // season tint for deciduous leaves (birch etc.)
uniform float leaf_cut : hint_range(0.0, 1.0) = 0.0;   // 1 = leaves gone (winter birch)
uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;
uniform float deciduous = 0.0;                         // per material: does this species change colour?
uniform float sway_scale = 1.0;
uniform float ground_normals : hint_range(0.0, 1.0) = 0.0;  // grass: 0.65 (shade like the ground)
uniform float root_dark : hint_range(0.0, 1.0) = 0.0;       // grass: darker toward the roots
uniform float blade_height = 0.6;
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform vec3 foliage_grade : source_color = vec3(1.0);

#include "res://shaders/cloud_shadow.gdshaderinc"

varying float leafy;
varying vec3 v_wpos;
varying vec3 wnrm;
varying float wy;
varying float v_root;
varying vec3 v_patch;

float hash1(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float vnoise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash1(i), hash1(i + vec2(1, 0)), f.x), mix(hash1(i + vec2(0, 1)), hash1(i + vec2(1, 1)), f.x), f.y); }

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
	wy = wp.y; v_wpos = wp;
	v_root = mix(1.0, mix(0.45, 1.0, smoothstep(0.0, blade_height, h)), root_dark);
	// slow colour patches across the meadow: a little drier/yellower here, lusher there
	float n = vnoise(wp.xz * 0.06) * 0.65 + vnoise(wp.xz * 0.21) * 0.35;
	v_patch = mix(vec3(1.06, 1.0, 0.82), vec3(0.9, 1.03, 0.98), n);
}

void fragment() {
	vec3 c = mix(COLOR.rgb / 12.92, pow((COLOR.rgb + 0.055) / 1.055, vec3(2.4)), step(0.04045, COLOR.rgb)); // sRGB vertex colour
	if (deciduous > 0.5) c = mix(c, c * leaf_tint, leafy);
	c *= mix(vec3(1.0), v_patch, leafy) * mix(vec3(1.0), foliage_grade, leafy);
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	vec3 up_v = (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
	NORMAL = normalize(mix(n, up_v, ground_normals * leafy));
	float s = smoothstep(0.25, 0.75, max(wnrm.y, ground_normals)) * snow_amount;
	c = mix(c, vec3(0.80, 0.84, 0.9), s * (0.55 + 0.45 * leafy));
	c *= mix(1.0, 0.75, wetness * (1.0 - s));
	ALBEDO = c * v_root * cloud_light(v_wpos);
	AO = v_root;
	AO_LIGHT_AFFECT = 0.5;
	ROUGHNESS = mix(0.92, 0.6, wetness);
	SPECULAR = mix(0.08, 0.2, wetness);
	BACKLIGHT = c * vec3(0.8, 1.0, 0.45) * 0.45 * leafy * v_root * (1.0 - s);
}
