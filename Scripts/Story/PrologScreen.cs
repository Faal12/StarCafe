using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// The prologue before the first shift: the home planet Osthal, the notary's letter as a hologram scroll from a data chip
/// (the player types the hero's name when the chip asks who the letter is for), then a few told scenes as text cards.
/// The script comes from the backend (Data/Story/prolog.json); every line is spoken with the AI voice set in the launcher.
/// Click / Space / Enter: next line. Hold Esc: skip (a new game still asks for the name first).
/// </summary>
public partial class PrologScreen : Control
{
	public const string ScenePath = "res://Prolog.tscn";

	/// <summary>True when started from "Intro ansehen": nothing is saved, the launcher comes back at the end.</summary>
	public static bool Replay { get; set; }

	// Pictures from the design (all on black, 1344×756 except the planet).
	private const string PlanetPath = "res://Assets/Ship/world(home).jpeg";
	private const string ClosedPath = "res://Assets/Ship/closed.jpeg";
	private const string OpenPath = "res://Assets/Ship/open.jpeg";
	private const string RollPath = "res://Assets/Ship/roll.jpeg";
	private const string SheetPath = "res://Assets/Ship/List.jpeg";
	private const string ShipPath = "res://Assets/Art/spaceship.png";

	private const float FrameRatio = 1344f / 756f;

	// Where things sit in the scroll pictures (fractions of the 1344×756 frame).
	private const float ClosedRodY = 0.496f, OpenTopRodY = 0.139f, OpenBottomRodY = 0.725f;
	private const float ClosedRollSize = 0.698f, OpenRollSize = 0.464f;
	private const float ProjectorFromY = 0.765f;

	private const double LookAhead = 3;
	private const double VoiceWaitSeconds = 9.0;
	private const double SkipHoldSeconds = 0.9;

	private static readonly Color HoloInk = new Color(0.03f, 0.17f, 0.21f);
	private static readonly Color DataChipColor = new Color(0.45f, 0.95f, 1f);

	// The hologram pictures are light on black: almost-black turns transparent, so no picture edge shows on screen.
	// With "band" on, the open scroll is only visible between the two rods (and the projector below): it unrolls.
	private const string HoloShader = @"
shader_type canvas_item;
uniform bool band = false;
uniform float top = 0.5;
uniform float bottom = 0.5;
uniform float floor_y = 0.8;
uniform float soft = 0.012;
void fragment() {
	vec4 c = COLOR; // already the texture times the modulate
	float light = max(c.r, max(c.g, c.b));
	c.a *= smoothstep(0.004, 0.05, light);
	if (band) {
		float inside = smoothstep(top - soft, top + soft, UV.y) * (1.0 - smoothstep(bottom - soft, bottom + soft, UV.y));
		float base = smoothstep(floor_y - 0.03, floor_y, UV.y);
		c.a *= max(inside, base);
	}
	COLOR = c;
}";

	private static Shader _holoShader;

	private static ShaderMaterial HoloMaterial(bool band)
	{
		_holoShader ??= new Shader { Code = HoloShader };
		var material = new ShaderMaterial { Shader = _holoShader };
		material.SetShaderParameter("band", band);
		return material;
	}

	private IReadOnlyList<PrologueStep> _steps;
	private readonly Dictionary<int, Task<TtsClip>> _clips = new();
	private string _name = "";
	private bool _nameGiven;

	private bool _skipLine;
	private bool _skipAll;
	private bool _askingName;
	private double _escHeld;

	// layers
	private ColorRect _fade;
	private SpaceBackground _stars;
	private TextureRect _planet;
	private Control _scrollFrame;
	private TextureRect _closed;
	private TextureRect _open;
	private ShaderMaterial _reveal;
	private TextureRect _rollTop;
	private TextureRect _rollBottom;
	private Control _letterFrame;
	private Label _letterText;
	private TextureRect _ship;
	private Control _card;
	private Label _cardTitle;
	private Label _cardText;
	private Control _subtitles;
	private Label _speaker;
	private Label _line;
	private Control _namePanel;
	private LineEdit _nameInput;
	private Label _nameProblem;
	private TaskCompletionSource<string> _nameAnswer;
	private Label _skipHint;
	private ColorRect _skipBar;

