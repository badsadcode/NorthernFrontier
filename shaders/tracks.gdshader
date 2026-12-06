// Animal sign decals. INSTANCE_CUSTOM: r = kind/16, g = freshness 0..1, b = highlight, a = sub-kind * 0.2 + random * 0.19
// (blood sub-kinds, Tracks.cs: 1 plain, 2 bright frothy, 3 dark gut, 4 sparse drops; a bed with sub > 0 has blood in it).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
uniform float snow = 0.0;
varying vec4 cd;
varying float sub;
varying float rnd;
void vertex() { cd = INSTANCE_CUSTOM; sub = floor(cd.a * 5.0 + 0.001); rnd = fract(cd.a * 5.0) / 0.95; }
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
	} else if (k == 5) { // blood: an irregular splash with droplets flung around it, or just drops
		float ang = atan(p.y, p.x), rr = length(p);
		float edge = 0.42 + 0.12 * sin(ang * 3.0 + rnd * 11.0) + 0.07 * sin(ang * 7.0 + rnd * 23.0);
		float main = 1.0 - smoothstep(edge - 0.06, edge, rr);
		float drops = 0.0;
		for (int i = 0; i < 5; i++) { float fi = float(i); vec2 c = vec2(sin(fi * 2.4 + rnd * 9.0), cos(fi * 1.9 + rnd * 7.0)) * (0.55 + 0.3 * fract(fi * 0.37 + rnd)); drops = max(drops, ell(p, c, vec2(0.07 + 0.05 * fract(fi * 0.71 + rnd)))); }
		col = vec3(0.34, 0.02, 0.02);
		if (sub > 3.5) { a = drops; col = vec3(0.38, 0.02, 0.02); }                                   // sparse drops
		else {
			a = max(main * (0.8 + 0.2 * sin(rr * 18.0 + rnd * 5.0)), drops);
			if (sub > 1.5 && sub < 2.5) {                                                              // bright, frothy
				col = vec3(0.62, 0.05, 0.07);
				float froth = step(0.7, fract(sin(dot(floor(p * 14.0), vec2(12.9, 78.2))) * 437.5)) * main;
				col = mix(col, vec3(0.8, 0.42, 0.42), froth * 0.6);
			}
			if (sub > 2.5 && sub < 3.5) {                                                              // dark, flecked
				col = vec3(0.17, 0.03, 0.02);
				float fleck = step(0.8, fract(sin(dot(floor(p * 7.0), vec2(12.9, 78.2))) * 437.5)) * main;
				col = mix(col, vec3(0.2, 0.18, 0.06), fleck);
			}
		}
	} else if (k == 6) { // bed: flattened patch (with a blood stain when a wounded animal lay here)
		a = ell(p, vec2(0.0), vec2(0.95, 0.6)) * 0.55;
		col = mix(vec3(0.3, 0.28, 0.16), vec3(0.6, 0.62, 0.66), snow);
		if (sub > 0.5) {
			// a soaked, uneven stain where the wound lay against the ground
			vec2 q = (p - vec2(0.1, -0.05)) / vec2(0.5, 0.36); float ang = atan(q.y, q.x);
			float st = 1.0 - smoothstep(0.55, 0.75, length(q) - 0.12 * sin(ang * 4.0 + rnd * 9.0) - 0.06 * sin(ang * 9.0));
			col = mix(col, vec3(0.22, 0.015, 0.015), st); a = max(a, st * 0.9);
		}
	} else { // feeding / scuffs
		a = ell(p, vec2(0.0), vec2(0.8, 0.7)) * (0.4 + 0.3 * sin(p.x * 7.0 + p.y * 5.0));
		col = vec3(0.2, 0.15, 0.08);
	}
	float fresh = cd.g;
	ALBEDO = mix(col, vec3(1.0, 0.85, 0.3), cd.b * 0.45);
	ALPHA = a * (0.25 + 0.6 * fresh) * (0.7 + snow * 0.5) + a * cd.b * 0.35;
}
