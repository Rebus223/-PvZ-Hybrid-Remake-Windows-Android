sample_uv = animation_sample_uv(sample_uv, 1.0 / TEXTURE_PIXEL_SIZE);
vec4 sample_color = texture(TEXTURE, sample_uv);
if (sample_color.a > 0.0 && sample_color.a < 0.999) {
	ivec2 size = textureSize(TEXTURE, 0);
	vec2 texel = sample_uv * vec2(size) - vec2(0.5);
	ivec2 first = ivec2(floor(texel));
	ivec2 last = size - ivec2(1);
	sample_color = mix_alpha_weighted(
		texelFetch(TEXTURE, clamp(first, ivec2(0), last), 0),
		texelFetch(TEXTURE, clamp(first + ivec2(1, 0), ivec2(0), last), 0),
		texelFetch(TEXTURE, clamp(first + ivec2(0, 1), ivec2(0), last), 0),
		texelFetch(TEXTURE, clamp(first + ivec2(1), ivec2(0), last), 0),
		fract(texel));
}
