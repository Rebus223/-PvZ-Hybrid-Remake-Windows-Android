shader_type canvas_item;

#include "AdobeAnimateTextureSampling.gdshaderinc"
#include "res://addons/AdobeAnimateEditor/Rendering/AdobeAnimateAlphaSampling.gdshaderinc"

// 掉落部件共用的动画图集数组。
uniform sampler2DArray atlas_texture_array : source_color, filter_linear, repeat_disable;
varying vec4 tint;

void vertex() {
	tint = COLOR;
}

// 掉落部件和替换贴图使用与角色本体相同的放大采样。
void fragment() {
	if (UV.x < 0.0) {
		vec2 sample_uv = vec2(-UV.x - 1.0, UV.y);
		#include "res://addons/AdobeAnimateEditor/Rendering/AdobeAnimateCanvasTextureSample.gdshaderinc"
		COLOR = sample_color * tint;
	} else {
		float atlas_layer = floor(UV.y);
		vec2 atlas_uv = animation_sample_uv(
			vec2(UV.x, UV.y - atlas_layer),
			vec2(textureSize(atlas_texture_array, 0).xy));
		COLOR = sample_animation_atlas(atlas_texture_array, atlas_uv, int(atlas_layer)) * tint;
	}
}
