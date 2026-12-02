using System;
using Godot;

/// <summary>
/// The common frame of the generator mini-games: dimmed screen, holo panel with title, timer pill and a short
/// instruction, then the game area, a status line and the buttons. Also small drawing helpers (stars, screws, shake).
/// </summary>
public sealed class MinigameShell
{
	public Control Root { get; private set; }

	public VBoxContainer Body { get; private set; }

	public Label Timer { get; private set; }

	public Label Status { get; private set; }

	public HBoxContainer Buttons { get; private set; }

	public static MinigameShell Build(CanvasLayer layer, string title, string instruction)
	{
		MinigameShell shell = new MinigameShell();
		Control root = new Control { Theme = UiTheme.Get() };
		root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(root);
		ColorRect dim = new ColorRect { Color = new Color(0f, 0.02f, 0.04f, 0.78f) };
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(dim);
		CenterContainer center = new CenterContainer();
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(center);
		PanelContainer frame = new PanelContainer();
		frame.AddThemeStyleboxOverride("panel", Holo.Panel(18));
		center.AddChild(frame);
		VBoxContainer box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 10);
		frame.AddChild(box);

		HBoxContainer header = new HBoxContainer();
		box.AddChild(header);
		Label caption = Holo.Caption(title, 13);
		caption.AddThemeColorOverride("font_color", Holo.Accent);
		caption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		header.AddChild(caption);
		PanelContainer pill = new PanelContainer();
		StyleBoxFlat pillStyle = new StyleBoxFlat { BgColor = new Color(0.02f, 0.05f, 0.07f, 0.9f), BorderColor = Holo.Line, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 2, ContentMarginBottom = 2 };
		pillStyle.SetBorderWidthAll(1);
		pillStyle.SetCornerRadiusAll(10);
		pill.AddThemeStyleboxOverride("panel", pillStyle);
		header.AddChild(pill);
		shell.Timer = Holo.Caption("", 15);
		pill.AddChild(shell.Timer);

		Label text = Holo.Text_(instruction, 13, Holo.TextDim);
		text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		text.CustomMinimumSize = new Vector2(560f, 0f);
		box.AddChild(text);

		shell.Body = new VBoxContainer();
		box.AddChild(shell.Body);

		shell.Status = Holo.Text_(" ", 15, Holo.Accent);
		shell.Status.HorizontalAlignment = HorizontalAlignment.Center;
		box.AddChild(shell.Status);

		shell.Buttons = new HBoxContainer();
		shell.Buttons.AddThemeConstantOverride("separation", 10);
		box.AddChild(shell.Buttons);
		shell.Root = root;
		return shell;
	}

	public Button AddButton(string text, Action pressed, bool expand = true)
	{
		Button button = Holo.Button(text);
		button.FocusMode = Control.FocusModeEnum.None; // keys belong to the game, not to the buttons
		if (expand)
		{
			button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		}
		button.Pressed += pressed;
		Buttons.AddChild(button);
		return button;
	}

	/// <summary>Shows the remaining time; red and pulsing in the last <paramref name="warnBelow"/> seconds.</summary>
	public void ShowTime(double seconds, double warnBelow)
	{
		int whole = Mathf.Max(0, Mathf.CeilToInt(seconds));
		Timer.Text = $"{whole / 60}:{whole % 60:00}";
		bool warn = seconds < warnBelow;
		float pulse = warn ? 0.6f + 0.4f * Mathf.Sin((float)Time.GetTicksMsec() / 90f) : 1f;
		Timer.AddThemeColorOverride("font_color", warn ? new Color(1f, 0.45f, 0.4f, pulse) : Holo.Accent);
	}

	public void Say(string text, Color color)
	{
		Status.Text = text;
		Status.AddThemeColorOverride("font_color", color);
	}

	// ───────────── drawing helpers ─────────────

	/// <summary>Three stars, <paramref name="filled"/> of them lit; <paramref name="reveal"/> 0..1 pops them in one after another.</summary>
	public static void DrawStars(CanvasItem canvas, Vector2 center, int filled, float reveal, float size = 22f)
	{
		for (int i = 0; i < 3; i++)
		{
			float t = Mathf.Clamp(reveal * 3f - i, 0f, 1f);
			float pop = t <= 0f ? 0f : 1f + 0.35f * Mathf.Sin(t * Mathf.Pi);
			Vector2 c = center + new Vector2((i - 1) * size * 2.3f, 0f);
			DrawStar(canvas, c, size, new Color(1f, 1f, 1f, 0.12f));
			if (i < filled && t > 0f)
			{
				DrawStar(canvas, c, size * pop * 1.25f, new Color(Holo.Strong, 0.25f));
				DrawStar(canvas, c, size * pop, Holo.Strong);
			}
		}
	}

	private static void DrawStar(CanvasItem canvas, Vector2 c, float r, Color color)
	{
		Vector2[] points = new Vector2[10];
		for (int i = 0; i < 10; i++)
		{
			float angle = -Mathf.Pi / 2f + i * Mathf.Pi / 5f;
			points[i] = c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (i % 2 == 0 ? r : r * 0.45f);
		}
		canvas.DrawColoredPolygon(points, color);
	}

	/// <summary>A small slotted screw head.</summary>
	public static void DrawScrew(CanvasItem canvas, Vector2 c, float r, float angle)
	{
		canvas.DrawCircle(c, r + 1f, new Color(0f, 0f, 0f, 0.45f));
		canvas.DrawCircle(c, r, new Color(0.42f, 0.47f, 0.52f));
		canvas.DrawCircle(c - new Vector2(r * 0.3f, r * 0.3f), r * 0.45f, new Color(1f, 1f, 1f, 0.18f));
		Vector2 d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r * 0.8f;
		canvas.DrawLine(c - d, c + d, new Color(0.12f, 0.14f, 0.16f), 1.5f);
	}

	/// <summary>A jagged electric arc from <paramref name="a"/> to <paramref name="b"/>.</summary>
	public static void DrawArcBolt(CanvasItem canvas, Vector2 a, Vector2 b, RandomNumberGenerator rng, Color color, float width, int segments = 6, float jitter = 7f)
	{
		Vector2[] points = new Vector2[segments + 1];
		Vector2 normal = (b - a).Orthogonal().Normalized();
		for (int i = 0; i <= segments; i++)
		{
			float t = (float)i / segments;
			float offset = i == 0 || i == segments ? 0f : rng.RandfRange(-jitter, jitter);
			points[i] = a.Lerp(b, t) + normal * offset;
		}
		canvas.DrawPolyline(points, new Color(color, color.A * 0.35f), width * 3f);
		canvas.DrawPolyline(points, color, width);
	}
}

/// <summary>Decaying screen shake for a game area.</summary>
public sealed class Shake
{
	private float _strength;

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	public void Kick(float strength) => _strength = Mathf.Max(_strength, strength);

	/// <summary>Offset for this frame; decays over about a quarter second.</summary>
	public Vector2 Next(float delta)
	{
		_strength = Mathf.MoveToward(_strength, 0f, delta * 40f);
		return _strength <= 0.01f ? Vector2.Zero : new Vector2(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f)) * _strength;
	}
}
