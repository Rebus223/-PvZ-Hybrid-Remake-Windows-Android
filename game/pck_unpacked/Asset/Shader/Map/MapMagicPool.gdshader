shader_type canvas_item;

uniform sampler2D pool_mask : filter_linear, repeat_disable;
uniform sampler2D refraction_map : filter_linear, repeat_enable;
uniform sampler2D caustic_map : filter_linear, repeat_enable;
uniform float refraction_strength : hint_range(0.0, 0.02) = 0.004;
uniform float caustic_strength : hint_range(0.0, 0.3) = 0.08;
// Advanced by TowerDefenseMap so pausing and restoring a battle preserves the water.
uniform float timer = 0.0;

varying vec4 sprite_modulate;

void vertex() {
	sprite_modulate = COLOR;
}

void fragment() {
	float mask = texture(pool_mask, UV).r;
	// Keep the shoreline still and prevent refraction from sampling outside the pool.
	vec2 margin = vec2(0.012, 0.018);
	float interior = min(min(texture(pool_mask, UV + vec2(margin.x, 0.0)).r,
		texture(pool_mask, UV - vec2(margin.x, 0.0)).r),
		min(texture(pool_mask, UV + vec2(0.0, margin.y)).r,
		texture(pool_mask, UV - vec2(0.0, margin.y)).r));
	vec2 noise_uv = UV * vec2(2.0, 1.4);
	vec2 offset = vec2(
		texture(refraction_map, noise_uv + vec2(timer, timer * 0.6)).r,
		texture(refraction_map, noise_uv + vec2(0.37 - timer * 0.7, timer)).r) - 0.5;
	vec4 water = texture(TEXTURE, UV + offset * refraction_strength * interior);
	float caustic_a = texture(caustic_map, UV + vec2(timer * 0.12, timer * 0.08)).r;
	float caustic_b = texture(caustic_map, UV * vec2(1.1, 1.05) + vec2(-timer * 0.09, timer * 0.06)).r;
	water.rgb += vec3(0.55, 0.9, 1.0) * min(caustic_a, caustic_b) * caustic_strength * interior;
	COLOR = vec4(water.rgb, mask) * sprite_modulate;
}
