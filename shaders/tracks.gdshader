// Animal sign decals. INSTANCE_CUSTOM: r = kind/16, g = freshness 0..1, b = highlight, a = random.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
uniform float snow = 0.0;
varying vec4 cd;
void vertex() { cd = INSTANCE_CUSTOM; }
float ell(vec2 p, vec2 c, vec2 r) { vec2 d = (p - c) / r; return 1.0 - smoothstep(0.75, 1.0, dot(d, d)); }
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	int k = int(cd.r * 16.0 + 0.5);
	float a = 0.0;
	vec3 col = mix(vec3(0.16, 0.12, 0.08), vec3(0.45, 0.5, 0.6), snow);
	if (k == 0) { // hoof: two crescents
		a = max(ell(p, vec2(-0.28, 0.05), vec2(0.22, 0.55)), ell(p, vec2(0.28, 0.05), vec2(0.22, 0.55)));
		a *= 1.0 - ell(p, vec2(0.0, -0.5), vec2(0.15, 0.2));
	} else if (k == 1) { // paw: pad + four toes
		a = ell(p, vec2(0.0, -0.25), vec2(0.38, 0.32));
		a = max(a, ell(p, vec2(-0.42, 0.25), vec2(0.15, 0.18))); a = max(a, ell(p, vec2(-0.15, 0.48), vec2(0.15, 0.18)));
		a = max(a, ell(p, vec2(0.15, 0.48), vec2(0.15, 0.18))); a = max(a, ell(p, vec2(0.42, 0.25), vec2(0.15, 0.18)));
	} else if (k == 2) { // bird: three toes
		for (int i = -1; i <= 1; i++) { vec2 d = normalize(vec2(float(i) * 0.6, 1.0)); float t = clamp(dot(p + vec2(0, 0.5), d), 0.0, 1.2); a = max(a, 1.0 - smoothstep(0.05, 0.12, length(p + vec2(0, 0.5) - d * t))); }
	} else if (k == 3) { // boot
		a = max(ell(p, vec2(0.0, 0.3), vec2(0.42, 0.55)), ell(p, vec2(0.0, -0.55), vec2(0.36, 0.33)));
	} else if (k == 4) { // droppings
		for (int i = 0; i < 6; i++) { float fi = float(i); a = max(a, ell(p, vec2(sin(fi * 2.4 + cd.a * 6.0) * 0.4, cos(fi * 1.7 + cd.a * 4.0) * 0.4), vec2(0.17))); }
		col = vec3(0.12, 0.09, 0.05);
	} else if (k == 5) { // blood
		a = ell(p, vec2(0.0), vec2(0.6, 0.45)) * (0.6 + 0.4 * sin(p.x * 9.0 + cd.a * 20.0));
		a = max(a, ell(p, vec2(0.55, 0.4), vec2(0.15)));
		col = vec3(0.42, 0.02, 0.02);
	} else if (k == 6) { // bed: flattened patch
		a = ell(p, vec2(0.0), vec2(0.95, 0.6)) * 0.55;
		col = mix(vec3(0.3, 0.28, 0.16), vec3(0.6, 0.62, 0.66), snow);
	} else { // feeding / scuffs
		a = ell(p, vec2(0.0), vec2(0.8, 0.7)) * (0.4 + 0.3 * sin(p.x * 7.0 + p.y * 5.0));
		col = vec3(0.2, 0.15, 0.08);
	}
	float fresh = cd.g;
	ALBEDO = mix(col, vec3(1.0, 0.85, 0.3), cd.b * 0.45);
	ALPHA = a * (0.25 + 0.6 * fresh) * (0.7 + snow * 0.5) + a * cd.b * 0.35;
}
