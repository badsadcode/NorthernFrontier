// Terrain: hand-painted texture layers (NoorMaterial sets, see assets/textures/terrain/LAYERS.md) blended by height,
// tinted by the per-vertex ground colour so regions and seasons still read, and faded to that plain colour far away.
// Per vertex: COLOR.rgb = ground colour (sRGB), COLOR.a = grassy; UV = (rock, dirt), UV2 = (shore, forest floor).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;   // global snow cover (season + weather)
uniform float snow_line = 9999.0;                         // altitude above which snow stays (summer peaks)
uniform vec3 grass_tint : source_color = vec3(1.0);         // season tint for grassy areas
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform sampler2D detail_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2DArray layers_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layers_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool textured = true;                  // off on the lowest quality preset
uniform float tile_m = 3.0;                    // metres per texture repeat
uniform float tint_strength : hint_range(0.0, 1.0) = 0.85;   // how much the regional ground colour drives hue
uniform float normal_strength = 0.9;
uniform float detail_far = 260.0;              // textures fade out by this distance

// layer slices
const int MEADOW = 0; const int FOREST = 1; const int DIRT = 2; const int ROCK = 3; const int SHORE = 4; const int SNOW = 5;

#include "res://shaders/cloud_shadow.gdshaderinc"

varying vec3 wpos;
varying vec3 wnrm;

vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

// planar sample with a second, rotated, larger-scale sample mixed in by macro noise to hide repetition
vec4 sample_flat(int layer, vec2 uv, float macro) {
	vec4 a = texture(layers_albedo, vec3(uv, float(layer)));
	vec2 uv2 = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8)) * uv * 0.43 + 0.37;
	vec4 b = texture(layers_albedo, vec3(uv2, float(layer)));
	return mix(a, b, macro);
}
vec2 nflat(int layer, vec2 uv) { return texture(layers_normal, vec3(uv, float(layer))).rg * 2.0 - 1.0; }

