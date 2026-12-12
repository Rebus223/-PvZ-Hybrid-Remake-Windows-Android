shader_type canvas_item;

uniform float highlight_strength : hint_range(-0.2, 0.3) = 0.0;

// Wood sign outline in the original 1141 x 1378 texture. The post and tools
// remain outside this region; texture alpha still controls the visible edge.
const vec2 SIGN_OUTLINE[14] = vec2[14](
	vec2(284.0, 244.0), vec2(328.0, 193.0), vec2(510.0, 161.0),
	vec2(654.0, 131.0), vec2(790.0, 77.0), vec2(880.0, 86.0),
	vec2(955.0, 212.0), vec2(963.0, 412.0), vec2(905.0, 460.0),
	vec2(650.0, 480.0), vec2(540.0, 504.0),
	vec2(395.0, 538.0), vec2(334.0, 527.0), vec2(289.0, 320.0)
);

void fragment() {
	vec2 point = UV * vec2(1141.0, 1378.0);
	bool inside = false;
	for (int i = 0; i < 14; i++) {
		vec2 a = SIGN_OUTLINE[i];
		vec2 b = SIGN_OUTLINE[(i + 1) % 14];
		if ((a.y > point.y) != (b.y > point.y)) {
			float crossing = a.x + (point.y - a.y) * (b.x - a.x) / (b.y - a.y);
			if (point.x < crossing) inside = !inside;
		}
	}
	COLOR.rgb *= 1.0 + (inside ? highlight_strength : 0.0);
}
