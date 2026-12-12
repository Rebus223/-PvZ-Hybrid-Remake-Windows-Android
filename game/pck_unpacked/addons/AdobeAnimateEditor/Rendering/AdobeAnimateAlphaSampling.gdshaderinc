vec4 mix_alpha_weighted(vec4 top_left, vec4 top_right, vec4 bottom_left, vec4 bottom_right, vec2 fraction) {
	top_left.rgb *= top_left.a;
	top_right.rgb *= top_right.a;
	bottom_left.rgb *= bottom_left.a;
	bottom_right.rgb *= bottom_right.a;
	vec4 color = mix(
		mix(top_left, top_right, fraction.x),
		mix(bottom_left, bottom_right, fraction.x),
		fraction.y);
	color.rgb /= max(color.a, 0.00001);
	return color;
}

vec4 sample_animation_texture(sampler2D source, vec2 uv) {
	vec4 color = texture(source, uv);
	// Opaque and empty texels need only the hardware sample.
	if (color.a > 0.0 && color.a < 0.999) {
		ivec2 size = textureSize(source, 0);
		vec2 texel = uv * vec2(size) - vec2(0.5);
		ivec2 first = ivec2(floor(texel));
		ivec2 last = size - ivec2(1);
		color = mix_alpha_weighted(
			texelFetch(source, clamp(first, ivec2(0), last), 0),
			texelFetch(source, clamp(first + ivec2(1, 0), ivec2(0), last), 0),
			texelFetch(source, clamp(first + ivec2(0, 1), ivec2(0), last), 0),
			texelFetch(source, clamp(first + ivec2(1), ivec2(0), last), 0),
			fract(texel));
	}
	return color;
}

vec4 sample_animation_atlas(sampler2DArray source, vec2 uv, int layer) {
	vec4 color = texture(source, vec3(uv, float(layer)));
	if (color.a > 0.0 && color.a < 0.999) {
		ivec2 size = textureSize(source, 0).xy;
		vec2 texel = uv * vec2(size) - vec2(0.5);
		ivec2 first = ivec2(floor(texel));
		ivec2 last = size - ivec2(1);
		color = mix_alpha_weighted(
			texelFetch(source, ivec3(clamp(first, ivec2(0), last), layer), 0),
			texelFetch(source, ivec3(clamp(first + ivec2(1, 0), ivec2(0), last), layer), 0),
			texelFetch(source, ivec3(clamp(first + ivec2(0, 1), ivec2(0), last), layer), 0),
			texelFetch(source, ivec3(clamp(first + ivec2(1), ivec2(0), last), layer), 0),
			fract(texel));
	}
	return color;
}
