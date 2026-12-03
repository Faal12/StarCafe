using System.Collections.Generic;
using Godot;

/// <summary>
/// Shows the bought upgrades in the taproom (the rules are in the backend, <see cref="StarCafeGame.Upgrades"/>):
/// bar stools in front of the counter, the jukebox, the neon sign on the back wall, the cold store next to the
/// supply terminal, lamps and decoration. Everything is drawn in code; it updates when something is bought or loaded.
/// </summary>
public partial class TavernUpgradeProps : Node2D
{
	private readonly Dictionary<string, Node2D> _props = new Dictionary<string, Node2D>();

	public override void _EnterTree()
	{
		StarCafeGame.Current.EconomyChanged += Sync;
	}

	public override void _ExitTree()
	{
		StarCafeGame.Current.EconomyChanged -= Sync;
	}

	public override void _Ready()
	{
		Sync();
	}

	private void Sync()
	{
		Place("barhocker", () => new StoolsProp(), new Vector2(0f, 0f));
		Place("musikbox", () => new JukeboxProp(), new Vector2(1392f, 214f));
		Place("leuchtreklame", () => new NeonSignProp(), new Vector2(1268f, 84f));
		Place("kuehllager", () => new ColdStoreProp(), new Vector2(592f, 232f));
		Place("deko", () => new DecorProp(), new Vector2(0f, 0f));
	}

	/// <summary>Adds the prop if the upgrade is owned, removes it if not (e.g. after loading an older save).</summary>
	private void Place(string id, System.Func<Node2D> make, Vector2 position)
	{
		bool owned = StarCafeGame.Current.OwnsUpgrade(id);
		if (owned && !_props.ContainsKey(id))
		{
			Node2D prop = make();
			prop.Position = position;
			prop.Name = id;
			AddChild(prop);
			_props[id] = prop;
		}
		else if (!owned && _props.Remove(id, out Node2D gone))
		{
			gone.QueueFree();
		}
	}
}

/// <summary>Base for an upgrade prop: sorted by its foot like the other things in the room, redrawn every frame.</summary>
public abstract partial class UpgradeProp : Node2D
{
	protected double Clock;

	public override void _Ready()
	{
		ZIndex = Mathf.RoundToInt(GlobalPosition.Y);
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		QueueRedraw();
	}

	protected void Shadow(Vector2 at, float rx, float ry, float alpha = 0.35f)
	{
		DrawSetTransform(at, 0f, new Vector2(1f, ry / rx));
		DrawCircle(Vector2.Zero, rx, new Color(0f, 0f, 0f, alpha));
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}
}

/// <summary>Two brass bar stools in front of the counter (each its own depth, so the Wirt walks around them).</summary>
public partial class StoolsProp : Node2D
{
	public override void _Ready()
	{
		foreach (float x in new[] { 712f, 1012f })
		{
			AddChild(new StoolProp { Position = new Vector2(x, 300f) });
		}
	}
}

public partial class StoolProp : UpgradeProp
{
	public override void _Draw()
	{
		Shadow(new Vector2(0f, 1f), 15f, 5f);
		Color brass = new Color(0.72f, 0.55f, 0.28f);
		DrawLine(new Vector2(-9f, 0f), new Vector2(-4f, -26f), brass.Darkened(0.2f), 2.5f);
		DrawLine(new Vector2(9f, 0f), new Vector2(4f, -26f), brass.Darkened(0.2f), 2.5f);
		DrawLine(new Vector2(0f, 2f), new Vector2(0f, -26f), brass, 2.5f);
		DrawLine(new Vector2(-7f, -9f), new Vector2(7f, -9f), brass.Darkened(0.1f), 2f);
		// round red leather seat
		DrawSetTransform(new Vector2(0f, -29f), 0f, new Vector2(1f, 0.42f));
		DrawCircle(Vector2.Zero, 13f, new Color(0.35f, 0.08f, 0.07f));
		DrawCircle(new Vector2(0f, -3f), 12f, new Color(0.55f, 0.13f, 0.1f));
		DrawCircle(new Vector2(-4f, -6f), 4f, new Color(1f, 1f, 1f, 0.12f));
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}
}

/// <summary>A jukebox with running lights and notes rising from it.</summary>
public partial class JukeboxProp : UpgradeProp
{
	public override void _Ready()
	{
		base._Ready();
		DeckBuilder.Glow(this, new Vector2(0f, -40f), new Color(1f, 0.55f, 0.85f), 0.9f, 0.6f);
	}

