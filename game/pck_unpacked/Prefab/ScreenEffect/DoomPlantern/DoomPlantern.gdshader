shader_type canvas_item;

// 起爆时金白闪光向外展开，随后由柔和的金色光雾和光束持续照亮全场。
// 时间由战斗推进，暂停、存读档和联机状态均沿用光效自身的时间。
uniform vec2 glowCenter = vec2(0.5);
uniform float glowRadius = 0.2;
uniform float glowStrength : hint_range(0.0, 1.0) = 0.0;
uniform float glowProgress : hint_range(0.0, 1.0) = 0.0;
uniform float glowCoverage : hint_range(0.0, 1.0) = 0.0;
uniform float glowTime = 0.0;
uniform vec2 effectSize = vec2(1080.0, 600.0);

float flowing_light(vec2 p, float time) {
	// 连续曲面代替方格插值噪声，避免大面积低频雾光显露棋盘状明暗块。
	float bend = sin(dot(p, vec2(1.7, -2.3)) - time * 0.13);
	float broad = sin(dot(p, vec2(3.1, 2.3)) + time * 0.19 + bend * 0.9);
	float detail = sin(dot(p, vec2(-2.4, 4.3)) - time * 0.16 + broad * 0.6);
	return 0.5 + broad * 0.25 + detail * 0.15;
}

void fragment() {
	float aspect = effectSize.x / max(effectSize.y, 1.0);
	vec2 p = UV * vec2(aspect, 1.0);
	float dist = length((UV - glowCenter) * vec2(aspect, 1.0));
	float radius = max(glowRadius, 0.001);
	float reveal = 1.0 - smoothstep(radius - 0.08, radius + 0.06, dist);
	reveal = mix(reveal, 1.0, smoothstep(0.8, 1.0, glowCoverage));
	float mist = flowing_light(p, glowTime);
	// 椭圆形的柔光渐变不沿屏幕四边勾出矩形；中央薄、四周稍亮。
	vec2 vignette = (UV - vec2(0.5)) * 2.0;
	float edge = smoothstep(0.22, 1.7, dot(vignette * vec2(0.84, 1.0), vignette));
	float top_light = exp(-UV.y * 3.4);
	// 少量宽而淡的扇形光束缓慢游动，不遮住角色，也不形成等距的条纹。
	float fan = (p.x - aspect * 0.42) / (0.6 + UV.y * 0.65);
	fan += 0.045 * sin(UV.y * 4.2 - glowTime * 0.22);
	float shafts = pow(0.5 + 0.5 * sin(fan * 11.0 + glowTime * 0.12
		+ 0.65 * sin(fan * 5.3 - glowTime * 0.09)), 4.0);
	float haze = (0.045 + mist * 0.035 + edge * (0.11 + mist * 0.07)
		+ shafts * (0.035 + top_light * 0.055)) * reveal;
	float ring = exp(-pow((dist - radius) / 0.10, 2.0)) * (1.0 - glowProgress) * 0.40;
	float flash = exp(-dist * 2.8) * pow(1.0 - glowProgress, 3.0) * 0.60;
	vec3 gold = mix(vec3(1.0, 0.86, 0.40), vec3(1.0, 0.98, 0.78), 0.45 + mist * 0.5);
	vec3 color = mix(gold, vec3(1.0, 0.99, 0.88), clamp(flash * 2.0 + ring + shafts * 0.12, 0.0, 1.0));
	COLOR = vec4(color, clamp((haze + ring + flash) * glowStrength, 0.0, 0.68));
}
