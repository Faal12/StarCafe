using Godot;

/// <summary>
/// The black market of Thessk in the prologue, as a 2.5D stage: the market behind, Schnorr the Quirr dealer behind his
/// counter, the counter in front, Floki's crate on it, later the headset and the switched-off service robot.
/// The layers drift with the mouse at different speeds. Pictures come from Assets/Prolog/Thessk/ (see
/// Docs/Bildprompts_Prolog.md); a missing picture is replaced by a simple drawn placeholder. Cut-outs may be
/// transparent PNGs or have a pure green background, which a shader removes.
/// Nothing redraws per frame: placeholders draw once, motion is position, scale and modulate.
/// </summary>
public partial class ThesskStage : Control
{
	private const string Folder = "res://Assets/Prolog/Thessk/";
	private const string RobotPath = "res://Assets/Characters/Floki/floki_body.png";

	// Where Floki's two eyes sit on the crate picture (fractions); adjust when the crate picture changes.
	internal static readonly Vector2 LeftEye = new Vector2(0.42f, 0.52f);
	internal static readonly Vector2 RightEye = new Vector2(0.58f, 0.52f);

	private static readonly Color EyeBlue = new Color(0.35f, 0.75f, 1f);
	internal static readonly Color Sand = new Color(0.78f, 0.62f, 0.42f);

	private const string KeyShader = @"
shader_type canvas_item;
// Pure green turns transparent (pictures made on a green screen); transparent PNGs pass unchanged.
void fragment() {
	vec4 c = COLOR;
	float green = c.g - max(c.r, c.b);
	float keep = 1.0 - smoothstep(0.12, 0.32, green);
	c.g = min(c.g, max(c.r, c.b) + 0.06); // no green fringe
	c.a *= keep;
	COLOR = c;
}";

	private static Shader _keyShader;

	private Control _back;
	private Control _dealerBox;
	private TextureRect _dealer;
	private Texture2D[] _dealerFaces;
	private Control _front;
	private Control _crate;
	private Control _leftEye;
	private Control _rightEye;
	private Control _headset;
	private Control _headsetLight;
	private Control _robot;
	private Tween _eyes;
	private Tween _talk;
	private Tween _headsetPulse;
	private string _mood = "";
	private bool _muted;
	private Vector2 _look;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		Modulate = new Color(1, 1, 1, 0);
		Visible = false;

		_back = Layer(Art("thessk_markt"), keyed: false, () => new ThesskMarketPlaceholder(), 1.08f);
		Place(_back, 0f, 0f, 1f, 1f);

		_dealerFaces = new[] { Art("quirr_neutral"), Art("quirr_gierig"), Art("quirr_genervt") };
		_dealerBox = new Control { MouseFilter = MouseFilterEnum.Ignore };
		Place(_dealerBox, 0.355f, 0.10f, 0.645f, 0.86f);
		AddChild(_dealerBox);
		if (_dealerFaces[0] != null)
		{
			_dealer = Picture(_dealerFaces[0], keyed: true);
			_dealer.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
			_dealer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			_dealerBox.AddChild(_dealer);
		}
		else
		{
			var placeholder = new ThesskQuirrPlaceholder();
			placeholder.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			_dealerBox.AddChild(placeholder);
		}
		_dealerBox.Resized += () => _dealerBox.PivotOffset = new Vector2(_dealerBox.Size.X / 2f, _dealerBox.Size.Y);

		_front = Layer(Art("thessk_vordergrund"), keyed: true, () => new ThesskCounterPlaceholder(), 1.05f);
		Place(_front, 0f, 0f, 1f, 1f);

		// Floki's crate stands on the left of the counter.
		_crate = new Control { MouseFilter = MouseFilterEnum.Ignore };
		Place(_crate, 0.16f, 0.40f, 0.40f, 0.78f);
		AddChild(_crate);
		Texture2D crate = Art("floki_kiste");
		Control crateArt = crate != null ? Picture(crate, keyed: true) : new ThesskCratePlaceholder();
		crateArt.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		if (crateArt is TextureRect rect)
		{
			rect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
		}
		_crate.AddChild(crateArt);
		_leftEye = EyeGlow(_crate, LeftEye);
		_rightEye = EyeGlow(_crate, RightEye);