	public override void _Draw()
	{
		float t = (float)Clock;
		Shadow(new Vector2(0f, 1f), 26f, 6f);
		Color wood = new Color(0.36f, 0.2f, 0.12f);
		// body with a round top
		DrawRect(new Rect2(-22f, -52f, 44f, 52f), wood);
		DrawCircle(new Vector2(0f, -52f), 22f, wood);
		DrawRect(new Rect2(-22f, -52f, 6f, 52f), new Color(1f, 1f, 1f, 0.05f));
		// glowing arch: colours run around
		for (int i = 0; i < 14; i++)
		{
			float a = Mathf.Pi + i / 13f * Mathf.Pi;
			Vector2 p = new Vector2(0f, -52f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 17f;
			float hue = Mathf.PosMod(i / 14f + t * 0.25f, 1f);
			DrawCircle(p, 2.4f, Color.FromHsv(hue, 0.6f, 1f));
		}
		// window with the records, speaker grille
		DrawRect(new Rect2(-13f, -60f, 26f, 16f), new Color(0.1f, 0.06f, 0.08f));
		for (int i = 0; i < 4; i++)
		{
			DrawLine(new Vector2(-10f + i * 6.5f, -58f), new Vector2(-10f + i * 6.5f, -47f), new Color(0.9f, 0.8f, 0.6f, 0.6f), 2f);
		}
		DrawRect(new Rect2(-15f, -36f, 30f, 26f), new Color(0.15f, 0.08f, 0.06f));
		for (int i = 0; i < 5; i++)
		{
			DrawLine(new Vector2(-13f, -32f + i * 5f), new Vector2(13f, -32f + i * 5f), new Color(0.6f, 0.4f, 0.25f, 0.6f), 1f);
		}
		DrawLine(new Vector2(-18f, -6f), new Vector2(18f, -6f), new Color(1f, 0.6f, 0.85f, 0.8f), 2f);
		// rising notes
		Font font = ThemeDB.FallbackFont;
		for (int i = 0; i < 3; i++)
		{
			float k = Mathf.PosMod(t * 0.35f + i / 3f, 1f);
			Vector2 p = new Vector2(10f + Mathf.Sin(k * 6f + i) * 10f, -76f - k * 46f);
			DrawString(font, p, i % 2 == 0 ? "♪" : "♫", HorizontalAlignment.Left, -1, 14, new Color(1f, 0.75f, 0.9f, 1f - k));
		}
	}
}

/// <summary>"STAR CAFE" in red neon on the back wall; flickers now and then.</summary>
public partial class NeonSignProp : UpgradeProp
{
	public override void _Ready()
	{
		// On the wall: drawn above the floor things right below it.
		ZIndex = 0;
		DeckBuilder.Glow(this, new Vector2(0f, 0f), new Color(1f, 0.3f, 0.35f), 1.4f, 0.8f);
	}

	public override void _Draw()
	{
		float t = (float)Clock;
		// a short flicker every few seconds
		float phase = Mathf.PosMod(t, 5.3f);
		bool flicker = phase > 4.9f && Mathf.PosMod(t * 23f, 1f) < 0.5f;
		Color neon = flicker ? new Color(0.5f, 0.15f, 0.18f) : new Color(1f, 0.32f, 0.38f);
		DrawRect(new Rect2(-92f, -22f, 184f, 44f), new Color(0.05f, 0.05f, 0.07f, 0.85f));
		DrawRect(new Rect2(-92f, -22f, 184f, 44f), new Color(0.35f, 0.3f, 0.3f), false, 1.5f);
		Font font = ThemeDB.FallbackFont;
		for (int glow = 3; glow >= 0; glow--)
		{
			Color c = glow == 0 ? neon.Lightened(0.45f) : new Color(neon, 0.12f);
			DrawStringOutline(font, new Vector2(-86f, 9f), "STAR CAFE", HorizontalAlignment.Center, 172f, 24, glow * 4, c);
		}
		DrawString(font, new Vector2(-86f, 9f), "STAR CAFE", HorizontalAlignment.Center, 172f, 24, neon.Lightened(0.6f));
		// little cyan star
		DrawCircle(new Vector2(80f, -12f), 3f, flicker ? new Color(0.2f, 0.4f, 0.45f) : new Color(0.5f, 0.95f, 1f));
	}
}

/// <summary>A frosted cold-store cabinet next to the supply terminal.</summary>
public partial class ColdStoreProp : UpgradeProp
{
	public override void _Ready()
	{
		base._Ready();
		DeckBuilder.Glow(this, new Vector2(0f, -30f), new Color(0.55f, 0.8f, 1f), 0.6f, 0.4f);
	}

