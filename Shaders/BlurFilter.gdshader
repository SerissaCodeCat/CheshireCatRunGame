/**
 * Blurs whatever is drawn behind this node, used as the pause menu background.
 * Works by sampling the screen texture at a lower-detail mipmap level.
 */
shader_type canvas_item;
uniform sampler2D SCREEN_TEXTURE: hint_screen_texture, filter_linear_mipmap;

/**
 * How blurred the background is: the mipmap level-of-detail bias used when sampling the screen.
 * 0 is sharp; each step of 1 roughly halves the detail. Animated by the pause menu.
 */
uniform float LevelOfDistortion: hint_range(0.0, 5.0, 0.1) = 0.0;

void fragment() {
	// Called for every pixel the material is visible on.
	vec4 color = texture(SCREEN_TEXTURE, SCREEN_UV, LevelOfDistortion);
	COLOR = color;
}
