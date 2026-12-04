// Impostor baking (after JustBad's vegetation_impostor_bake / Baltic Drive's ImpostorBake): draws a tree unlit into one
// impostor view. NoorFlora.BakeImpostors renders each view four times:
//   mode 0  colour (vertex shading and the crown's inner shade baked in: an impostor has no inside to shade)
//   mode 1  world-space normal, leaves bent out of the crown like noortree.gdshader, so the card shades like the crown
//   mode 2  leaf mask (white leaves, black wood): lets far birches and larches turn gold in autumn
//   mode 3  bare colour (leaves left out): far deciduous trees in winter
// The viewport output is converted linear -> sRGB, so data (normals, mask) is written through the inverse conversion.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_albedo_texture = false;
uniform vec4 albedo_tint : source_color = vec4(1.0);
uniform bool use_alpha_cutoff = false;
uniform float alpha_cutoff = 0.5;
uniform bool leaves = false;
uniform bool vertex_shading = true;
uniform float tree_height = 10.0;
uniform int mode = 0;

varying vec3 v_world_n;
varying vec3 v_q;

vec3 enc(vec3 e) { return mix(e / 12.92, pow((e + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), e)); }

void vertex() {
	// the same crown ellipsoid as noortree.gdshader
	float h = max(tree_height, 0.5);
	vec3 c = vec3(0.0, h * 0.58, 0.0);
	v_q = (VERTEX - c) / vec3(h * 0.32, h * 0.5, h * 0.32);
	vec3 n = NORMAL;
	if (leaves) n = normalize(mix(n, normalize(vec3(v_q.x, v_q.y * 0.55 + 0.25, v_q.z)), 0.7));
	v_world_n = normalize((MODEL_MATRIX * vec4(n, 0.0)).xyz);
}

void fragment() {
	if (mode == 3 && leaves) discard;
	vec4 c = (use_albedo_texture ? texture(albedo_texture, UV) : vec4(1.0)) * albedo_tint;
	if (vertex_shading) c.rgb *= COLOR.rgb;
	if (use_alpha_cutoff && use_albedo_texture) {
		// at 128 px the leaf textures are read from small mips, where alpha averages below the cut-off and needles
		// vanish (bare "stick" conifers): keep their coverage, more strongly than the 3D shader does
		vec2 px = UV * vec2(textureSize(albedo_texture, 0));
		float lod = max(0.0, 0.5 * log2(max(dot(dFdx(px), dFdx(px)), dot(dFdy(px), dFdy(px)))));
		ALPHA = c.a * (1.0 + lod * 0.7);
		ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
	}
	if (leaves) {
		float shell = clamp(length(v_q.xz) * 1.15, 0.0, 1.0);
		float top = clamp(v_q.y * 0.5 + 0.5, 0.0, 1.0);
		float occl = clamp(mix(0.35, 1.0, shell) * mix(0.75, 1.0, top), 0.0, 1.0);
		c.rgb *= mix(1.0, occl, 0.55);
	}
	if (mode == 0 || mode == 3) {
		ALBEDO = c.rgb;
	} else if (mode == 1) {
		vec3 n = normalize(v_world_n);
		if (!leaves && !FRONT_FACING) n = -n;
		ALBEDO = enc(clamp(n * 0.5 + 0.5, 0.0, 1.0));
	} else {
		ALBEDO = vec3(leaves ? 1.0 : 0.0);
	}
}
