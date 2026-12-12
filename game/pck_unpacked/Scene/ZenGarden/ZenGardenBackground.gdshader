shader_type canvas_item;
render_mode unshaded;

uniform vec2 canvas_extent = vec2(1.0);
uniform float artwork_width = 1.0;

void fragment() {
	vec2 garden_uv = (UV - vec2(0.5)) * canvas_extent / vec2(artwork_width, 1.0) + vec2(0.5);
	vec2 edge = clamp(garden_uv, vec2(0.0), vec2(1.0));
	vec2 outside = garden_uv - edge;
	float distance_from_edge = length(outside * vec2(1.0, 0.75));
	if (distance_from_edge > 0.0) {
		// Show only a softened reflection near the edge, even in very wide windows.
		vec2 mirrored = edge - outside / (1.0 + abs(outside) * 6.0);
		float softness = smoothstep(0.0, 0.12, distance_from_edge);
		vec2 blur = vec2(0.0225, 0.03) * softness;
		vec4 base = texture(TEXTURE, mirrored);
		vec4 neighbors = texture(TEXTURE, mirrored + blur) + texture(TEXTURE, mirrored - blur)
			+ texture(TEXTURE, mirrored + vec2(blur.x, -blur.y)) + texture(TEXTURE, mirrored + vec2(-blur.x, blur.y));
		COLOR = (base * 0.4 + neighbors * 0.15) * vec4(vec3(1.0 - softness * 0.18), 1.0);
	} else {
		COLOR = texture(TEXTURE, garden_uv);
	}
}
