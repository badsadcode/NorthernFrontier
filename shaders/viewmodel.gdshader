// First-person weapon ("viewmodel"). The world is 16 km wide, so world-space float positions near the player are only
// good to ~1 mm, and a gun 30 cm from the eye rounds by 2-3 pixels per frame: every part twitches on its own.
// Here the vertex goes straight to view space with a mesh->camera transform built on the CPU from the short camera
// subtree (small numbers only), so the gun is rock steady. Set by ViewModelFx.
shader_type spatial;
render_mode skip_vertex_transform, cull_back;

uniform mat4 vm_xform;
uniform vec4 albedo : source_color = vec4(1.0);
uniform bool use_texture = false;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap;
uniform bool use_vertex_color = false;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.7;
uniform vec3 emission : source_color = vec3(0.0);

void vertex() {
	VERTEX = (vm_xform * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((vm_xform * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec4 c = albedo;
	if (use_texture) c *= texture(albedo_texture, UV);
	if (use_vertex_color) c *= vec4(mix(COLOR.rgb / 12.92, pow((COLOR.rgb + 0.055) / 1.055, vec3(2.4)), step(0.04045, COLOR.rgb)), COLOR.a); // sRGB vertex colour
	ALBEDO = c.rgb;
	METALLIC = metallic;
	ROUGHNESS = roughness;
	EMISSION = emission;
}