	public override void _Draw()
	{
		float t = (float)Clock;
		Shadow(new Vector2(0f, 1f), 26f, 6f);
		DrawRect(new Rect2(-24f, -62f, 48f, 62f), new Color(0.7f, 0.76f, 0.8f));
		DrawRect(new Rect2(-24f, -62f, 48f, 62f), new Color(0.3f, 0.36f, 0.4f), false, 1.5f);
		DrawRect(new Rect2(-20f, -58f, 40f, 34f), new Color(0.35f, 0.55f, 0.7f));
		// bottles behind the frosted glass
		for (int i = 0; i < 5; i++)
		{
			DrawRect(new Rect2(-17f + i * 7.5f, -50f, 5f, 22f), new Color(0.2f, 0.35f, 0.45f));
		}
		DrawRect(new Rect2(-20f, -58f, 40f, 34f), new Color(0.85f, 0.95f, 1f, 0.35f));
		// frost at the edges
		for (int i = 0; i < 9; i++)
		{
			DrawCircle(new Vector2(-20f + i * 5f, -58f + (i % 2) * 2f), 2.2f, new Color(1f, 1f, 1f, 0.6f));
		}
		DrawRect(new Rect2(16f, -20f, 3f, 12f), new Color(0.3f, 0.32f, 0.35f));
		DrawCircle(new Vector2(-15f, -14f), 2f, Mathf.PosMod(t, 2f) < 1.6f ? new Color(0.4f, 0.9f, 1f) : new Color(0.2f, 0.35f, 0.4f));
		DrawString(ThemeDB.FallbackFont, new Vector2(-12f, -10f), "−18°", HorizontalAlignment.Left, -1, 9, new Color(0.15f, 0.25f, 0.3f));
	}
}

/// <summary>Warm string lights along the back wall and two potted plants.</summary>
public partial class DecorProp : Node2D
{
	public override void _Ready()
	{
		AddChild(new StringLightsProp { Position = new Vector2(0f, 0f) });
		AddChild(new PlantProp { Position = new Vector2(196f, 236f) });
		AddChild(new PlantProp { Position = new Vector2(1186f, 232f), Lean = -1f });
		DeckBuilder.Glow(this, new Vector2(420f, 120f), new Color(1f, 0.78f, 0.45f), 1.6f, 0.35f);
		DeckBuilder.Glow(this, new Vector2(1560f, 120f), new Color(1f, 0.78f, 0.45f), 1.4f, 0.3f);
	}
}

public partial class StringLightsProp : UpgradeProp
{
	public override void _Ready()
	{
		ZIndex = 0;
	}

	/// <summary>Spans along the back wall (world x), sagging between the hooks.</summary>
	private static readonly (float From, float To)[] Spans = { (170f, 420f), (420f, 690f), (1160f, 1390f), (1530f, 1780f) };

	public override void _Draw()
	{
		float t = (float)Clock;
		int bulb = 0;
		foreach ((float from, float to) in Spans)
		{
			Vector2 prev = new Vector2(from, 128f);
			for (int i = 1; i <= 16; i++)
			{
				float k = i / 16f;
				Vector2 p = new Vector2(Mathf.Lerp(from, to, k), 128f + Mathf.Sin(k * Mathf.Pi) * 18f);
				DrawLine(prev, p, new Color(0.15f, 0.12f, 0.1f), 1.2f);
				prev = p;
				if (i % 2 == 0 && i < 16)
				{
					float tw = 0.75f + 0.25f * Mathf.Sin(t * 2.2f + bulb * 1.7f);
					Color c = new Color(1f, 0.78f, 0.42f);
					DrawCircle(p + new Vector2(0f, 3f), 5f, new Color(c, 0.18f * tw));
					DrawCircle(p + new Vector2(0f, 3f), 2.2f, new Color(c.Lightened(0.3f), tw));
					bulb++;
				}
			}
		}
	}
}

public partial class PlantProp : UpgradeProp
{
	public float Lean { get; set; } = 1f;

	public override void _Draw()
	{
		float t = (float)Clock;
		Shadow(new Vector2(0f, 1f), 15f, 4f);
		// pot
		Vector2[] pot = { new Vector2(-12f, -20f), new Vector2(12f, -20f), new Vector2(9f, 0f), new Vector2(-9f, 0f) };
		DrawColoredPolygon(pot, new Color(0.45f, 0.25f, 0.16f));
		DrawRect(new Rect2(-13f, -22f, 26f, 4f), new Color(0.55f, 0.32f, 0.2f));
		// alien fronds, swaying a little
		for (int i = 0; i < 7; i++)
		{
			float a = -Mathf.Pi / 2f + (i - 3) * 0.38f * Lean + Mathf.Sin(t * 0.9f + i) * 0.05f;
			Vector2 tip = new Vector2(0f, -22f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (26f + (i % 3) * 8f);
			Vector2 mid = new Vector2(0f, -22f).Lerp(tip, 0.5f) + new Vector2(Lean * 4f, -4f);
			DrawPolyline(new[] { new Vector2(0f, -22f), mid, tip }, new Color(0.25f, 0.55f, 0.4f), 3f);
			DrawCircle(tip, 3f, new Color(0.55f, 0.95f, 0.75f, 0.85f));
		}
	}
}
