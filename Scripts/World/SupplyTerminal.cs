using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The supply terminal in the taproom, left of the bar: order bottles, buy upgrades, read the cash book
/// (<see cref="SupplyWindow"/>). Drawn in code: a standing console with a slanted screen and a delivery hatch.
/// The lamp blinks amber when a bottle runs low and red when the till is in the red.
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
		// on the screen: little bottle bars (how full the shelf is) and a crate
		List<IngredientDef> stocked = StarCafeGame.Current.StockedIngredients.Take(8).ToList();
		for (int i = 0; i < stocked.Count; i++)
		{
			int portions = StarCafeGame.Current.Portions(stocked[i].Id);
			float full = Mathf.Clamp(portions / (float)(StarCafeGame.MaxBottles * StarCafeGame.PortionsPerBottle), 0f, 1f);
			float h = 3f + 16f * full;
			Color c = portions <= 0 ? new Color(1f, 0.4f, 0.35f) : portions <= StarCafeGame.LowPortions ? new Color(1f, 0.8f, 0.3f) : cyan;
			DrawRect(new Rect2(-19f + i * 4.6f, -56f - h, 3f, h), new Color(c, 0.85f));
		}
		DrawRect(new Rect2(8f, -72f, 11f, 9f), new Color(cyan, 0.5f), false, 1f);
		DrawLine(new Vector2(8f, -68f), new Vector2(19f, -68f), new Color(cyan, 0.5f), 1f);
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
		options.Add(new WheelOption { Label = RunningLow ? "Nachbestellen!" : "Vorrat & Lieferant", Glyph = "▤", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Vorrat) });
		options.Add(new WheelOption { Label = "Taverne ausbauen", Glyph = "✦", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Ausbau) });
		options.Add(new WheelOption { Label = "Wochenbuch", Glyph = "₡", Run = () => SupplyWindow.Open(this, SupplyWindow.Tab.Wochenbuch) });
	}
}