		// The gifts wait outside the picture on the right. Each has an inner "slide" that moves in, while the
		// outer layer follows the mouse like the rest of the counter.
		_robot = new Control { MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
		Place(_robot, 0.76f, 0.30f, 0.95f, 0.745f);
		Control robotSlide = Slide(_robot);
		var robotArt = new TextureRect
		{
			Texture = GD.Load<Texture2D>(RobotPath),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			// switched off: dark, no eyes
			Modulate = new Color(0.55f, 0.55f, 0.6f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		robotArt.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		robotSlide.AddChild(robotArt);
		AddChild(_robot);

		_headset = new Control { MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
		Place(_headset, 0.555f, 0.44f, 0.765f, 0.75f);
		Control headsetSlide = Slide(_headset);
		Texture2D headset = Art("headset");
		Control headsetArt = headset != null ? Picture(headset, keyed: true) : new ThesskHeadsetPlaceholder();
		headsetArt.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		if (headsetArt is TextureRect headsetRect)
		{
			headsetRect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
		}
		headsetSlide.AddChild(headsetArt);
		_headsetLight = Glow(new Color(0.4f, 0.95f, 1f), 26f);
		_headsetLight.Modulate = new Color(1, 1, 1, 0);
		headsetSlide.AddChild(_headsetLight);
		_headsetLight.SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.KeepSize);
		AddChild(_headset);

		// Order: market, dealer, counter, crate, gifts (the robot stands behind the headset).
		MoveChild(_back, 0);
		MoveChild(_dealerBox, 1);
		MoveChild(_front, 2);
		MoveChild(_crate, 3);
		MoveChild(_robot, 4);
		MoveChild(_headset, 5);
	}

	// ---------- what the prologue asks for

	public async void Enter()
	{
		Visible = true;
		Breathe();
		Tween tween = CreateTween();
		tween.TweenProperty(this, "modulate:a", 1f, 1.4f);
		await ToSignal(tween, Tween.SignalName.Finished);
	}

	public void Leave()
	{
		Tween tween = CreateTween();
		tween.TweenProperty(this, "modulate:a", 0f, 0.9f);
		tween.TweenCallback(Callable.From(() => Visible = false));
	}

	/// <summary>neutral, gierig or genervt: the dealer's face changes with a small hop.</summary>
	public void SetMood(string mood)
	{
		if (mood == _mood || string.IsNullOrEmpty(mood))
		{
			return;
		}
		_mood = mood;
		int face = mood switch { "gierig" => 1, "genervt" => 2, _ => 0 };
		if (_dealer != null && _dealerFaces[face] != null)
		{
			_dealer.Texture = _dealerFaces[face];
		}
		else if (_dealerBox.GetChildCount() > 0 && _dealerBox.GetChild(0) is ThesskQuirrPlaceholder placeholder)
		{
			placeholder.Mood = mood;
		}
		Tween hop = CreateTween();
		hop.TweenProperty(_dealerBox, "scale", new Vector2(1.03f, 0.97f), 0.08f);
		hop.TweenProperty(_dealerBox, "scale", Vector2.One, 0.25f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	/// <summary>The dealer talks: a little bobbing while he speaks.</summary>
	public void DealerTalks(bool talking)
	{
		_talk?.Kill();
		_talk = null;
		if (!talking)
		{
			return;
		}
		_talk = CreateTween().SetLoops();
		_talk.TweenProperty(_dealerBox, "rotation_degrees", 1.2f, 0.18f).SetTrans(Tween.TransitionType.Sine);
		_talk.TweenProperty(_dealerBox, "rotation_degrees", -0.8f, 0.22f).SetTrans(Tween.TransitionType.Sine);
		_talk.Finished += () => _dealerBox.RotationDegrees = 0;
	}

	public void DealerStops()
	{
		DealerTalks(false);
		CreateTween().TweenProperty(_dealerBox, "rotation_degrees", 0f, 0.15f);
	}

	/// <summary>Floki talks from the crate: his eyes glow up and pulse. After the speaker is cut, only dimly.</summary>
	public void FlokiTalks(bool talking)
	{
		_eyes?.Kill();
		float low = _muted ? 0.15f : 0.45f;
		float high = _muted ? 0.35f : 1f;
		if (!talking)
		{
			_eyes = CreateTween().SetParallel();
			_eyes.TweenProperty(_leftEye, "modulate:a", low, 0.3f);
			_eyes.TweenProperty(_rightEye, "modulate:a", low, 0.3f);
			return;
		}
		_eyes = CreateTween().SetLoops();
		_eyes.TweenProperty(_leftEye, "modulate:a", high, 0.12f);
		_eyes.Parallel().TweenProperty(_rightEye, "modulate:a", high, 0.12f);
		_eyes.TweenProperty(_leftEye, "modulate:a", high * 0.7f, 0.2f);
		_eyes.Parallel().TweenProperty(_rightEye, "modulate:a", high * 0.7f, 0.2f);
	}

	/// <summary>Floki talks through the headset: its little light pulses.</summary>
	public void HeadsetTalks(bool talking)
	{
		_headsetPulse?.Kill();
		if (!talking)
		{
			_headsetPulse = CreateTween();
			_headsetPulse.TweenProperty(_headsetLight, "modulate:a", 0.35f, 0.3f);
			return;
		}
		_headsetPulse = CreateTween().SetLoops();
		_headsetPulse.TweenProperty(_headsetLight, "modulate:a", 1f, 0.15f);
		_headsetPulse.TweenProperty(_headsetLight, "modulate:a", 0.5f, 0.25f);
	}

	/// <summary>The dealer throws in the headset and the old service robot: both slide in onto the counter.</summary>
	public void ShowGifts()
	{
		Tween tween = CreateTween().SetParallel();
		foreach (Control gift in new[] { _robot, _headset })
		{
			Control slide = gift.GetChild<Control>(0);
			slide.Position = new Vector2(Size.X * 0.25f, 0);
			tween.TweenProperty(gift, "modulate:a", 1f, 0.6f);
			tween.TweenProperty(slide, "position:x", 0f, 0.9f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).SetDelay(gift == _headset ? 0.25f : 0f);
		}
		tween.TweenProperty(_headsetLight, "modulate:a", 0.35f, 0.5f).SetDelay(0.9f);
	}

	/// <summary>The dealer cuts Floki's speaker: a spark, the eyes go dim.</summary>
	public void Mute()
	{
		_muted = true;
		Control spark = Glow(new Color(1f, 0.85f, 0.5f), 60f);
		_crate.AddChild(spark);
		spark.SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.KeepSize);
		spark.Position += new Vector2(0, _crate.Size.Y * 0.12f);
		Tween tween = CreateTween();
		tween.TweenProperty(spark, "modulate:a", 0f, 0.35f).From(1f);
		tween.Parallel().TweenProperty(spark, "scale", new Vector2(1.8f, 1.8f), 0.35f).From(Vector2.One * 0.5f);
		tween.TweenCallback(Callable.From(spark.QueueFree));
		tween.Parallel().TweenProperty(_leftEye, "modulate:a", 0.15f, 0.4f);
		tween.Parallel().TweenProperty(_rightEye, "modulate:a", 0.15f, 0.4f);
	}

	// ---------- 2.5D: layers follow the mouse at different speeds

	public override void _Process(double delta)
	{
		if (!Visible || Size.X <= 0)
		{
			return;
		}
		Vector2 mouse = GetLocalMousePosition();
		Vector2 target = new Vector2(
			Mathf.Clamp(mouse.X / Size.X * 2f - 1f, -1f, 1f),
			Mathf.Clamp(mouse.Y / Size.Y * 2f - 1f, -1f, 1f));
		_look = _look.Lerp(target, (float)Mathf.Min(1.0, delta * 2.5));
		Shift(_back, 10f);
		Shift(_dealerBox, 18f);
		Shift(_front, 30f);
		Shift(_crate, 30f);
		Shift(_robot, 30f);
		Shift(_headset, 30f);
	}

	// Layers move against the mouse, the nearer the more; anchors stay, only the offsets shift.
	private void Shift(Control layer, float pixels)
	{
		Vector2 offset = -_look * pixels * new Vector2(1f, 0.4f);
		Vector2 base_ = layer.GetMeta("base", Vector2.Zero).AsVector2();
		Vector2 current = new Vector2(layer.OffsetLeft, layer.OffsetTop);
		Vector2 move = base_ + offset - current;
		layer.OffsetLeft += move.X;
		layer.OffsetRight += move.X;
		layer.OffsetTop += move.Y;
		layer.OffsetBottom += move.Y;
	}

	private void Breathe()
	{
		Tween breathe = _dealerBox.CreateTween().SetLoops();
		breathe.TweenProperty(_dealerBox, "scale:y", 1.012f, 1.6f).SetTrans(Tween.TransitionType.Sine);
		breathe.TweenProperty(_dealerBox, "scale:y", 1f, 1.6f).SetTrans(Tween.TransitionType.Sine);
	}

	// ---------- building helpers

	private static Texture2D Art(string name)
	{
		foreach (string extension in new[] { ".png", ".jpeg", ".jpg", ".webp" })
		{
			string path = Folder + name + extension;
			if (ResourceLoader.Exists(path))
			{
				return GD.Load<Texture2D>(path);
			}
		}
		return null;
	}

	/// <summary>A full-screen layer, a bit larger than the screen so it can drift without showing its edges.</summary>
	private Control Layer(Texture2D texture, bool keyed, System.Func<Control> placeholder, float overscan)
	{
		var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
		AddChild(holder);
		Control art = texture != null ? Picture(texture, keyed) : placeholder();
		if (art is TextureRect rect)
		{
			rect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
		}
		float margin = (overscan - 1f) / 2f;
		Place(art, -margin, -margin, 1f + margin, 1f + margin);
		holder.AddChild(art);
		return holder;
	}

	private static Control Slide(Control layer)
	{
		var slide = new Control { MouseFilter = MouseFilterEnum.Ignore };
		layer.AddChild(slide);
		slide.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		return slide;
	}

	private static TextureRect Picture(Texture2D texture, bool keyed)
	{
		var rect = new TextureRect
		{
			Texture = texture,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (keyed)
		{
			_keyShader ??= new Shader { Code = KeyShader };
			rect.Material = new ShaderMaterial { Shader = _keyShader };
		}
		return rect;
	}

	private static Control EyeGlow(Control crate, Vector2 at)
	{
		Control glow = Glow(EyeBlue, 34f);
		glow.Modulate = new Color(1, 1, 1, 0.45f);
		crate.AddChild(glow);
		glow.AnchorLeft = glow.AnchorRight = at.X;
		glow.AnchorTop = glow.AnchorBottom = at.Y;
		glow.OffsetLeft = glow.OffsetTop = -34f;
		glow.OffsetRight = glow.OffsetBottom = 34f;
		return glow;
	}

	/// <summary>A soft round light (a gradient texture, added on top).</summary>
	private static Control Glow(Color color, float radius)
	{
		var glow = new TextureRect
		{
			Texture = new GradientTexture2D
			{
				Gradient = new Gradient
				{
					Offsets = new[] { 0f, 0.25f, 1f },
					Colors = new[] { new Color(1f, 1f, 1f, 1f), new Color(color, 0.85f), new Color(color, 0f) }
				},
				Fill = GradientTexture2D.FillEnum.Radial,
				FillFrom = new Vector2(0.5f, 0.5f),
				FillTo = new Vector2(1f, 0.5f),
				Width = 64,
				Height = 64
			},
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
			MouseFilter = MouseFilterEnum.Ignore,
			Size = new Vector2(radius * 2f, radius * 2f)
		};
		glow.PivotOffset = glow.Size / 2f;
		return glow;
	}

	private static void Place(Control control, float left, float top, float right, float bottom)
	{
		control.AnchorLeft = left;
		control.AnchorTop = top;
		control.AnchorRight = right;
		control.AnchorBottom = bottom;
		control.OffsetLeft = control.OffsetTop = control.OffsetRight = control.OffsetBottom = 0;
		control.SetMeta("base", Vector2.Zero);
	}
}

// ---------- placeholders (drawn once; replaced by the pictures from the design)

/// <summary>A drawn stand-in for a missing picture of the Thessk scene (drawn once, labelled with the file name).</summary>
public partial class ThesskPlaceholder : Control
{
	public ThesskPlaceholder() : this("") { }

	protected ThesskPlaceholder(string file)
	{
		MouseFilter = MouseFilterEnum.Ignore;
		var label = new Label { Text = "Platzhalter: " + file, MouseFilter = MouseFilterEnum.Ignore };
		label.AddThemeFontSizeOverride("font_size", 11);
		label.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.35f));
		label.Position = new Vector2(6, 4);
		AddChild(label);
	}
}

public partial class ThesskMarketPlaceholder : ThesskPlaceholder
{
	public ThesskMarketPlaceholder() : base("thessk_markt") { }

	public override void _Draw()
	{
		Vector2 s = Size;
		DrawRect(new Rect2(Vector2.Zero, s), new Color(0.05f, 0.05f, 0.12f));
		DrawRect(new Rect2(0, s.Y * 0.45f, s.X, s.Y * 0.55f), new Color(0.09f, 0.07f, 0.1f));
		DrawCircle(new Vector2(s.X * 0.18f, s.Y * 0.16f), s.Y * 0.06f, new Color(0.85f, 0.82f, 0.7f));
		DrawCircle(new Vector2(s.X * 0.27f, s.Y * 0.1f), s.Y * 0.025f, new Color(0.7f, 0.75f, 0.85f));
		// dunes
		DrawColoredPolygon(new[] { new Vector2(0, s.Y * 0.45f), new Vector2(s.X * 0.3f, s.Y * 0.33f), new Vector2(s.X * 0.6f, s.Y * 0.45f) }, new Color(0.14f, 0.1f, 0.12f));
		DrawColoredPolygon(new[] { new Vector2(s.X * 0.45f, s.Y * 0.45f), new Vector2(s.X * 0.8f, s.Y * 0.3f), new Vector2(s.X, s.Y * 0.4f), new Vector2(s.X, s.Y * 0.45f) }, new Color(0.12f, 0.09f, 0.11f));
		// the stall: back wall with shelves, lanterns
		DrawRect(new Rect2(s.X * 0.3f, s.Y * 0.18f, s.X * 0.48f, s.Y * 0.55f), new Color(0.2f, 0.14f, 0.11f));
		for (int i = 0; i < 3; i++)
		{
			DrawRect(new Rect2(s.X * 0.32f, s.Y * (0.3f + i * 0.13f), s.X * 0.44f, s.Y * 0.012f), new Color(0.32f, 0.22f, 0.15f));
		}
		foreach (float x in new[] { 0.26f, 0.5f, 0.82f })
		{
			DrawCircle(new Vector2(s.X * x, s.Y * 0.2f), s.Y * 0.05f, new Color(0.95f, 0.6f, 0.25f, 0.18f));
			DrawCircle(new Vector2(s.X * x, s.Y * 0.2f), s.Y * 0.014f, new Color(1f, 0.75f, 0.4f));
		}
	}
}

public partial class ThesskCounterPlaceholder : ThesskPlaceholder
{
	public ThesskCounterPlaceholder() : base("thessk_vordergrund") { }

	public override void _Draw()
	{
		Vector2 s = Size;
		DrawRect(new Rect2(0, s.Y * 0.74f, s.X, s.Y * 0.26f), new Color(0.22f, 0.16f, 0.12f));
		DrawRect(new Rect2(0, s.Y * 0.74f, s.X, s.Y * 0.025f), new Color(0.4f, 0.3f, 0.22f));
		DrawRect(new Rect2(s.X * 0.04f, s.Y * 0.66f, s.X * 0.07f, s.Y * 0.08f), new Color(0.3f, 0.3f, 0.33f));
		DrawCircle(new Vector2(s.X * 0.93f, s.Y * 0.69f), s.Y * 0.035f, new Color(0.95f, 0.6f, 0.25f));
		// cables hanging from the top
		for (int i = 0; i < 5; i++)
		{
			float x = s.X * (0.08f + i * 0.21f);
			DrawLine(new Vector2(x, 0), new Vector2(x + 18, s.Y * (0.07f + i % 2 * 0.05f)), new Color(0.05f, 0.05f, 0.06f), 5f);
		}
	}
}

public partial class ThesskQuirrPlaceholder : ThesskPlaceholder
{
	private string _mood = "neutral";

	public ThesskQuirrPlaceholder() : base("quirr_*") { }

	public string Mood
	{
		set
		{
			_mood = value;
			QueueRedraw();
		}
	}

	public override void _Draw()
	{
		Vector2 s = Size;
		Vector2 head = new Vector2(s.X * 0.5f, s.Y * 0.34f);
		float r = s.X * 0.2f;
		// coat
		DrawColoredPolygon(new[] { new Vector2(s.X * 0.2f, s.Y), new Vector2(s.X * 0.3f, s.Y * 0.5f), new Vector2(s.X * 0.7f, s.Y * 0.5f), new Vector2(s.X * 0.8f, s.Y) }, new Color(0.35f, 0.27f, 0.2f));
		// ears
		bool angry = _mood == "genervt";
		float earTip = angry ? 0.18f : 0.08f;
		DrawColoredPolygon(new[] { head + new Vector2(-r * 0.9f, -r * 0.2f), head + new Vector2(-r * 1.1f, -s.Y * earTip - r), head + new Vector2(-r * 0.2f, -r * 0.8f) }, ThesskStage.Sand.Darkened(0.15f));
		DrawColoredPolygon(new[] { head + new Vector2(r * 0.9f, -r * 0.2f), head + new Vector2(r * 1.1f, -s.Y * earTip - r), head + new Vector2(r * 0.2f, -r * 0.8f) }, ThesskStage.Sand.Darkened(0.15f));
		DrawCircle(head, r, ThesskStage.Sand);
		// eyes, goggles on the forehead, a grin or a frown
		DrawCircle(head + new Vector2(-r * 0.38f, -r * 0.1f), r * 0.2f, new Color(0.95f, 0.7f, 0.25f));
		DrawCircle(head + new Vector2(r * 0.38f, -r * 0.1f), r * 0.2f, new Color(0.95f, 0.7f, 0.25f));
		DrawCircle(head + new Vector2(-r * 0.38f, -r * 0.1f), r * 0.08f, Colors.Black);
		DrawCircle(head + new Vector2(r * 0.38f, -r * 0.1f), r * 0.08f, Colors.Black);
		DrawRect(new Rect2(head.X - r * 0.7f, head.Y - r * 0.75f, r * 1.4f, r * 0.22f), new Color(0.7f, 0.55f, 0.25f));
		Vector2 mouth = head + new Vector2(0, r * 0.45f);
		if (_mood == "gierig")
		{
			DrawArc(mouth - new Vector2(0, r * 0.15f), r * 0.4f, 0.2f, Mathf.Pi - 0.2f, 12, Colors.Black, 3f);
		}
		else
		{
			DrawLine(mouth - new Vector2(r * 0.3f, angry ? -r * 0.05f : 0), mouth + new Vector2(r * 0.3f, angry ? r * 0.05f : 0), Colors.Black, 3f);
		}
		// whiskers
		for (int i = -1; i <= 1; i++)
		{
			DrawLine(head + new Vector2(-r * 0.3f, r * 0.25f), head + new Vector2(-r * 1.4f, r * (0.15f + i * 0.15f)), new Color(0.95f, 0.9f, 0.8f, 0.7f), 1.5f);
			DrawLine(head + new Vector2(r * 0.3f, r * 0.25f), head + new Vector2(r * 1.4f, r * (0.15f + i * 0.15f)), new Color(0.95f, 0.9f, 0.8f, 0.7f), 1.5f);
		}
	}
}

public partial class ThesskCratePlaceholder : ThesskPlaceholder
{
	public ThesskCratePlaceholder() : base("floki_kiste") { }

	public override void _Draw()
	{
		Vector2 s = Size;
		DrawRect(new Rect2(s.X * 0.1f, s.Y * 0.45f, s.X * 0.8f, s.Y * 0.5f), new Color(0.38f, 0.27f, 0.17f));
		DrawRect(new Rect2(s.X * 0.1f, s.Y * 0.45f, s.X * 0.8f, s.Y * 0.05f), new Color(0.5f, 0.37f, 0.24f));
		DrawCircle(new Vector2(s.X * 0.5f, s.Y * 0.5f), s.X * 0.2f, new Color(0.55f, 0.6f, 0.65f));
		DrawCircle(new Vector2(s.X * ThesskStage.LeftEye.X, s.Y * ThesskStage.LeftEye.Y), s.X * 0.055f, new Color(0.1f, 0.25f, 0.4f));
		DrawCircle(new Vector2(s.X * ThesskStage.RightEye.X, s.Y * ThesskStage.RightEye.Y), s.X * 0.055f, new Color(0.1f, 0.25f, 0.4f));
		for (int i = 0; i < 6; i++)
		{
			float x = s.X * (0.15f + i * 0.13f);
			DrawLine(new Vector2(x, s.Y * 0.47f), new Vector2(x + 14, s.Y * 0.36f), new Color(0.1f, 0.1f, 0.12f), 4f);
		}
		DrawRect(new Rect2(s.X * 0.62f, s.Y * 0.62f, s.X * 0.22f, s.Y * 0.12f), new Color(0.9f, 0.85f, 0.7f));
		DrawString(ThemeDB.FallbackFont, new Vector2(s.X * 0.64f, s.Y * 0.71f), "-70%", HorizontalAlignment.Left, -1, 14, new Color(0.8f, 0.15f, 0.1f));
	}
}

public partial class ThesskHeadsetPlaceholder : ThesskPlaceholder
{
	public ThesskHeadsetPlaceholder() : base("headset") { }

	public override void _Draw()
	{
		Vector2 s = Size;
		Vector2 c = new Vector2(s.X * 0.5f, s.Y * 0.62f);
		DrawArc(c, s.X * 0.28f, Mathf.Pi, Mathf.Tau, 16, new Color(0.25f, 0.25f, 0.28f), 6f);
		DrawCircle(c + new Vector2(-s.X * 0.28f, 0), s.X * 0.1f, new Color(0.55f, 0.42f, 0.25f));
		DrawCircle(c + new Vector2(s.X * 0.28f, 0), s.X * 0.1f, new Color(0.55f, 0.42f, 0.25f));
		DrawLine(c + new Vector2(s.X * 0.28f, s.Y * 0.05f), c + new Vector2(s.X * 0.05f, s.Y * 0.2f), new Color(0.2f, 0.2f, 0.22f), 3f);
	}
}