	public override void _Ready()
	{
		GameSettings.Apply();
		Theme = UiTheme.Get();
		ProcessMode = ProcessModeEnum.Always;
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		SetAnchorsPreset(LayoutPreset.FullRect);

		_steps = StarCafeGame.Current.PrologueSteps;
		_name = Replay ? "" : StarCafeGame.Current.PlayerName;
		_nameGiven = _name.Length > 0;
		VoiceQueue.Clear();

		Build();
		Run();
	}

	public override void _ExitTree()
	{
		TtsService.Stop();
	}

	// ---------- building

	private void Build()
	{
		var black = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
		black.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(black);

		_stars = new SpaceBackground { MouseFilter = MouseFilterEnum.Ignore, Modulate = Transparent };
		_stars.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_stars);

		_planet = Picture(PlanetPath, TextureRect.StretchModeEnum.KeepAspectCovered);
		_planet.SetAnchorsPreset(LayoutPreset.FullRect);
		_planet.Modulate = Transparent;
		_planet.Resized += () => _planet.PivotOffset = _planet.Size / 2f;
		AddChild(_planet);

		_ship = Picture(ShipPath, TextureRect.StretchModeEnum.KeepAspectCentered);
		Place(_ship, 0.26f, 0.03f, 0.74f, 0.44f);
		_ship.Modulate = Transparent;
		AddChild(_ship);

		BuildScroll();
		BuildLetter();
		BuildCard();
		BuildSubtitles();
		BuildNamePanel();
		BuildSkipHint();

