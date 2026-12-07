using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The supply terminal in the taproom, left of the bar: the market of the traders, the shelf, upgrades, the cash book
/// (<see cref="SupplyWindow"/>). Drawn in code: a standing console with a slanted screen and a delivery hatch.
/// The screen shows a live price curve and the shelf; the lamp blinks amber when a bottle runs low,
/// red when the till is in the red, and a "!" blinks while there is market news the player has not read.
/// </summary>
public partial class SupplyTerminal : Node2D, IWheelSource
{
	[Export]
	public float Radius { get; set; } = 70f;

	private double _clock;

	public override void _Ready()
	{
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = Radius } });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
		AddChild(area);
		ZIndex = Mathf.RoundToInt(GlobalPosition.Y);
		DeckBuilder.Glow(this, new Vector2(0f, -64f), new Color(0.45f, 0.9f, 1f), 0.9f, 0.45f);
	}

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		QueueRedraw();
	}

	/// <summary>New market news since the player last opened the terminal.</summary>
	private static bool UnreadNews =>
		StarCafeGame.Current.LastWeekReport.Market.Count > 0 && SupplyWindow.SeenReport != StarCafeGame.Current.LastWeekReport;

	/// <summary>The good whose price moved most since last week (for the curve on the screen).</summary>
	private static MarketGood Mover =>
		StarCafeGame.Current.StockedIngredients.Select(i => StarCafeGame.Current.MarketGood(i.Id)).Where(g => g != null && g.History.Count >= 2)
			.OrderByDescending(g => System.Math.Abs(g.ReferencePrice - g.LastReferencePrice) / (double)System.Math.Max(1, g.LastReferencePrice))
			.FirstOrDefault();

	/// <summary>A bottle on the shelf is (almost) empty.</summary>
	private static bool RunningLow =>
		StarCafeGame.Current.StockedIngredients.Any(i => StarCafeGame.Current.Portions(i.Id) <= StarCafeGame.LowPortions);

	public override void _Draw()
	{
		Color steel = new Color(0.2f, 0.22f, 0.25f);
		Color cyan = new Color(0.45f, 0.9f, 1f);
		// shadow, foot, column
		DrawSetTransform(new Vector2(0f, 1f), 0f, new Vector2(1f, 0.25f));
		DrawCircle(Vector2.Zero, 26f, new Color(0f, 0f, 0f, 0.35f));
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
		DrawRect(new Rect2(-18f, -8f, 36f, 8f), new Color(0.08f, 0.09f, 0.1f));
		DrawRect(new Rect2(-12f, -50f, 24f, 44f), steel);
		DrawRect(new Rect2(-12f, -50f, 4f, 44f), new Color(1f, 1f, 1f, 0.06f));
		// delivery hatch with hazard stripes
		DrawRect(new Rect2(-9f, -30f, 18f, 14f), new Color(0.1f, 0.11f, 0.12f));
		for (int i = 0; i < 4; i++)
		{
			DrawLine(new Vector2(-9f + i * 5f, -16f), new Vector2(-5f + i * 5f, -20f), new Color(0.95f, 0.75f, 0.2f, 0.8f), 1.5f);
		}
		// slanted screen
		Vector2[] head = { new Vector2(-28f, -84f), new Vector2(28f, -84f), new Vector2(24f, -48f), new Vector2(-24f, -48f) };
		DrawColoredPolygon(head, new Color(0.15f, 0.2f, 0.24f));
		Vector2[] screen = { new Vector2(-24f, -81f), new Vector2(24f, -81f), new Vector2(21f, -52f), new Vector2(-21f, -52f) };
		DrawColoredPolygon(screen, new Color(0.02f, 0.06f, 0.08f));
		// on the screen, top: a price curve that draws itself again and again (the good that moved most)
		MarketGood mover = Mover;
		if (mover != null)
		{
			IReadOnlyList<int> points = mover.History;
			int min = points.Min(), max = points.Max();
			float span = Mathf.Max(1, max - min);
			float reveal = Mathf.Clamp(Mathf.PosMod((float)_clock, 5f) / 2.5f, 0f, 1f);
			int shown = Mathf.Max(2, Mathf.CeilToInt(reveal * points.Count));
			Vector2[] line = new Vector2[shown];
			for (int i = 0; i < shown; i++)
			{
				line[i] = new Vector2(-20f + i * 40f / (points.Count - 1), -66f - (points[i] - min) / span * 11f);
			}
			bool up = mover.ReferencePrice >= mover.LastReferencePrice;
			Color curve = up ? new Color(1f, 0.55f, 0.45f) : new Color(0.5f, 1f, 0.65f);
			DrawPolyline(line, new Color(curve, 0.9f), 1f, true);
			DrawCircle(line[^1], 1.3f, curve);
		}
		DrawLine(new Vector2(-21f, -63f), new Vector2(21f, -63f), new Color(cyan, 0.15f), 1f);
		// bottom: little bottle bars (how full the shelf is)
		List<IngredientDef> stocked = StarCafeGame.Current.StockedIngredients.Take(9).ToList();
		for (int i = 0; i < stocked.Count; i++)
		{
			int portions = StarCafeGame.Current.Portions(stocked[i].Id);
			float full = Mathf.Clamp(portions / (float)(StarCafeGame.MaxBottles * StarCafeGame.PortionsPerBottle), 0f, 1f);
			float h = 2f + 7f * full;
			Color c = portions <= 0 ? new Color(1f, 0.4f, 0.35f) : portions <= StarCafeGame.LowPortions ? new Color(1f, 0.8f, 0.3f) : cyan;
			DrawRect(new Rect2(-19f + i * 4.4f, -53f - h, 3f, h), new Color(c, 0.85f));
		}
		// unread market news: a blinking "!" in the corner of the screen
		if (UnreadNews && Mathf.PosMod((float)_clock, 1f) < 0.6f)
		{
			DrawRect(new Rect2(15f, -80f, 7f, 9f), new Color(0.95f, 0.75f, 0.25f, 0.9f));
			DrawRect(new Rect2(18f, -79f, 1.2f, 4.5f), new Color(0.1f, 0.06f, 0f));
			DrawRect(new Rect2(18f, -73.5f, 1.2f, 1.2f), new Color(0.1f, 0.06f, 0f));
		}
		// lamp
		float t = (float)_clock;
		bool debt = StarCafeGame.Current.Credits < 0;
		bool low = RunningLow;
		Color lamp = debt ? new Color(1f, 0.3f, 0.25f) : low ? new Color(1f, 0.72f, 0.25f) : new Color(0.45f, 1f, 0.62f);
		bool on = debt || low ? Mathf.PosMod(t, 0.9f) < 0.45f : Mathf.PosMod(t, 3f) < 0.15f;
		DrawCircle(new Vector2(0f, -88f), 3f, new Color(0.1f, 0.1f, 0.1f));
		DrawCircle(new Vector2(0f, -88f), 2.2f, on ? lamp : lamp.Darkened(0.7f));
		if (on && (debt || low))
		{
			DrawCircle(new Vector2(0f, -88f), 6f, new Color(lamp, 0.25f));
		}
	}

	public Node2D WheelNode => this;

	public string WheelTitle => "Lieferterminal";

	public void CollectOptions(List<WheelOption> options)
	{
		options.Add(new WheelOption { Label = UnreadNews ? "Markt: Neuigkeiten!" : "Markt & Händler", Glyph = "◆", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Markt) });
		options.Add(new WheelOption { Label = RunningLow ? "Nachbestellen!" : "Vorrat", Glyph = "▤", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Vorrat) });
		options.Add(new WheelOption { Label = "Taverne ausbauen", Glyph = "✦", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Ausbau) });
		options.Add(new WheelOption { Label = "Wochenbuch", Glyph = "₡", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Wochenbuch) });
	}
}
