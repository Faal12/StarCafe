using Godot;

/// <summary>
/// The room behind the counter, painted in code (no physics): a cozy back-room bar with warm wood, brass and soft lamp light,
/// and a little technology (teal glow, induction plate, holo pad). Wooden shelves with amber back-light, a wooden counter,
/// a round porthole with the designer's sky, Floki keeping an eye on things.
/// The window onto space has its own view (<see cref="WindowView"/>). Positions are the constants in <see cref="BarCounterView"/>.
/// </summary>
public partial class BarBackdrop : Node2D
{
	private static readonly float[] LampX = { 170f, 470f, 800f };

	private static readonly Color Amber = new Color(1f, 0.78f, 0.45f);

	private Texture2D _floki;

	private Texture2D _sky;

	public BarCounterView View { get; set; }

	public override void _Ready()
	{
		_floki = ResourceLoader.Exists("res://Assets/Characters/Floki/floki_world.png") ? GD.Load<Texture2D>("res://Assets/Characters/Floki/floki_world.png") : null;
		_sky = BarLook.Stars(low: true);
	}

	public override void _Process(double delta) => QueueRedraw();

	public override void _Draw()
	{
		float time = Time.GetTicksMsec() / 1000f;
		DrawWall();
		DrawPorthole(time);
		DrawShelves();
		DrawLamps(time);
		DrawFloki(time);
		DrawCounter();
		DrawStations(time);
		DrawVignette();
	}

	// ───────────── wall ─────────────

	private void DrawWall()
	{
		// the hull of the ship: steel bulkhead panels, rivets, a pipe run
		BarLook.DrawHull(this, new Rect2(0f, 0f, 1152f, 392f));
		DrawRect(new Rect2(0f, 392f, 1152f, BarCounterView.CounterTop - 392f), BarLook.Steel);
		// wooden wainscot on the lower wall, with a brass rail on top
		BarLook.DrawPlanks(this, new Rect2(0f, 392f, 1152f, BarCounterView.CounterTop - 392f), BarLook.WoodDark, false, 21, 36f);
		DrawRect(new Rect2(0f, 388f, 1152f, 6f), BarLook.Wood);
		DrawRect(new Rect2(0f, 388f, 1152f, 2f), new Color(BarLook.Brass, 0.8f));
	}

