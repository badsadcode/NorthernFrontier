// Distant tree impostor (after JustBad's vegetation_impostor, from Baltic Drive / Thornwake): one camera-facing quad
// showing the tree's own model, baked at start-up from 8 sides and from above (NoorFlora.BakeImpostors). The two side
// views nearest the camera's direction (relative to the tree's own turn) are blended; from high up the top view takes
// over. Lit like the 3D leaves (wrapped diffuse, light through the leaves, no sheen) with the baked crown normals.
// Seasons: the baked leaf mask lets birches and larches turn gold, and in winter the bare-branch views replace them.
// One material per tree variant (layer_base, view size); instances are the MultiMesh transforms of the far band.
shader_type spatial;
render_mode skip_vertex_transform, cull_disabled, specular_disabled;

#include "res://shaders/cloud_shadow.gdshaderinc"

uniform sampler2DArray albedo_frames : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2DArray normal_frames : filter_linear_mipmap, repeat_disable;   // rgb normal, a = leaf mask
uniform sampler2DArray bare_frames : source_color, filter_linear_mipmap, repeat_disable;
uniform bool ready = false;          // false until the bake is done
uniform int layer_base = 0;          // this variant's first view
uniform int views = 8;
uniform float view_size = 20.0;      // m, square
uniform float view_bottom = 0.0;     // bottom of the view above the tree's origin (m)
uniform bool deciduous = false;
uniform vec3 leaf_tint : source_color = vec3(1.0);
uniform float leaf_cut : hint_range(0.0, 1.0) = 0.0;
uniform float snow_amount : hint_range(0.0, 1.0) = 0.0;
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform vec3 foliage_grade : source_color = vec3(1.0);
uniform vec3 wind_direction = vec3(1.0, 0.0, 0.3);
uniform float wind_strength = 1.0;
uniform float shade = 0.92;

varying vec3 card_world;
varying flat int layer0;
varying flat int layer1;
varying float blend;
varying float steep;
varying float view_angle0;
varying float view_angle1;
varying float top_rotation;
varying float yaw;
varying vec3 v_var;

float hash1(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	vec3 axis_x = MODEL_MATRIX[0].xyz;
	float scale = length(axis_x);
	yaw = atan(-axis_x.z, axis_x.x);
	float size = view_size * scale;
	vec3 to_camera = CAMERA_POSITION_WORLD - origin;
	vec3 view_dir = normalize(to_camera);
	float phi = atan(to_camera.x, to_camera.z);
	float local = mod((phi - yaw) / (6.2831853 / float(views)), float(views));
	float f0 = floor(local);
	blend = local - f0;
	int v0 = int(f0) % views, v1 = (v0 + 1) % views;
	layer0 = layer_base + v0;
	layer1 = layer_base + v1;
	view_angle0 = float(v0) * 6.2831853 / float(views) + yaw;
	view_angle1 = float(v1) * 6.2831853 / float(views) + yaw;
	top_rotation = phi - yaw;
	steep = smoothstep(0.62, 0.9, view_dir.y);
	vec3 right = normalize(vec3(to_camera.z, 0.0, -to_camera.x) + vec3(1e-4, 0.0, 0.0));
	vec3 up = normalize(mix(vec3(0.0, 1.0, 0.0), cross(view_dir, right), steep));
	vec3 centre = origin + vec3(0.0, view_bottom * scale + size * 0.5, 0.0);
	vec3 world = centre + right * VERTEX.x * size + up * (VERTEX.y - 0.5) * size;
	// sway: the whole crown leans downwind, more toward the top
	float h = clamp(VERTEX.y, 0.0, 1.0);
	float phase = origin.x * 0.13 + origin.z * 0.17;
	vec2 wd = normalize(wind_direction.xz + vec2(1e-4));
	world.xz += wd * h * h * size * 0.004 * wind_strength * (0.75 + 0.25 * sin(TIME * 0.9 + phase));
	card_world = world;
	// the same per-tree shade spread as the 3D trees
	float r1 = hash1(origin.xz + 17.0), r2 = hash1(origin.zx + 3.0);
	v_var = (vec3(1.0) + vec3(r2 - 0.5, (r1 - 0.5) * 0.6, -(r2 - 0.5)) * 0.12) * (1.0 + (r1 - 0.5) * 0.12);
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	NORMAL = (VIEW_MATRIX * vec4(view_dir, 0.0)).xyz;
}

