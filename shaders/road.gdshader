// Dirt roads and forest tracks: the terrain's own hand-painted dirt and pebble layers (assets/textures/terrain), worn
// into two wheel ruts, a grassy crown down the middle of tracks, and ragged edges that fray into the ground around
// them instead of ending in a straight line. Snow, wetness and cloud shadows as on the terrain.
// Per vertex: COLOR.rgb = road colour (sRGB), COLOR.a = 1 for a track (grass crown); UV.x = across (-1..1), UV.y = along (m).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

#include "res://shaders/cloud_shadow.gdshaderinc"

uniform sampler2DArray layers_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layers_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform vec3 grass_tint : source_color = vec3(1.0);
uniform float tile_m = 3.0;
const int MEADOW = 0; const int DIRT = 2; const int SHORE = 4; const int SNOW = 5;

varying vec3 wpos;

vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
float hash1(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vnoise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash1(i), hash1(i + vec2(1, 0)), f.x), mix(hash1(i + vec2(0, 1)), hash1(i + vec2(1, 1)), f.x), f.y); }

void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	float x = abs(UV.x);
	float n1 = vnoise(vec2(UV.y * 0.35, UV.x * 2.0)), n2 = vnoise(wpos.xz * 0.9);
	// ragged edges: the road thins out into the ground over its outer quarter
	float edge = 0.72 + n1 * 0.22 + (n2 - 0.5) * 0.12;
	if (x > edge) discard;
	vec2 uv = wpos.xz / tile_m;
	vec4 dirt = texture(layers_albedo, vec3(uv, float(DIRT)));
	vec4 grav = texture(layers_albedo, vec3(uv * 1.3, float(SHORE)));
	vec4 grass = texture(layers_albedo, vec3(uv, float(MEADOW)));
	// wheel ruts at about a third out from the middle: packed, darker, smoother; gravel spills between them
	float rut = 1.0 - smoothstep(0.08, 0.2, abs(x - 0.42) + (n2 - 0.5) * 0.06);
	float track = COLOR.a;
	float crown = track * (1.0 - smoothstep(0.12, 0.26, x + (n1 - 0.5) * 0.1));      // grass down the middle of tracks
	float fringe = smoothstep(edge - 0.18, edge, x);                                  // grass creeping in at the sides
	vec3 tint = to_linear(COLOR.rgb);
	float g = clamp(mix(0.25, 0.6, n2) * (1.0 - rut), 0.0, 1.0);
	vec3 c = mix(dirt.rgb, grav.rgb, g);
	// take the hue from the road colour, keep the painted detail
	vec3 mean = mix(textureLod(layers_albedo, vec3(0.5, 0.5, float(DIRT)), 10.0).rgb, textureLod(layers_albedo, vec3(0.5, 0.5, float(SHORE)), 10.0).rgb, g);
	c = mix(c, tint * clamp(c / max(mean, vec3(0.01)), vec3(0.0), vec3(2.5)), 0.7);
	c *= mix(1.0, 0.78, rut);
	vec3 gr = grass.rgb * grass_tint * 0.9;
	c = mix(c, gr, max(crown, fringe * 0.8));
	vec2 nn = texture(layers_normal, vec3(uv, float(DIRT))).rg * 2.0 - 1.0;
	vec3 n = normalize(vec3(nn.x * 0.6 * (1.0 - rut * 0.6), 1.0, -nn.y * 0.6 * (1.0 - rut * 0.6)));
	// snow: packed into the ruts first, deeper on the crown and the verges
	float s = clamp(snow_amount * 1.3 - rut * 0.35 * snow_amount, 0.0, 1.0);
	vec4 snow = texture(layers_albedo, vec3(uv * 0.7, float(SNOW)));
	c = mix(c, snow.rgb * mix(0.85, 1.0, 1.0 - rut), s);
	c *= 1.0 - wetness * 0.35 * (1.0 - s);
	ALBEDO = c * cloud_light(wpos);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ROUGHNESS = mix(mix(0.92, 0.8, rut), 0.4, wetness * (1.0 - s) * (0.5 + 0.5 * rut));   // puddled ruts shine when wet
	SPECULAR = 0.35;
}