	/// <summary>A round brass porthole with the designer's sky: a small window onto space (the big one is the "Fenster" view).</summary>
	private void DrawPorthole(float time)
	{
		Vector2 c = new Vector2(1088f, 446f);
		const float r = 36f;
		DrawCircle(c, r + 8f, BarLook.Brass.Darkened(0.2f));
		DrawCircle(c, r + 3f, BarLook.Brass);
		DrawCircle(c, r, new Color(0.05f, 0.07f, 0.16f));
		if (_sky != null)
		{
			// the sky image, drawn in thin horizontal slices that follow the circle (a square piece of the picture is mapped onto it)
			Vector2 tex = _sky.GetSize();
			float side = tex.X * 0.2f;
			Vector2 origin = new Vector2(tex.X * (0.38f + 0.05f * Mathf.Sin(time * 0.08f)), tex.Y * 0.22f);
			for (float y = -r; y < r; y += 2f)
			{
				float half = Mathf.Sqrt(Mathf.Max(0f, r * r - y * y));
				Rect2 dst = new Rect2(c.X - half, c.Y + y, half * 2f, 2f);
				Rect2 src = new Rect2(origin.X + (dst.Position.X - (c.X - r)) / (2f * r) * side, origin.Y + (y + r) / (2f * r) * side, dst.Size.X / (2f * r) * side, 2f / (2f * r) * side);
				DrawTextureRectRegion(_sky, dst, src);
			}
		}
		DrawArc(c, r, 0f, Mathf.Tau, 40, new Color(BarLook.Brass, 0.9f), 3f, true);
		DrawArc(c, r - 6f, Mathf.Pi * 1.1f, Mathf.Pi * 1.6f, 16, new Color(1f, 1f, 1f, 0.35f), 3f, true);
		for (int i = 0; i < 8; i++)
		{
			float a = i / 8f * Mathf.Tau;
			DrawCircle(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r + 5.5f), 2f, BarLook.Brass.Darkened(0.35f));
		}
	}

	// ───────────── shelves ─────────────

	private void DrawShelves()
	{
		float left = BarCounterView.ShelfLeft;
		float width = BarCounterView.ShelfRight - BarCounterView.ShelfLeft;
		foreach (float y in BarCounterView.ShelfTops)
		{
			// warm back-light behind the bottles
			DrawRect(new Rect2(left, y - 96f, width, 96f), new Color(Amber, 0.05f));
			// the plank
			BarLook.DrawPlanks(this, new Rect2(left - 8f, y, width + 16f, 14f), BarLook.WoodLight, false, (int)y, 140f);
			DrawRect(new Rect2(left - 8f, y, width + 16f, 2f), new Color(1f, 0.92f, 0.75f, 0.55f));
			DrawRect(new Rect2(left - 8f, y + 14f, width + 16f, 3f), new Color(0f, 0f, 0f, 0.4f));
			DrawRect(new Rect2(left, y + 17f, width, 10f), new Color(Amber, 0.07f));
			// brass brackets
			foreach (float x in new[] { left + 22f, left + width - 28f })
			{
				DrawRect(new Rect2(x, y + 14f, 6f, 18f), BarLook.Brass.Darkened(0.15f));
				DrawRect(new Rect2(x, y + 14f, 2f, 18f), new Color(1f, 0.9f, 0.6f, 0.5f));
			}
		}
	}

	// ───────────── lamps ─────────────

	private void DrawLamps(float time)
	{
		foreach (float x in LampX)
		{
			float sway = Mathf.Sin(time * 0.6f + x) * 0.5f;
			DrawLine(new Vector2(x, 10f), new Vector2(x + sway, 54f), new Color(0.08f, 0.06f, 0.05f), 2f);
			// soft cone of light
			DrawColoredPolygon(new Vector2[] { new Vector2(x - 14f + sway, 70f), new Vector2(x + 14f + sway, 70f), new Vector2(x + 120f, BarCounterView.CounterTop), new Vector2(x - 120f, BarCounterView.CounterTop) }, new Color(Amber, 0.035f));
			// shade
			DrawColoredPolygon(new Vector2[] { new Vector2(x - 8f + sway, 54f), new Vector2(x + 8f + sway, 54f), new Vector2(x + 18f + sway, 72f), new Vector2(x - 18f + sway, 72f) }, BarLook.Brass.Darkened(0.1f));
			DrawRect(new Rect2(x - 18f + sway, 70f, 36f, 3f), new Color(1f, 0.95f, 0.7f, 0.9f));
			DrawCircle(new Vector2(x + sway, 78f), 11f, new Color(Amber, 0.18f));
			DrawCircle(new Vector2(x + sway, 76f), 5f, new Color(1f, 0.95f, 0.75f, 0.9f));
		}
	}

	// ───────────── Floki ─────────────

	private void DrawFloki(float time)
	{
		if (_floki == null)
		{
			return;
		}
		// he hovers a few pixels above the counter (never down into it); a soft shadow on the wood shrinks while he floats up
		float lift = (Mathf.Sin(time * 1.6f) * 0.5f + 0.5f) * 5f;
		Vector2 size = _floki.GetSize() * 0.62f;
		float feet = BarCounterView.CounterTop + 2f;
		DrawSetTransform(new Vector2(1010f, feet), 0f, new Vector2(1f - lift * 0.03f, 0.16f));
		DrawCircle(Vector2.Zero, size.X * 0.42f, new Color(0f, 0f, 0f, 0.3f - lift * 0.02f));
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
		DrawTextureRect(_floki, new Rect2(1010f - size.X / 2f, feet - size.Y - lift, size.X, size.Y), false);
	}

	// ───────────── counter: wood with a brass edge ─────────────

	private void DrawCounter()
	{
		float top = BarCounterView.CounterTop;
		// the front: dark vertical planks with brass studs
		BarLook.DrawPlanks(this, new Rect2(0f, top + 14f, 1152f, 648f - top - 14f), BarLook.Wood.Darkened(0.2f), false, 33, 48f);
		for (int x = 24; x < 1152; x += 96)
		{
			DrawCircle(new Vector2(x, top + 70f), 2.4f, BarLook.Brass);
			DrawCircle(new Vector2(x - 0.7f, top + 69.3f), 1f, new Color(1f, 0.95f, 0.75f, 0.8f));
		}
		// the top slab: lighter wood, rounded front edge, brass strip underneath
		BarLook.DrawPlanks(this, new Rect2(0f, top, 1152f, 12f), BarLook.WoodLight, false, 44, 160f);
		DrawRect(new Rect2(0f, top, 1152f, 2f), new Color(1f, 0.92f, 0.75f, 0.6f));
		DrawRect(new Rect2(0f, top + 12f, 1152f, 3f), BarLook.Brass);
		DrawRect(new Rect2(0f, top + 15f, 1152f, 6f), new Color(0f, 0f, 0f, 0.28f));
		// pools of lamp light on the wood
		foreach (float x in LampX)
		{
			DrawRect(new Rect2(x - 110f, top - 3f, 220f, 4f), new Color(Amber, 0.07f));
		}
		// strip for the hint text
		DrawRect(new Rect2(12f, 588f, 1128f, 46f), new Color(0.07f, 0.045f, 0.03f, 0.9f));
		DrawRect(new Rect2(12f, 588f, 1128f, 46f), new Color(BarLook.Brass, 0.7f), false, 1f);
	}

	// ───────────── sink, induction plate, serving pad ─────────────

	private void DrawStations(float time)
	{
		float top = BarCounterView.CounterTop;
		bool shakerHeld = View?.HeldProp is ShakerProp;
		bool ready = shakerHeld && View != null && !View.Mixer.IsEmpty && !string.IsNullOrEmpty(View.Mixer.Method);
		float pulse = 0.5f + 0.5f * Mathf.Sin(time * 6f);

		// sink: a steel basin let into the wood, brass rim
		Rect2 sink = BarCounterView.SinkRect;
		DrawRect(new Rect2(sink.Position.X - 3f, top - 1f, sink.Size.X + 6f, 22f), BarLook.Brass.Darkened(0.1f));
		DrawRect(new Rect2(sink.Position.X, top, sink.Size.X, 18f), new Color(0.2f, 0.23f, 0.27f));
		DrawRect(new Rect2(sink.Position.X + 6f, top + 3f, sink.Size.X - 12f, 12f), new Color(0.05f, 0.07f, 0.1f));
		DrawRect(new Rect2(sink.Position.X, top + 15f, sink.Size.X, 3f), new Color(0.3f, 0.7f, 0.8f, shakerHeld ? 0.5f + 0.4f * pulse : 0.35f));
		Label("SPÜLE", new Vector2(sink.Position.X, top + 38f), sink.Size.X, shakerHeld && View != null && !View.Mixer.IsEmpty);

		// induction plate: black glass, a teal ring that turns orange while heating
		Vector2 burner = BarCounterView.BurnerPos;
		bool heating = View != null && View.Heating;
		DrawRect(new Rect2(burner.X - 38f, top - 11f, 76f, 11f), BarLook.Brass.Darkened(0.2f));
		DrawRect(new Rect2(burner.X - 35f, top - 9f, 70f, 9f), new Color(0.04f, 0.045f, 0.06f));
		for (int i = 0; i < 3; i++)
		{
			Color ring = heating ? new Color(1f, 0.55f - 0.1f * i, 0.2f, 0.95f - 0.2f * i) : new Color(BarLook.Teal, 0.6f - 0.15f * i);
			DrawRect(new Rect2(burner.X - 28f + i * 8f, top - 6f + i * 1.5f, 56f - i * 16f, 2f), ring);
		}
		if (heating)
		{
			DrawRect(new Rect2(burner.X - 36f, top - 17f, 72f, 6f), new Color(1f, 0.55f, 0.2f, 0.2f + 0.1f * pulse));
		}
		Label("PLATTE", new Vector2(burner.X - 50f, top + 38f), 100f, false);

		// serving pad: a brass coaster with a soft ring that glows when a prepared drink can be poured
		Vector2 glass = BarCounterView.GlassPos;
		Color fill = View?.GlassFill ?? new Color(0f, 0f, 0f, 0f);
		Color pad = ready ? new Color(0.5f, 1f, 0.7f, 0.65f + 0.35f * pulse) : new Color(Amber, 0.55f);
		DrawRect(new Rect2(glass.X - 34f, top - 4f, 68f, 4f), BarLook.Brass);
		DrawRect(new Rect2(glass.X - 34f, top - 4f, 68f, 1.5f), pad);
		for (int i = 1; i <= 3; i++)
		{
			float rise = ((time * 0.7f) + i / 3f) % 1f;
			DrawRect(new Rect2(glass.X - 28f + rise * 8f, top - 8f - rise * 30f, 56f - rise * 16f, 1.5f), new Color(pad.R, pad.G, pad.B, 0.3f * (1f - rise)));
		}
		if (fill.A > 0f)
		{
			DrawRect(new Rect2(glass.X - 20f, glass.Y - 10f, 40f, 46f), fill);
		}
		DrawRect(new Rect2(glass.X - 22f, glass.Y - 36f, 44f, 72f), new Color(0.9f, 0.95f, 1f, 0.75f), false, 2f);
		DrawRect(new Rect2(glass.X - 22f, glass.Y - 36f, 44f, 72f), new Color(1f, 1f, 1f, 0.06f));
		Label("SERVIEREN", new Vector2(glass.X - 60f, top + 38f), 120f, ready);
	}

	private void Label(string text, Vector2 pos, float width, bool highlight)
	{
		DrawString(UiTheme.BodyFont, pos, text, HorizontalAlignment.Center, width, 11, highlight ? new Color(0.6f, 1f, 0.8f) : new Color(1f, 0.88f, 0.65f, 0.85f));
	}

	/// <summary>Dark edges draw the eye to the middle of the counter.</summary>
	private void DrawVignette()
	{
		for (int i = 0; i < 8; i++)
		{
			float a = 0.5f * (1f - i / 8f) * (1f - i / 8f);
			DrawRect(new Rect2(i * 10f, 0f, 10f, 648f), new Color(0f, 0f, 0f, a * 0.5f));
			DrawRect(new Rect2(1152f - (i + 1) * 10f, 0f, 10f, 648f), new Color(0f, 0f, 0f, a * 0.5f));
		}
	}
}
