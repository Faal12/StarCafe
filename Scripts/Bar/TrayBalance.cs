using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// "Tablett" mini-game, frontend part: reports how the player's velocity changes (Shift = walk_careful is gentler),
/// plays the feedback and lets <see cref="TrayView"/> draw the tray with its glasses above the Wirt's head.
/// The rules (sloshing as a spring, the "almost" moment, spilling, puddle, deed, steady-hand bonus) are in
/// <see cref="Tray"/> in the backend.
/// </summary>
public partial class TrayBalance : Node
{
	private CharacterBody2D _player;

	private Vector2 _lastVelocity;

	private readonly Tray _tray = new Tray();

	private TrayView _view;

	private bool _hintShown;

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	internal Tray Model => _tray;

	public override void _Ready()
	{
		_rng.Randomize();
		_player = GetTree().GetFirstNodeInGroup("Player") as CharacterBody2D;
		if (_player != null)
		{
			_view = new TrayView { Balance = this, Name = "TrayView" };
			_player.CallDeferred(Node.MethodName.AddChild, _view);
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		List<ItemStack> drinks = Drinks();
		bool panelOpen = DialogueController.IsOpen || EventPanel.IsOpen;
		if (_view != null)
		{
			_view.Drinks = drinks;
			_view.Visible = drinks.Count > 0 && !panelOpen;
		}
		if (_player == null || drinks.Count == 0)
		{
			_tray.Reset();
			_lastVelocity = _player?.Velocity ?? Vector2.Zero;
			return;
		}
		Vector2 velocity = _player.Velocity;
		Vector2 change = velocity - _lastVelocity;
		_lastVelocity = velocity;
		TrayEvent events = _tray.Step(change.X, change.Y, drinks.Count, Input.IsActionPressed("walk_careful"), delta);
		React(events);
	}

	private static List<ItemStack> Drinks() =>
		StarCafeGame.Current.Inventory.All().Where(s => s.Stack.ItemId == "getraenk").Select(s => s.Stack).ToList();

	private void React(TrayEvent events)
	{
		if (events.HasFlag(TrayEvent.Wobble))
		{
			BarSfx.Play(this, BarSfx.Kind.Clink, 0.3f, 1.15f);
			if (!_hintShown)
			{
				_hintShown = true;
				_view?.Float("Umschalt = vorsichtig", Holo.TextDim);
			}
		}
		if (events.HasFlag(TrayEvent.Overflowing))
		{
			BarSfx.Play(this, BarSfx.Kind.Clink, 0.55f, 0.9f);
			_view?.Alarm();
		}
		if (events.HasFlag(TrayEvent.Spill))
		{
			Spill();
		}
		else if (events.HasFlag(TrayEvent.Saved))
		{
			BarSfx.Play(this, BarSfx.Kind.Ding, 0.3f, 1.6f);
			_view?.Float("Gerade noch!", Holo.Accent);
		}
	}

	private void Spill()
	{
		Vector2 at = _player.GlobalPosition + new Vector2(_rng.RandfRange(-12f, 12f), 6f);
		_view?.Splash();
		ItemStack drink = _tray.SpillOne(at.X, at.Y);
		if (drink == null)
		{
			return;
		}
		BarSfx.Play(this, BarSfx.Kind.Glug, 0.7f, 1.3f);
		BarSfx.Play(this, BarSfx.Kind.Clink, 0.6f, 0.8f);
		InventoryHud.Toast($"Verschüttet: {drink.DisplayName}!", new Color(1f, 0.55f, 0.45f));
		VoiceQueue.Enqueue(FlokiAdvisor.Name, SpillLines[_rng.RandiRange(0, SpillLines.Length - 1)]);
	}

	private static readonly string[] SpillLines =
	{
		"Und das, Chef, nennt man Schwerkraft.",
		"Ich trage das als Bodenpflege ein.",
		"Langsamer, Chef. Mit Umschalt. Ich sag's nur einmal. Heute.",
		"Das war ein guter Drink. War."
	};
}

/// <summary>
/// The tray above the Wirt's head: a round metal tray with one glass per drink. The liquid leans and swings with the
/// sloshing, drops fly when it nears the rim, the rim glows amber and red. Short floating texts ("Gerade noch!").
/// </summary>
public partial class TrayView : Node2D
{
	public TrayBalance Balance;

	public List<ItemStack> Drinks = new List<ItemStack>();

	// Just above the Wirt's head (Player.HeadTop), so it follows his size.
	private static readonly Vector2 Center = new Vector2(0f, Player.HeadTop - 18f);

	private const float RadiusX = 42f, RadiusY = 16f;

	private readonly List<Drop> _drops = new List<Drop>();

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	private double _clock;

	private double _alarmUntil;

	private string _floatText;

	private Color _floatColor;

	private double _floatAt = -10;

	private sealed class Drop
	{
		public Vector2 Position;

		public Vector2 Velocity;

		public float Age;