void fragment() {
	vec3 tint = to_linear(COLOR.rgb);
	float grassy = COLOR.a;
	tint = mix(tint, tint * grass_tint, grassy);
	float d1 = texture(detail_tex, wpos.xz * 0.11).r;
	float d2 = texture(detail_tex, wpos.xz * 0.013).r;
	float dist = length(wpos - CAMERA_POSITION_WORLD);
	float near = textured ? 1.0 - smoothstep(detail_far * 0.45, detail_far, dist) : 0.0;

	// snow cover (as before), later sharpened by the texture height
	float flatness = smoothstep(0.55, 0.85, wnrm.y);
	float alt = smoothstep(snow_line, snow_line + 80.0, wpos.y);
	float cover = clamp(max(snow_amount, alt) * 1.25 - 0.25 + (d2 - 0.5) * 0.5, 0.0, 1.0);
	float s = clamp(cover * flatness * 1.6 - d1 * 0.25 * (1.0 - cover), 0.0, 1.0);

	// far away: the old look, plain tinted colour with a little noise
	vec3 far_col = tint * (0.82 + 0.3 * d1 * (0.6 + 0.8 * d2));
	vec3 col = far_col;
	vec3 n = wnrm;
	float rough = 0.95;

	if (near > 0.001) {
		vec2 uv = wpos.xz / tile_m;
		float macro = smoothstep(0.35, 0.65, d2);
		float w[5];
		w[3] = UV.x; w[2] = UV.y; w[4] = UV2.x; w[1] = UV2.y;
		w[0] = max(0.0, 1.0 - w[1] - w[2] - w[3] - w[4]);
		// rock: triplanar, so cliffs don't smear
		vec3 bw = pow(abs(wnrm), vec3(4.0)); bw /= bw.x + bw.y + bw.z;
		vec4 smp[5];
		smp[ROCK] = vec4(0.0);
		if (w[ROCK] > 0.002) {
			smp[ROCK] = texture(layers_albedo, vec3(wpos.zy / tile_m, float(ROCK))) * bw.x
				+ texture(layers_albedo, vec3(uv, float(ROCK))) * bw.y
				+ texture(layers_albedo, vec3(wpos.xy / tile_m, float(ROCK))) * bw.z;
		}
		for (int i = 0; i < 5; i++) {
			if (i == ROCK) continue;
			smp[i] = w[i] > 0.002 ? sample_flat(i, uv, macro) : vec4(0.0);
		}
		// height blend: layers with taller detail poke through where weights overlap
		float mx = 0.0; float hb[5];
		for (int i = 0; i < 5; i++) { hb[i] = w[i] > 0.002 ? w[i] + smp[i].a * 0.5 : -1.0; mx = max(mx, hb[i]); }
		float tot = 0.0; vec3 c = vec3(0.0); vec3 mean = vec3(0.0); vec2 dn = vec2(0.0); vec3 rn = vec3(0.0);
		for (int i = 0; i < 5; i++) {
			float b = max(hb[i] - mx + 0.18, 0.0);
			if (b <= 0.0) continue;
			tot += b;
			c += smp[i].rgb * b;
			mean += textureLod(layers_albedo, vec3(0.5, 0.5, float(i)), 10.0).rgb * b;
			if (i == ROCK) {
				vec2 nx = texture(layers_normal, vec3(wpos.zy / tile_m, float(ROCK))).rg * 2.0 - 1.0;
				vec2 ny = nflat(ROCK, uv);
				vec2 nz = texture(layers_normal, vec3(wpos.xy / tile_m, float(ROCK))).rg * 2.0 - 1.0;
				rn += (vec3(0.0, -nx.y, nx.x) * bw.x + vec3(ny.x, 0.0, -ny.y) * bw.y + vec3(nz.x, -nz.y, 0.0) * bw.z) * b;
			} else {
				dn += nflat(i, uv) * b;
			}
		}
		c /= tot; mean /= tot; dn /= tot; rn /= tot;
		// keep the painted detail but take the hue from the regional ground colour
		vec3 ratio = clamp(c / max(mean, vec3(0.01)), vec3(0.0), vec3(2.5));
		vec3 tinted = tint * ratio;
		vec3 near_col = mix(c, tinted, tint_strength);
		vec3 near_n = normalize(wnrm + (vec3(dn.x, 0.0, -dn.y) + rn) * normal_strength);
		// snow: drifts settle in the low spots of whatever is underneath
		float hgt = 0.0; for (int i = 0; i < 5; i++) hgt += smp[i].a * w[i];
		float sn = clamp(s * 1.3 + (0.5 - hgt) * 0.6 * s * (1.0 - s) * 4.0 - 0.15 * (1.0 - s), 0.0, 1.0);
		vec4 snow = texture(layers_albedo, vec3(uv * 0.7, float(SNOW)));
		near_col = mix(near_col, snow.rgb * 1.05, sn);
		vec2 snn = nflat(SNOW, uv * 0.7);
		near_n = normalize(mix(near_n, normalize(wnrm + vec3(snn.x, 0.0, -snn.y) * 0.5), sn));
		float far_s = s;
		vec3 far_snow = mix(far_col, vec3(0.70, 0.75, 0.82) * (0.93 + 0.1 * d1), far_s);
		col = mix(far_snow, near_col, near);
		n = normalize(mix(wnrm, near_n, near));
		rough = mix(mix(0.92, 0.82, w[3]), 0.55, sn);
		s = mix(far_s, sn, near);
	} else {
		col = mix(far_col, vec3(0.70, 0.75, 0.82) * (0.93 + 0.1 * d1), s);
	}
	col *= 1.0 - wetness * 0.3 * (1.0 - s);
	col *= cloud_light(wpos);
	ALBEDO = col;
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ROUGHNESS = mix(rough, 0.45, wetness * (1.0 - s));
	SPECULAR = 0.35;
}
