shader_type canvas_item;

// 原版素材将颜色和透明度分开保存，直接读取灰度蒙版以保留水圈内外的透光效果。
uniform sampler2D alpha_mask : filter_linear, repeat_disable;

// 保留画布颜色和层级，只用原始蒙版补入透明度。
void fragment() {
	COLOR.a *= texture(alpha_mask, UV).r;
}
