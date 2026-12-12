shader_type canvas_item;

#include "AdobeAnimateTextureSampling.gdshaderinc"
#include "res://addons/AdobeAnimateEditor/Rendering/AdobeAnimateAlphaSampling.gdshaderinc"

varying vec4 tint;

void vertex() {
	tint = COLOR;
}

void fragment() {
	vec2 sample_uv = UV;
	#include "res://addons/AdobeAnimateEditor/Rendering/AdobeAnimateCanvasTextureSample.gdshaderinc"
	COLOR = sample_color * tint;
}
