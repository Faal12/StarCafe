using System.Threading.Tasks;
using Godot;

/// <summary>
/// Makes a picture look drawn by hand instead of rendered by an AI: fine detail is smoothed into flat brush areas
/// (a Kuwahara filter), thin ink lines follow the shapes and the silhouette, and a light paper grain goes over it.
/// The filter runs once per picture on the graphics card (a hidden viewport renders it a single time) and returns a
/// normal texture, so nothing is recalculated per frame. Pictures on a green screen can be keyed in the same pass.
/// </summary>
public static class HandDrawnFilter
{
	private const string Code = @"
shader_type canvas_item;
render_mode unshaded, blend_disabled;

uniform sampler2D tex : filter_linear;
uniform vec2 px = vec2(0.001);
uniform bool key_green = false;
uniform float ink = 0.65;
uniform float ink_from = 0.12;
uniform float ink_to = 0.40;
uniform float grain = 0.07;
uniform vec4 ink_color : source_color = vec4(0.10, 0.07, 0.06, 1.0);

const int R = 4;

vec4 src(vec2 uv) {
	vec4 c = texture(tex, uv);
	if (key_green) {
		float g = c.g - max(c.r, c.b);
		c.a *= 1.0 - smoothstep(0.12, 0.32, g);
		c.g = min(c.g, max(c.r, c.b) + 0.06);
	}
	return c;
}

float lum(vec4 c) { return dot(c.rgb, vec3(0.299, 0.587, 0.114)) * c.a; }

float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void fragment() {
	// Kuwahara: of the four quadrants around the pixel, take the mean colour of the calmest one.
	// Fine noise and AI micro-detail turn into flat strokes; edges between shapes stay.
	vec3 best = vec3(0.0);
	float bestA = 0.0;
	float bestSigma = 1e9;
	for (int q = 0; q < 4; q++) {
		vec2 dir = vec2(q == 1 || q == 3 ? 1.0 : -1.0, q >= 2 ? 1.0 : -1.0);
		vec3 sum = vec3(0.0);
		vec3 sq = vec3(0.0);
		float a = 0.0;
		for (int x = 0; x <= R; x++) {
			for (int y = 0; y <= R; y++) {
				vec4 c = src(UV + dir * vec2(float(x), float(y)) * px);
				vec3 p = c.rgb * c.a;
				sum += p;
				sq += p * p;
				a += c.a;
			}
		}
		float n = float((R + 1) * (R + 1));
		vec3 mean = sum / n;
		vec3 v = sq / n - mean * mean;
		float sigma = v.r + v.g + v.b;
		if (sigma < bestSigma) {
			bestSigma = sigma;
			best = mean;
			bestA = a / n;
		}
	}
	vec3 col = best / max(bestA, 0.001);
	float alpha = bestA;

	// Ink: a thin line where the brightness (or the silhouette) changes sharply.
	vec2 o = px * 1.3;
	float tl = lum(src(UV + vec2(-o.x, -o.y)));
	float t  = lum(src(UV + vec2(0.0, -o.y)));
	float tr = lum(src(UV + vec2(o.x, -o.y)));
	float l  = lum(src(UV + vec2(-o.x, 0.0)));
	float r  = lum(src(UV + vec2(o.x, 0.0)));
	float bl = lum(src(UV + vec2(-o.x, o.y)));
	float b  = lum(src(UV + vec2(0.0, o.y)));
	float br = lum(src(UV + vec2(o.x, o.y)));
	float gx = (tr + 2.0 * r + br) - (tl + 2.0 * l + bl);
	float gy = (bl + 2.0 * b + br) - (tl + 2.0 * t + tr);
	float edge = sqrt(gx * gx + gy * gy);
	float line = smoothstep(ink_from, ink_to, edge) * ink;
	// Lines wobble a little in strength, like a hand-held pen.
	line *= 0.75 + 0.5 * hash(floor(UV / px / 6.0));
	col = mix(col, ink_color.rgb, line);
	alpha = max(alpha, line * src(UV).a);

	// Paper: fine grain plus a coarser fibre pattern.
	float fine = hash(floor(UV / px)) - 0.5;
	float fibre = hash(floor(UV / px / 4.0) + 7.0) - 0.5;
	col *= 1.0 + (fine * 0.6 + fibre * 0.4) * grain;

	COLOR = vec4(clamp(col, 0.0, 1.0), alpha);
}";

	private static Shader _shader;

	/// <summary>
	/// Renders <paramref name="source"/> once through the filter and returns the result. <paramref name="host"/> must be in
	/// the scene tree (the hidden viewport is its child for two frames). Returns the source unchanged if anything fails.
	/// </summary>
	public static async Task<Texture2D> BakeAsync(Node host, Texture2D source, bool keyGreen, float ink = 0.65f)
	{
		if (source == null || host == null || !host.IsInsideTree())
		{
			return source;
		}
		Vector2I size = new Vector2I(source.GetWidth(), source.GetHeight());
		_shader ??= new Shader { Code = Code };
		var material = new ShaderMaterial { Shader = _shader };
		material.SetShaderParameter("tex", source);
		material.SetShaderParameter("px", new Vector2(1f / size.X, 1f / size.Y));
		material.SetShaderParameter("key_green", keyGreen);
		material.SetShaderParameter("ink", ink);

		var viewport = new SubViewport
		{
			Size = size,
			TransparentBg = true,
			Disable3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
			RenderTargetClearMode = SubViewport.ClearMode.Always
		};
		var picture = new TextureRect
		{
			Texture = source,
			Size = size,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			Material = material
		};
		viewport.AddChild(picture);
		host.AddChild(viewport);
		try
		{
			// Rendered on the next frame; read it back after that frame was drawn.
			await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			Image image = viewport.GetTexture().GetImage();
			return image == null || image.IsEmpty() ? source : ImageTexture.CreateFromImage(image);
		}
		finally
		{
			viewport.QueueFree();
		}
	}
}
