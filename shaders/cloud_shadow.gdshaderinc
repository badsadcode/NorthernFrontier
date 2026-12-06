// Cloud shadows as the ground sees them, after JustBad's include/clouds.gdshaderinc: the same cloud map as the sky's
// volumetric clouds (CloudNoise3D.CloudMap), the same drift and cover, projected along the sun from the cloud layer,
// so a shadow sits under its cloud. SkySystem sets the globals every frame. The mass formula is vweather()'s in
// cloud_volume.gdshaderinc without its 3D warp; change both together.
// cloud_light(world position) -> light multiplier for the surface colour (1 = in sun).
global uniform sampler2D cloud_noise_tex : repeat_enable, filter_linear_mipmap;
global uniform vec2 cloud_offset_g;     // metres: wind drift, wrapped to 12 km (two map tiles)
global uniform float cloud_cover_g;
global uniform vec3 sun_dir_g;          // towards the sun
global uniform float cloud_shadow_k;    // how dark a full shadow is (0 = off)

const float CLOUD_DECK = 1700.0;        // middle of the cloud layer (world height)
const float CLOUD_MAP_PERIOD = 6000.0;

float cloud_ground_density(vec2 xz) {
	vec2 uv = (xz + cloud_offset_g) / CLOUD_MAP_PERIOD;
	float n = texture(cloud_noise_tex, uv).r * 0.8 + texture(cloud_noise_tex, uv * 4.0 + vec2(0.31, 0.17)).g * 0.2;
	float mass = clamp((n - (1.0 - cloud_cover_g) + 0.1) / 0.35, 0.0, 1.0) * step(0.001, cloud_cover_g);
	return smoothstep(0.1, 0.55, mass);
}

float cloud_light(vec3 wpos) {
	if (cloud_shadow_k <= 0.001 || sun_dir_g.y < 0.03) return 1.0;
	vec2 deck = wpos.xz + sun_dir_g.xz / sun_dir_g.y * (CLOUD_DECK - wpos.y);
	return 1.0 - cloud_ground_density(deck) * smoothstep(0.03, 0.15, sun_dir_g.y) * cloud_shadow_k;
}