		public Color Color;
	}

	public override void _Ready()
	{
		ZIndex = 4090;
		ZAsRelative = false;
		_rng.Randomize();
	}

	public void Alarm() => _alarmUntil = _clock + 0.6;

	public void Float(string text, Color color)
	{
		_floatText = text;
		_floatColor = color;
		_floatAt = _clock;
	}

	/// <summary>A drink tips over: a burst of drops.</summary>
	public void Splash()
	{
		Tray tray = Balance.Model;
		Vector2 dir = new Vector2((float)tray.SloshX, (float)tray.SloshY * 0.4f).Normalized();
		if (dir == Vector2.Zero)
		{
			dir = Vector2.Right;
		}
		Color color = Drinks.Count > 0 ? DrinkColor(Drinks[^1]) : new Color(0.6f, 0.4f, 0.25f);
		for (int i = 0; i < 22; i++)
		{
			_drops.Add(new Drop
			{
				Position = Center + dir * RadiusX * 0.6f,
				Velocity = dir.Rotated(_rng.RandfRange(-0.7f, 0.7f)) * _rng.RandfRange(60f, 160f) + new Vector2(0f, -_rng.RandfRange(40f, 110f)),
				Color = color,
			});
		}
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		float dt = (float)delta;
		Tray tray = Balance?.Model;
		if (tray != null && Visible && tray.Tilt > 0.85 && Drinks.Count > 0 && _rng.Randf() < (float)(tray.Tilt - 0.8) * 0.6f)
		{
			// Drops over the rim on the side the liquid leans to.
			Vector2 dir = new Vector2((float)tray.SloshX, (float)tray.SloshY * 0.4f).Normalized();
			_drops.Add(new Drop
			{
				Position = Center + new Vector2(dir.X * RadiusX * 0.7f, -14f),
				Velocity = dir * _rng.RandfRange(30f, 70f) + new Vector2(0f, -_rng.RandfRange(20f, 60f)),
				Color = DrinkColor(Drinks[_rng.RandiRange(0, Drinks.Count - 1)]),
			});
		}
		for (int i = _drops.Count - 1; i >= 0; i--)
		{
			Drop d = _drops[i];
			d.Age += dt;
			d.Velocity.Y += 420f * dt;
			d.Position += d.Velocity * dt;
			if (d.Age > 0.9f)
			{
				_drops.RemoveAt(i);
			}
		}
		QueueRedraw();
	}

	public override void _Draw()
	{
		Tray tray = Balance?.Model;
		if (tray == null)
		{
			return;
		}
		float sx = (float)tray.SloshX, sy = (float)tray.SloshY;
		float tilt = (float)tray.Tilt;
		// The whole tray leans a little with the liquid.
		float lean = Mathf.Clamp(sx, -1.2f, 1.2f) * 0.1f;
		DrawSetTransform(Center, lean);

		// Shadow, tray, rim (steel → amber → red).
		DrawEllipse(new Vector2(2f, 7f), RadiusX + 2f, RadiusY + 2f, new Color(0f, 0f, 0f, 0.25f));
		Color rim = new Color(0.72f, 0.76f, 0.8f);
		if (tilt > 0.55f)
		{
			rim = rim.Lerp(new Color(1f, 0.75f, 0.3f), Mathf.Clamp((tilt - 0.55f) / 0.3f, 0f, 1f));
		}
		bool alarm = _clock < _alarmUntil || tray.Overflow > 0;
		if (alarm)
		{
			rim = new Color(1f, 0.4f, 0.3f).Lerp(Colors.White, 0.3f * Mathf.Sin((float)_clock * 30f));
		}
		DrawEllipse(Vector2.Zero, RadiusX + 3f, RadiusY + 3f, rim.Darkened(0.35f));
		DrawEllipse(Vector2.Zero, RadiusX + 1.5f, RadiusY + 1.5f, rim);
		DrawEllipse(Vector2.Zero, RadiusX - 2f, RadiusY - 2f, new Color(0.38f, 0.42f, 0.47f));
		DrawEllipse(new Vector2(-6f, -3f), RadiusX * 0.6f, RadiusY * 0.45f, new Color(1f, 1f, 1f, 0.1f));

		// Glasses, back row first.
		int shown = Mathf.Min(Drinks.Count, 4);
		Vector2[] spots = shown switch
		{
			1 => new[] { new Vector2(0f, 1f) },
			2 => new[] { new Vector2(-14f, 1f), new Vector2(14f, 1f) },
			3 => new[] { new Vector2(0f, -4f), new Vector2(-19f, 4f), new Vector2(19f, 4f) },
			_ => new[] { new Vector2(-11f, -5f), new Vector2(11f, -5f), new Vector2(-22f, 4f), new Vector2(22f, 4f) },
		};
		for (int i = 0; i < shown; i++)
		{
			DrawGlass(spots[i], DrinkColor(Drinks[i]), sx, sy, i);
		}
		if (Drinks.Count > 4)
		{
			DrawString(ThemeDB.FallbackFont, new Vector2(RadiusX - 2f, -18f), $"+{Drinks.Count - 4}", HorizontalAlignment.Left, -1, 11, Colors.White);
		}
		if (alarm)
		{
			DrawCircle(new Vector2(0f, -44f), 9f, new Color(1f, 0.35f, 0.3f, 0.9f));
			DrawString(ThemeDB.FallbackFont, new Vector2(-3f, -39f), "!", HorizontalAlignment.Left, -1, 14, Colors.White);
		}
		DrawSetTransform(Vector2.Zero);

		foreach (Drop d in _drops)
		{
			DrawCircle(d.Position, 2.2f * (1f - d.Age * 0.6f), new Color(d.Color, 1f - d.Age));
		}
		if (_clock - _floatAt < 1.4 && _floatText != null)
		{
			float t = (float)(_clock - _floatAt);
			Vector2 p = Center + new Vector2(-70f, -58f - t * 16f);
			Color c = new Color(_floatColor, Mathf.Clamp(1.6f - t * 1.2f, 0f, 1f));
			Font font = ThemeDB.FallbackFont;
			DrawString(font, p + new Vector2(1f, 1f), _floatText, HorizontalAlignment.Center, 140f, 13, new Color(0f, 0f, 0f, c.A * 0.8f));
			DrawString(font, p, _floatText, HorizontalAlignment.Center, 140f, 13, c);
		}
	}

