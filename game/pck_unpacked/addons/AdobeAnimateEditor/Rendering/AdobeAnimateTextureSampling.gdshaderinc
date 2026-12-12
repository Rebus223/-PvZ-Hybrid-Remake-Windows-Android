// 放大时收窄混色范围，至少保留半个纹素的平滑过渡。原尺寸和缩小时沿用线性采样。
vec2 animation_sample_uv(vec2 uv, vec2 image_size) {
	vec2 texel = uv * image_size;
	vec2 footprint = clamp(fwidth(texel), vec2(0.5), vec2(1.0));
	vec2 boundary = floor(texel + 0.5);
	return (boundary + clamp((texel - boundary) / footprint, vec2(-0.5), vec2(0.5))) / image_size;
}