vec3 side_normal(vec4 encoded) {
	vec3 n = encoded.rgb * 2.0 - 1.0;   // baked with the tree unturned: turn it by the tree's yaw
	return normalize(vec3(n.x * cos(yaw) + n.z * sin(yaw), n.y, -n.x * sin(yaw) + n.z * cos(yaw)));
}

void fragment() {
	if (!ready) discard;
	vec2 uv = UV;
	bool bare = deciduous && leaf_cut > 0.5;
	vec4 a0 = bare ? texture(bare_frames, vec3(uv, float(layer0))) : texture(albedo_frames, vec3(uv, float(layer0)));
	vec4 a1 = bare ? texture(bare_frames, vec3(uv, float(layer1))) : texture(albedo_frames, vec3(uv, float(layer1)));
	vec4 n0 = texture(normal_frames, vec3(uv, float(layer0)));
	vec4 n1 = texture(normal_frames, vec3(uv, float(layer1)));
	vec4 albedo = mix(a0, a1, blend);
	vec4 nb = mix(n0, n1, blend);
	vec3 n_world = normalize(mix(side_normal(n0), side_normal(n1), blend));
	if (steep > 0.001) {
		vec2 c = uv - 0.5;
		float r = top_rotation;
		vec2 t = vec2(c.x * cos(r) - c.y * sin(r), c.x * sin(r) + c.y * cos(r)) + 0.5;
		int top = layer_base + views;
		vec4 at = bare ? texture(bare_frames, vec3(t, float(top))) : texture(albedo_frames, vec3(t, float(top)));
		albedo = mix(albedo, at, steep);
		vec4 nt = texture(normal_frames, vec3(t, float(top)));
		nb.a = mix(nb.a, nt.a, steep);
		n_world = normalize(mix(n_world, side_normal(nt), steep));
	}
	// leaves thin out in the small mip levels: keep their coverage
	float lod = textureQueryLod(albedo_frames, uv).y;
	ALPHA = clamp(albedo.a * (1.0 + lod * 0.45), 0.0, 1.0);
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	float leaf = bare ? 0.0 : smoothstep(0.3, 0.7, nb.a);
	vec3 col = albedo.rgb * shade;
	col = mix(col, col * v_var * foliage_grade * (deciduous ? leaf_tint : vec3(1.0)), leaf);
	float s = smoothstep(0.2, 0.8, n_world.y) * snow_amount * 0.9;
	col = mix(col, vec3(0.80, 0.84, 0.9), s);
	col *= mix(1.0, 0.78, wetness * (1.0 - s));
	ALBEDO = col * cloud_light(card_world);
	NORMAL = normalize((VIEW_MATRIX * vec4(n_world, 0.0)).xyz);
	ROUGHNESS = 0.93;
}

// the 3D leaves' light: wrapped diffuse and light through the leaves, no sheen
void light() {
	float ndl = dot(NORMAL, LIGHT);
	const float WRAP = 0.45;
	DIFFUSE_LIGHT += max((ndl + WRAP) / (1.0 + WRAP), 0.0) * ATTENUATION * LIGHT_COLOR / PI;
	float toward = pow(max(dot(-VIEW, LIGHT), 0.0), 4.0);
	float through = (toward * 1.1 + max(-ndl, 0.0) * 0.35) * 0.7;
	DIFFUSE_LIGHT += through * 0.9 * ATTENUATION * LIGHT_COLOR / PI * vec3(1.05, 1.25, 0.55);
}