		_fade = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
		_fade.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_fade);
	}

	private void BuildScroll()
	{
		_scrollFrame = Frame(out Control frame);
		_scrollFrame.Modulate = Transparent;

		_open = Picture(OpenPath, TextureRect.StretchModeEnum.Scale);
		_open.SetAnchorsPreset(LayoutPreset.FullRect);
		_reveal = HoloMaterial(band: true);
		_reveal.SetShaderParameter("floor_y", ProjectorFromY);
		_open.Material = _reveal;
		_open.Visible = false;
		frame.AddChild(_open);

		_closed = Picture(ClosedPath, TextureRect.StretchModeEnum.Scale);
		_closed.SetAnchorsPreset(LayoutPreset.FullRect);
		_closed.Material = HoloMaterial(band: false);
		_closed.Resized += () => _closed.PivotOffset = _closed.Size / 2f;
		frame.AddChild(_closed);

		// Two copies of the single rod, added on top (black stays invisible), move apart as the scroll opens.
		var add = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
		_rollTop = Picture(RollPath, TextureRect.StretchModeEnum.Scale);
		_rollBottom = Picture(RollPath, TextureRect.StretchModeEnum.Scale);
		foreach (TextureRect roll in new[] { _rollTop, _rollBottom })
		{
			roll.Material = add;
			roll.Visible = false;
			frame.AddChild(roll);
		}
	}

	private void BuildLetter()
	{
		_letterFrame = Frame(out Control frame);
		_letterFrame.Modulate = Transparent;
		_letterFrame.Resized += () => _letterFrame.PivotOffset = _letterFrame.Size / 2f;

		TextureRect sheet = Picture(SheetPath, TextureRect.StretchModeEnum.Scale);
		sheet.SetAnchorsPreset(LayoutPreset.FullRect);
		sheet.Material = HoloMaterial(band: false);
		frame.AddChild(sheet);

		// Between the two golden borders of the sheet.
		_letterText = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			VerticalAlignment = VerticalAlignment.Top,
			VisibleCharacters = 0,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_letterText.AddThemeFontOverride("font", UiTheme.BodyFont);
		_letterText.AddThemeFontSizeOverride("font_size", 15);
		_letterText.AddThemeColorOverride("font_color", HoloInk);
		_letterText.AddThemeConstantOverride("line_spacing", 2);
		Place(_letterText, 0.372f, 0.115f, 0.628f, 0.9f);
		frame.AddChild(_letterText);
	}

	private void BuildCard()
	{
		var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin, MouseFilter = MouseFilterEnum.Ignore };
		column.AddThemeConstantOverride("separation", 14);
		_card = column;
		_card.Modulate = Transparent;
		AddChild(_card);
		PlaceCard(lower: false);

		_cardTitle = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_cardTitle.AddThemeFontOverride("font", UiTheme.TitleFont);
		_cardTitle.AddThemeFontSizeOverride("font_size", 34);
		_cardTitle.AddThemeColorOverride("font_color", UiKit.Amber);
		_cardTitle.AddThemeColorOverride("font_shadow_color", new Color(0.95f, 0.55f, 0.15f, 0.35f));
		_cardTitle.AddThemeConstantOverride("shadow_outline_size", 12);
		_cardTitle.AddThemeConstantOverride("shadow_offset_x", 0);
		_cardTitle.AddThemeConstantOverride("shadow_offset_y", 0);
		column.AddChild(_cardTitle);

		var line = new TextureRect
		{
			Texture = new GradientTexture1D
			{
				Gradient = new Gradient
				{
					Offsets = new[] { 0f, 0.5f, 1f },
					Colors = new[] { new Color(UiKit.Amber, 0f), UiKit.Amber, new Color(UiKit.Amber, 0f) }
				},
				Width = 256
			},
			CustomMinimumSize = new Vector2(300, 2),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter
		};
		column.AddChild(line);

		_cardText = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center,
			VisibleCharacters = 0
		};
		_cardText.AddThemeFontOverride("font", UiTheme.BodyFont);
		_cardText.AddThemeFontSizeOverride("font_size", 19);
		_cardText.AddThemeColorOverride("font_color", UiTheme.Text);
		_cardText.AddThemeConstantOverride("line_spacing", 4);
		column.AddChild(_cardText);
	}

	private void PlaceCard(bool lower) => Place(_card, 0.16f, lower ? 0.47f : 0.27f, 0.84f, 0.9f);

	private void BuildSubtitles()
	{
		_subtitles = new Control { MouseFilter = MouseFilterEnum.Ignore, Modulate = Transparent };
		_subtitles.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_subtitles);

		var shade = new TextureRect
		{
			Texture = new GradientTexture2D
			{
				Gradient = new Gradient { Colors = new[] { new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.82f) } },
				FillFrom = new Vector2(0.5f, 0f),
				FillTo = new Vector2(0.5f, 1f),
				Width = 8,
				Height = 64
			},
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		Place(shade, 0f, 0.74f, 1f, 1f);
		_subtitles.AddChild(shade);

		var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
		column.AddThemeConstantOverride("separation", 4);
		Place(column, 0.12f, 0.8f, 0.88f, 0.965f);
		_subtitles.AddChild(column);

		_speaker = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		_speaker.AddThemeFontOverride("font", UiTheme.HeadingFont);
		_speaker.AddThemeFontSizeOverride("font_size", 13);
		column.AddChild(_speaker);

		_line = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center,
			VisibleCharacters = 0
		};
		_line.AddThemeFontOverride("font", UiTheme.BodyFont);
		_line.AddThemeFontSizeOverride("font_size", 19);
		_line.AddThemeColorOverride("font_color", UiTheme.Text);
		_line.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
		_line.AddThemeConstantOverride("outline_size", 4);
		column.AddChild(_line);
	}

	private void BuildNamePanel()
	{
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		Place(center, 0f, 0.04f, 1f, 0.38f);
		center.Visible = false;
		_namePanel = center;
		AddChild(center);

		var panel = new PanelContainer { CustomMinimumSize = new Vector2(430, 0) };
		panel.AddThemeStyleboxOverride("panel", Holo.Panel(14f));
		center.AddChild(panel);

		var column = new VBoxContainer();
		column.AddThemeConstantOverride("separation", 8);
		panel.AddChild(column);

		column.AddChild(Holo.Caption("EMPFÄNGER BESTÄTIGEN", 12));
		column.AddChild(Holo.Text_("Für wen ist dieser Brief bestimmt?", 16));

		var row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 8);
		column.AddChild(row);

		_nameInput = new LineEdit
		{
			PlaceholderText = "Name des Empfängers",
			MaxLength = StarCafeGame.Current.PlayerNameMaxLength,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CaretBlink = true
		};
		_nameInput.AddThemeFontSizeOverride("font_size", 18);
		_nameInput.TextSubmitted += _ => SubmitName();
		_nameInput.TextChanged += _ => _nameProblem.Text = "";
		row.AddChild(_nameInput);

		var confirm = new Button { Text = "Bestätigen", ThemeTypeVariation = UiTheme.HoloPrimaryButton };
		confirm.Pressed += SubmitName;
		row.AddChild(confirm);

		_nameProblem = Holo.Text_("", 13, Holo.Warm);
		_nameProblem.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		column.AddChild(_nameProblem);
	}

	private void BuildSkipHint()
	{
		var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		box.AddThemeConstantOverride("separation", 3);
		box.SetAnchorsPreset(LayoutPreset.BottomRight);
		box.OffsetLeft = -210;
		box.OffsetTop = -40;
		box.OffsetRight = -16;
		box.OffsetBottom = -12;
		AddChild(box);

		_skipHint = new Label { Text = "Esc halten – überspringen", HorizontalAlignment = HorizontalAlignment.Right, Modulate = Transparent };
		_skipHint.AddThemeFontSizeOverride("font_size", 12);
		_skipHint.AddThemeColorOverride("font_color", UiTheme.TextDim);
		box.AddChild(_skipHint);

		var track = new Control { CustomMinimumSize = new Vector2(0, 2) };
		box.AddChild(track);
		_skipBar = new ColorRect { Color = UiKit.Amber, Scale = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
		_skipBar.SetAnchorsPreset(LayoutPreset.FullRect);
		track.AddChild(_skipBar);
	}

	// ---------- the script

	private async void Run()
	{
		await Fade(_fade, 0f, 1.2f);
		_ = Fade(_skipHint, 1f, 0.8f);

		for (int i = 0; i < _steps.Count && !_skipAll; i++)
		{
			Prefetch(i);
			_skipLine = false;
			await RunStep(i, _steps[i]);
		}

		// Skipped (or a script without the question): a new game still needs the hero's name.
		if (!_nameGiven && !Replay)
		{
			_skipAll = false;
			TtsService.Stop();
			await Fade(_subtitles, 0f, 0.2f);
			await ShowScene("rolle_zu");
			await AskName();
		}
		await Finish();
	}

	private async Task RunStep(int index, PrologueStep step)
	{
		switch (step.Type)
		{
			case PrologueStepKind.Scene:
				await ShowScene(step.Scene);
				break;
			case PrologueStepKind.AskName:
				if (!_nameGiven || Replay)
				{
					await AskName();
				}
				break;
			case PrologueStepKind.Line:
				await Speak(index, step, _line, showSubtitle: true);
				break;
			case PrologueStepKind.Letter:
				await Speak(index, step, _letterText, showSubtitle: false, append: true);
				break;
			case PrologueStepKind.Card:
				await ShowCard(step);
				await Speak(index, step, _cardText, showSubtitle: false);
				break;
		}
	}

	/// <summary>Starts making the voice of the next few lines, so they are ready when their turn comes.</summary>
	private void Prefetch(int from)
	{
		for (int i = from; i < _steps.Count && i <= from + LookAhead; i++)
		{
			PrologueStep step = _steps[i];
			bool spoken = step.Type is PrologueStepKind.Line or PrologueStepKind.Letter or PrologueStepKind.Card;
			if (!spoken || _clips.ContainsKey(i) || (step.UsesName && !_nameGiven))
			{
				continue;
			}
			_clips[i] = TtsService.PrepareAsync(step.Speaker, step.TextWith(_name));
		}
	}

	private async Task Speak(int index, PrologueStep step, Label target, bool showSubtitle, bool append = false)
	{
		string text = step.TextWith(_name);
		if (!_clips.TryGetValue(index, out Task<TtsClip> making))
		{
			making = _clips[index] = TtsService.PrepareAsync(step.Speaker, text);
		}
		// Wait for the voice (a cloud voice can take a moment), but not forever and not when the player clicks on.
		double waited = 0;
		while (!making.IsCompleted && waited < VoiceWaitSeconds && !_skipLine && !_skipAll)
		{
			await NextFrame();
			waited += GetProcessDeltaTime();
		}
		TtsClip clip = making.IsCompletedSuccessfully ? making.Result : null;
		if (_skipAll)
		{
			return;
		}

		if (showSubtitle)
		{
			bool floki = step.Speaker == "Floki";
			_speaker.Text = step.Speaker.ToUpperInvariant();
			_speaker.AddThemeColorOverride("font_color", floki ? UiKit.Amber : DataChipColor);
			_line.Text = text;
			_line.VisibleCharacters = 0;
			_ = Fade(_subtitles, 1f, 0.25f);
		}

		// The text types along with the voice; a letter keeps what is already written.
		float shownBefore = 0f;
		if (append)
		{
			int before = target.Text.Length;
			target.Text += (before > 0 ? "\n\n" : "") + text;
			shownBefore = before / (float)target.Text.Length;
		}
		else if (!showSubtitle)
		{
			target.Text = text;
		}
		target.VisibleRatio = shownBefore;

		double reading = Mathf.Clamp(text.Length / 14.0, 2.5, 10.0);
		double typing = clip != null ? Mathf.Max(0.6, clip.Seconds * 0.85) : Mathf.Max(0.6, text.Length / 40.0);
		Tween type = CreateTween();
		type.TweenProperty(target, "visible_ratio", 1f, typing);

		if (clip != null && !_skipLine)
		{
			TtsService.Play(clip);
			double elapsed = 0;
			double limit = clip.Seconds + 6.0;
			while (!_skipLine && !_skipAll && elapsed < limit && (elapsed < 0.4 || TtsService.IsSpeakingAny))
			{
				await NextFrame();
				elapsed += GetProcessDeltaTime();
			}
			TtsService.Stop();
			await Wait(0.45);
		}
		else
		{
			await Wait(reading);
		}

		type.Kill();
		target.VisibleRatio = 1f;
		if (showSubtitle)
		{
			await Fade(_subtitles, 0f, 0.2f);
		}
	}

	private async Task AskName()
	{
		_askingName = true;
		_nameAnswer = new TaskCompletionSource<string>();
		_nameProblem.Text = "";
		_nameInput.Text = _name;
		_namePanel.Visible = true;
		_namePanel.Modulate = Transparent;
		await Fade(_namePanel, 1f, 0.35f);
		_nameInput.GrabFocus();

		_name = await _nameAnswer.Task;
		_nameGiven = true;

		await Fade(_namePanel, 0f, 0.3f);
		_namePanel.Visible = false;
		_askingName = false;
		_skipLine = false;
	}

	private void SubmitName()
	{
		if (_nameAnswer == null || _nameAnswer.Task.IsCompleted)
		{
			return;
		}
		// The intro shown from the launcher only borrows the name; a new game keeps it.
		if (!StarCafeGame.Current.CheckPlayerName(_nameInput.Text, out string name, out string problem)
			|| (!Replay && !StarCafeGame.Current.SetPlayerName(name, out problem)))
		{
			_nameProblem.Text = problem;
			_nameInput.GrabFocus();
			return;
		}
		_nameAnswer.TrySetResult(name);
	}

	private async Task Finish()
	{
		TtsService.Stop();
		await Fade(_fade, 1f, 0.9f);
		if (Replay)
		{
			Replay = false;
			GetTree().ChangeSceneToFile(LauncherScreen.ScenePath);
			return;
		}
		// The new game exists from now on: "Weiter" in the launcher finds it, with the hero's name.
		StarCafeGame.Current.Save();
		GetTree().ChangeSceneToFile(LauncherScreen.GameScenePath);
	}

	// ---------- pictures

	private async Task ShowScene(string scene)
	{
		switch (scene)
		{
			case "planet":
				_planet.Scale = Vector2.One;
				await Fade(_planet, 1f, 1.4f);
				// A slow drift towards the planet while Floki talks.
				CreateTween().TweenProperty(_planet, "scale", new Vector2(1.08f, 1.08f), 40.0).SetTrans(Tween.TransitionType.Sine);
				break;

			case "rolle_zu":
				_ = Fade(_planet, 0f, 1.0f);
				_closed.Visible = true;
				_closed.Modulate = Colors.White;
				_closed.Scale = new Vector2(1f, 0.15f);
				_scrollFrame.Modulate = Transparent;
				Tween appear = CreateTween().SetParallel();
				appear.TweenProperty(_scrollFrame, "modulate", Colors.White, 0.9f);
				appear.TweenProperty(_closed, "scale", Vector2.One, 0.7f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
				await ToSignal(appear, Tween.SignalName.Finished);
				Flicker(_scrollFrame);
				break;

			case "rolle_auf":
				await Unroll();
				break;

			case "brief":
				// Lean in: the open scroll grows and fades, the sheet comes up to read.
				_letterText.Text = "";
				_letterFrame.Scale = new Vector2(0.82f, 0.82f);
				Tween lean = CreateTween().SetParallel();
				lean.TweenProperty(_scrollFrame, "scale", new Vector2(1.25f, 1.25f), 0.9f).SetTrans(Tween.TransitionType.Sine);
				lean.TweenProperty(_scrollFrame, "modulate", Transparent, 0.7f);
				lean.TweenProperty(_letterFrame, "modulate", Colors.White, 0.9f).SetDelay(0.2f);
				lean.TweenProperty(_letterFrame, "scale", Vector2.One, 0.9f).SetDelay(0.2f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
				await ToSignal(lean, Tween.SignalName.Finished);
				_scrollFrame.Visible = false;
				Flicker(_letterFrame);
				break;

			case "sterne":
				await HideStory();
				PlaceCard(lower: false);
				await Fade(_stars, 1f, 1.2f);
				break;

			case "schiff":
				await Fade(_card, 0f, 0.4f);
				PlaceCard(lower: true);
				_stars.Modulate = Colors.White;
				_ship.Position += new Vector2(0, 24);
				Tween arrive = CreateTween().SetParallel();
				arrive.TweenProperty(_ship, "modulate", Colors.White, 1.4f);
				arrive.TweenProperty(_ship, "position:y", _ship.Position.Y - 24, 1.6f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
				await ToSignal(arrive, Tween.SignalName.Finished);
				break;

			case "schwarz":
				await HideStory();
				await Fade(_stars, 0f, 0.8f);
				await Fade(_ship, 0f, 0.5f);
				break;
		}
	}

	private async Task HideStory()
	{
		Tween hide = CreateTween().SetParallel();
		hide.TweenProperty(_planet, "modulate", Transparent, 0.8f);
		hide.TweenProperty(_scrollFrame, "modulate", Transparent, 0.8f);
		hide.TweenProperty(_letterFrame, "modulate", Transparent, 0.8f);
		hide.TweenProperty(_card, "modulate", Transparent, 0.4f);
		hide.TweenProperty(_subtitles, "modulate", Transparent, 0.3f);
		await ToSignal(hide, Tween.SignalName.Finished);
	}

	/// <summary>The seal breaks, the two rods move apart and the letter appears between them.</summary>
	private async Task Unroll()
	{
		_open.Visible = true;
		_rollTop.Visible = true;
		_rollBottom.Visible = true;
		_rollTop.Modulate = Colors.White;
		_rollBottom.Modulate = Colors.White;
		SetUnroll(0f);

		Tween open = CreateTween().SetParallel();
		// A bright pulse when the seal breaks.
		open.TweenProperty(_scrollFrame, "modulate", new Color(1.6f, 1.6f, 1.6f), 0.12f);
		open.Chain().TweenProperty(_scrollFrame, "modulate", Colors.White, 0.5f);
		open.TweenProperty(_closed, "modulate", Transparent, 0.35f);
		open.TweenMethod(Callable.From<float>(SetUnroll), 0f, 1f, 1.7f).SetDelay(0.15f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
		await ToSignal(open, Tween.SignalName.Finished);

		Tween settle = CreateTween().SetParallel();
		settle.TweenProperty(_rollTop, "modulate", Transparent, 0.5f);
		settle.TweenProperty(_rollBottom, "modulate", Transparent, 0.5f);
		await ToSignal(settle, Tween.SignalName.Finished);
		_closed.Visible = false;
		_rollTop.Visible = false;
		_rollBottom.Visible = false;
	}

	private void SetUnroll(float t)
	{
		float top = Mathf.Lerp(ClosedRodY, OpenTopRodY, t);
		float bottom = Mathf.Lerp(ClosedRodY, OpenBottomRodY, t);
		float size = Mathf.Lerp(ClosedRollSize, OpenRollSize, t);
		PlaceRoll(_rollTop, top, size);
		PlaceRoll(_rollBottom, bottom, size);
		_reveal.SetShaderParameter("top", top);
		_reveal.SetShaderParameter("bottom", bottom);
	}

	// roll.jpeg has the same shape as the frame, so a copy as wide as a fraction of the frame is as high as the same fraction.
	private static void PlaceRoll(Control roll, float centerY, float size) =>
		Place(roll, 0.5f - size / 2f, centerY - size / 2f, 0.5f + size / 2f, centerY + size / 2f);

	private async Task ShowCard(PrologueStep step)
	{
		if (_card.Modulate.A > 0.01f)
		{
			await Fade(_card, 0f, 0.35f);
		}
		_cardTitle.Text = step.TitleWith(_name);
		_cardText.Text = step.TextWith(_name);
		_cardText.VisibleCharacters = 0;
		await Fade(_card, 1f, 0.5f);
	}

	/// <summary>
	/// A hologram never shines quite steadily: a slow, faint flicker of its brightness. It runs on the picture inside the
	/// frame (its own modulate), so it never fights with the fades of the frame itself.
	/// </summary>
	private static void Flicker(Control frameBox)
	{
		Control inner = frameBox.GetChild<Control>(0);
		if (inner.HasMeta("flicker"))
		{
			return;
		}
		inner.SetMeta("flicker", true);
		Tween flicker = inner.CreateTween().SetLoops();
		flicker.TweenProperty(inner, "modulate", new Color(0.97f, 0.99f, 1f, 0.97f), 1.6f).SetTrans(Tween.TransitionType.Sine);
		flicker.TweenProperty(inner, "modulate", Colors.White, 0.08f);
		flicker.TweenProperty(inner, "modulate", new Color(1f, 1f, 1f, 0.92f), 0.05f);
		flicker.TweenProperty(inner, "modulate", Colors.White, 1.9f).SetTrans(Tween.TransitionType.Sine);
	}

	// ---------- input

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_askingName)
		{
			return;
		}
		bool click = @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
		if (click || @event.IsActionPressed("ui_accept"))
		{
			_skipLine = true;
			GetViewport().SetInputAsHandled();
		}
	}

	public override void _Process(double delta)
	{
		bool held = Input.IsKeyPressed(Key.Escape) && !_skipAll;
		_escHeld = held ? _escHeld + delta : Mathf.Max(0, _escHeld - delta * 3);
		_skipBar.Scale = new Vector2((float)Mathf.Clamp(_escHeld / SkipHoldSeconds, 0, 1), 1);
		if (_escHeld >= SkipHoldSeconds)
		{
			_escHeld = 0;
			_skipAll = true;
			TtsService.Stop();
		}
	}

	// ---------- helpers

	private static readonly Color Transparent = new Color(1, 1, 1, 0);

	private static TextureRect Picture(string path, TextureRect.StretchModeEnum stretch) => new TextureRect
	{
		Texture = GD.Load<Texture2D>(path),
		ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
		StretchMode = stretch,
		TextureFilter = TextureFilterEnum.LinearWithMipmaps,
		MouseFilter = MouseFilterEnum.Ignore
	};

	private static void Place(Control control, float left, float top, float right, float bottom)
	{
		control.AnchorLeft = left;
		control.AnchorTop = top;
		control.AnchorRight = right;
		control.AnchorBottom = bottom;
		control.OffsetLeft = control.OffsetTop = control.OffsetRight = control.OffsetBottom = 0;
	}

	/// <summary>A 1344×756 picture frame, as large as fits above the subtitles; children use fractions of the frame.</summary>
	private Control Frame(out Control frame)
	{
		var box = new AspectRatioContainer
		{
			Ratio = FrameRatio,
			StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
			MouseFilter = MouseFilterEnum.Ignore
		};
		Place(box, 0f, 0.015f, 1f, 0.8f);
		box.Resized += () => box.PivotOffset = box.Size / 2f;
		AddChild(box);
		frame = new Control { MouseFilter = MouseFilterEnum.Ignore };
		box.AddChild(frame);
		return box;
	}

	private async Task Fade(CanvasItem item, float alpha, float seconds)
	{
		Color target = item.Modulate;
		target.A = alpha;
		Tween tween = CreateTween();
		tween.TweenProperty(item, "modulate", target, seconds);
		await ToSignal(tween, Tween.SignalName.Finished);
	}

	private async Task Wait(double seconds)
	{
		double waited = 0;
		while (waited < seconds && !_skipLine && !_skipAll)
		{
			await NextFrame();
			waited += GetProcessDeltaTime();
		}
	}

	private SignalAwaiter NextFrame() => ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
