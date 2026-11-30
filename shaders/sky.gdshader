// Northern sky: gradient, sun & moon discs, stars, drifting clouds and the aurora.
shader_type sky;

uniform vec3 zenith : source_color = vec3(0.25, 0.45, 0.75);
uniform vec3 horizon : source_color = vec3(0.7, 0.8, 0.9);
uniform vec3 ground_col : source_color = vec3(0.3, 0.32, 0.3);
uniform vec3 sun_dir = vec3(0.0, 0.5, 0.8);
uniform vec3 sun_col : source_color = vec3(1.0, 0.9, 0.7);
uniform vec3 moon_dir = vec3(0.0, -0.5, -0.8);
uniform float night : hint_range(0.0, 1.0) = 0.0;
uniform float clouds : hint_range(0.0, 1.0) = 0.3;
uniform vec3 cloud_col : source_color = vec3(0.95);
uniform float aurora : hint_range(0.0, 1.0) = 0.0;
uniform float haze : hint_range(0.0, 1.0) = 0.0;
uniform float cloud_time = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 5; i++) { s += noise(p) * a; p *= 2.03; a *= 0.5; } return s; }

void sky() {
	vec3 d = EYEDIR;
	float up = clamp(d.y, -1.0, 1.0);
	vec3 col = mix(horizon, zenith, pow(clamp(up, 0.0, 1.0), 0.55));
	col = mix(col, ground_col, smoothstep(0.0, -0.15, up));
	// sun glow + disc
	float sd = max(dot(d, normalize(sun_dir)), 0.0);
	col += sun_col * (pow(sd, 6.0) * 0.25 + pow(sd, 64.0) * 0.4) * (1.0 - clouds * 0.6);
	col += sun_col * smoothstep(0.9993, 0.9996, sd) * 6.0 * (1.0 - clouds * 0.8);
	if (!AT_CUBEMAP_PASS) {
		// stars
		if (night > 0.01 && up > 0.0) {
			vec2 sp = d.xz / (d.y + 0.3) * 160.0;
			float st = step(0.9965, hash(floor(sp))) * (0.5 + 0.5 * sin(TIME * 2.0 + hash(floor(sp) + 3.0) * 30.0));
			col += vec3(st) * night * (1.0 - clouds) * 0.9;
		}
		// moon
		float md = dot(d, normalize(moon_dir));
		col += vec3(0.85, 0.88, 0.95) * smoothstep(0.9988, 0.9991, md) * night * 1.4 * (1.0 - clouds * 0.7);
		col += vec3(0.25, 0.3, 0.4) * pow(max(md, 0.0), 20.0) * night * 0.3;
		// aurora: vertical curtains above the northern horizon (north = -Z)
		if (aurora > 0.01 && up > 0.02) {
			vec2 ap = d.xz / (d.y + 0.15);
			float band = fbm(vec2(ap.x * 0.7 + TIME * 0.02, ap.y * 0.25));
			float curtain = smoothstep(0.45, 0.9, band) * smoothstep(0.02, 0.25, up) * smoothstep(0.85, 0.3, up);
			float north = smoothstep(0.3, -0.5, d.z);
			float rays = 0.6 + 0.4 * noise(vec2(ap.x * 12.0, TIME * 0.3));
			vec3 ac = mix(vec3(0.1, 0.95, 0.5), vec3(0.6, 0.25, 0.9), smoothstep(0.1, 0.45, up));
			col += ac * curtain * north * rays * aurora * night * 1.3 * (1.0 - clouds);
		}
	}
	// clouds on a flat layer
	if (up > 0.0 && clouds > 0.01) {
		vec2 cp = d.xz / (d.y + 0.08) * 1.5 + vec2(cloud_time * 0.01, cloud_time * 0.004);
		float n = fbm(cp);
		float c = smoothstep(1.0 - clouds * 0.95, 1.15 - clouds * 0.6, n + clouds * 0.25);
		float lit = clamp(dot(normalize(sun_dir), vec3(0, 1, 0)) * 2.0 + 0.3, 0.15, 1.0);
		vec3 cc = cloud_col * mix(0.55, 1.0, fbm(cp * 2.0 + 7.0)) * mix(0.25, 1.0, lit);
		col = mix(col, cc, c * smoothstep(0.0, 0.12, up));
	}
	col = mix(col, horizon, haze * (1.0 - smoothstep(0.0, 0.5, up)) * 0.8);
	COLOR = col;
}