	/// <summary>A small glass: the liquid surface leans with x and bobs with y.</summary>
	private void DrawGlass(Vector2 at, Color liquid, float sx, float sy, int index)
	{
		const float w = 13f, h = 23f;
		Vector2 bottom = at + new Vector2(0f, 2f);
		float phase = index * 0.7f;
		float lean = Mathf.Clamp(sx, -1.3f, 1.3f) * 5f;
		float bob = Mathf.Clamp(sy, -1.3f, 1.3f) * 2.5f + Mathf.Sin((float)_clock * 5f + phase) * 0.4f;
		float level = h * 0.62f;
		// Glass body (slightly narrower at the bottom).
		Vector2[] body = { bottom + new Vector2(-w * 0.4f, 0f), bottom + new Vector2(w * 0.4f, 0f), bottom + new Vector2(w * 0.5f, -h), bottom + new Vector2(-w * 0.5f, -h) };
		DrawColoredPolygon(body, new Color(0.75f, 0.9f, 1f, 0.18f));
		// Liquid with a leaning surface.
		float leftY = -level + lean + bob, rightY = -level - lean + bob;
		leftY = Mathf.Clamp(leftY, -h, 0f);
		rightY = Mathf.Clamp(rightY, -h, 0f);
		Vector2[] fill =
		{
			bottom + new Vector2(-w * 0.4f, 0f), bottom + new Vector2(w * 0.4f, 0f),
			bottom + new Vector2(w * (0.4f - 0.1f * rightY / h), rightY), bottom + new Vector2(-w * (0.4f - 0.1f * leftY / h), leftY),
		};
		DrawColoredPolygon(fill, new Color(liquid, 0.9f));
		DrawLine(fill[3], fill[2], liquid.Lightened(0.45f), 1.4f);
		// Glass outline and a highlight.
		DrawPolyline(new[] { body[3], body[0], body[1], body[2] }, new Color(0.85f, 0.95f, 1f, 0.7f), 1.1f);
		DrawLine(body[3], body[2], new Color(0.85f, 0.95f, 1f, 0.5f), 1f);
		DrawLine(bottom + new Vector2(-w * 0.25f, -3f), bottom + new Vector2(-w * 0.32f, -h + 3f), new Color(1f, 1f, 1f, 0.35f), 1f);
	}

	private void DrawEllipse(Vector2 center, float rx, float ry, Color color)
	{
		Vector2[] points = new Vector2[28];
		for (int i = 0; i < points.Length; i++)
		{
			float a = i * Mathf.Tau / points.Length;
			points[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
		}
		DrawColoredPolygon(points, color);
	}

	/// <summary>Colour of a drink: the mix of its ingredients' colours (amber if unknown).</summary>
	private static Color DrinkColor(ItemStack drink)
	{
		string[] ids = (drink?.Get("zutaten") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries);
		Color sum = new Color(0f, 0f, 0f, 0f);
		int count = 0;
		foreach (string id in ids)
		{
			IngredientDef ingredient = BarLibrary.Ingredient(id);
			if (ingredient != null && Color.HtmlIsValid(ingredient.Color))
			{
				Color c = Color.FromHtml(ingredient.Color);
				sum = new Color(sum.R + c.R, sum.G + c.G, sum.B + c.B);
				count++;
			}
		}
		return count == 0 ? new Color(0.85f, 0.55f, 0.25f) : new Color(sum.R / count, sum.G / count, sum.B / count);
	}
}
