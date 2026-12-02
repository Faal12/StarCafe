using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Mini-game "Schlossknacken" (frontend): Varga's lark seal on the sealed door. The rules live in the backend
/// (<see cref="SealLock"/>): this window draws the copper seal – concentric rings, each with a piece of the lark – and
/// forwards turns. Mouse: point at a ring, left click / wheel down = clockwise, right click / wheel up = back.
/// Keys: W/S or Up/Down choose the ring, A/D or Left/Right turn it, H = hint, Esc = cancel. No timer.
/// </summary>
public partial class SealLockGame : CanvasLayer
{
	internal SealLock Lock { get; private set; }

	internal double Clock { get; private set; }

	/// <summary>Drawn angle of each ring (radians, clockwise), easing towards <see cref="Target"/>.</summary>
	internal float[] Visual { get; private set; }

	internal float[] Target { get; private set; }

	/// <summary>When each ring last snapped into place (for the glow), -10 = never.</summary>
	internal double[] AlignedAt { get; private set; }

	internal int Selected { get; set; }

	internal double HintUntil { get; private set; } = -1;

	internal double SolvedAt { get; private set; } = -1;

	internal Shake Shake { get; } = new Shake();

	public static bool IsOpen { get; private set; }

	private Action<bool> _done;

	private MinigameShell _shell;

	private SealBoard _board;

	private bool _finishing;

	public static void Open(Action<bool> done)
	{
		if (Engine.GetMainLoop() is not SceneTree tree || IsOpen)
		{
			return;
		}
		tree.Root.AddChild(new SealLockGame { _done = done });
	}

	public override void _Ready()
	{
		IsOpen = true;
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
		GetTree().Paused = true;
		Lock = SealLock.Generate(GamePlatform.Random);
		Visual = new float[Lock.Rings];
		Target = new float[Lock.Rings];
		AlignedAt = new double[Lock.Rings];
		for (int i = 0; i < Lock.Rings; i++)
		{
			Target[i] = Visual[i] = Lock.Position(i) * Mathf.Tau / SealLock.Steps;
			AlignedAt[i] = -10;
		}
		Selected = Math.Max(0, Lock.NextRing());
		_shell = MinigameShell.Build(this, "Frachtraum  ·  Lerchen-Siegel",
			"Dreh die Ringe, bis die Lerche wieder ganz ist. Jeder Ring nimmt über ein Zahnrad den nächsten inneren Ring "
			+ "in die Gegenrichtung mit – der innerste dreht allein. Kein Zeitdruck.");
		_board = new SealBoard { Game = this, CustomMinimumSize = new Vector2(600f, 400f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		_shell.Body.AddChild(_board);
		_shell.AddButton("Hinweis (H)", ShowHint);
		_shell.AddButton("Abbrechen (Esc)", () => Finish(false));
		_shell.Say("Klick dreht den Ring unter der Maus · Rechtsklick zurück · W/S wählen, A/D drehen", Holo.TextDim);
		MinigameSfx.Play(this, "ring", 0.4f, 0.8f);
		// Automated tests only (debug builds).
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_AUTOWIN") == "1")
		{
			GetTree().CreateTimer(1.5, processAlways: true).Timeout += () => Finish(true);
		}
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1")
		{
			GetTree().CreateTimer(0.6, processAlways: true).Timeout += DemoStep;
		}
	}

	private void DemoStep()
	{
		if (!IsInsideTree() || Lock.Solved || _finishing)
		{
			return;
		}
		int ring = Lock.NextRing();
		Selected = ring;
		Turn(ring, Lock.ShortestTurn(ring) > 0);
		GetTree().CreateTimer(0.32, processAlways: true).Timeout += DemoStep;
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		float k = 1f - Mathf.Exp(-18f * (float)delta);
		for (int i = 0; i < Lock.Rings; i++)
		{
			Visual[i] = Mathf.Lerp(Visual[i], Target[i], k);
		}
		_shell.Timer.Text = $"Züge {Lock.Moves}  ·  Ziel ≤ {Lock.Par}";
		_shell.Timer.AddThemeColorOverride("font_color", Lock.Moves <= Lock.Par ? Holo.Accent : Holo.Strong);
		_board.QueueRedraw();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			Finish(false);
			return;
		}
		if (@event is not InputEventKey { Pressed: true } key || Lock.Solved)
		{
			return;
		}
		bool handled = true;
		switch (key.PhysicalKeycode)
		{
		case Key.W or Key.Up:
			Selected = Math.Max(0, Selected - 1);
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.25f, 1.6f);
			break;
		case Key.S or Key.Down:
			Selected = Math.Min(Lock.Rings - 1, Selected + 1);
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.25f, 1.6f);
			break;
		case Key.D or Key.Right:
			Turn(Selected, clockwise: true);
			break;
		case Key.A or Key.Left:
			Turn(Selected, clockwise: false);
			break;
		case Key.H when !key.Echo:
			ShowHint();
			break;
		default:
			handled = false;
			break;
		}
		if (handled)
		{
			GetViewport().SetInputAsHandled();
		}
	}

	internal void Turn(int ring, bool clockwise)
	{
		if (_finishing || Lock.Solved)
		{
			return;
		}
		SealLockMove move = Lock.Turn(ring, clockwise);
		if (!move.Turned)
		{
			return;
		}
		float step = Mathf.Tau / SealLock.Steps * (clockwise ? 1f : -1f);
		Target[ring] += step;
		if (move.CoupledRing >= 0)
		{
			Target[move.CoupledRing] -= step;
		}
		MinigameSfx.Play(this, "rotate", 0.35f, 1.25f - ring * 0.08f);
		MinigameSfx.Play(this, "ring", 0.3f, 1f + ring * 0.1f);
		for (int i = 0; i < Lock.Rings; i++)
		{
			bool justAligned = Lock.IsAligned(i) && (i == ring || i == move.CoupledRing);
			if (justAligned)
			{
				AlignedAt[i] = Clock;
				MinigameSfx.Play(this, "click", 0.7f, 1f + i * 0.08f);
			}
		}
		if (move.Solved)
		{
			OnSolved();
		}
	}

	private void ShowHint()
	{
		int ring = Lock.NextRing();
		if (ring < 0)
		{
			return;
		}
		Selected = ring;
		HintUntil = Clock + 3.0;
		BarSfx.Play(this, BarSfx.Kind.Page, 0.4f, 1.2f);
		string way = Lock.ShortestTurn(ring) > 0 ? "im Uhrzeigersinn" : "gegen den Uhrzeigersinn";
		_shell.Say(ring == 0
			? $"Floki: Von außen anfangen. Der äußere Ring – {way}."
			: $"Floki: Außen stimmt. Jetzt Ring {ring + 1} – {way}.", Holo.Strong);
	}

	private void OnSolved()
	{
		SolvedAt = Clock;
		Shake.Kick(3f);
		GetTree().CreateTimer(0.25, processAlways: true).Timeout += () => MinigameSfx.Play(this, "unlock", 0.9f);
		GetTree().CreateTimer(0.6, processAlways: true).Timeout += () => BarSfx.Play(this, BarSfx.Kind.Ding, 0.7f, 0.9f);
		_shell.Say(Lock.Stars == 3 ? "Die Lerche ist ganz. Das Siegel gibt nach – sauber gelöst." : "Die Lerche ist ganz. Das Siegel gibt nach.", Holo.Accent);
		GetTree().CreateTimer(2.4, processAlways: true).Timeout += () => Finish(true);
	}

	private void Finish(bool success)
	{
		if (!IsOpen || _finishing)
		{
			return;
		}
		_finishing = true;
		IsOpen = false;
		GetTree().Paused = false;
		Action<bool> done = _done;
		QueueFree();
		done?.Invoke(success);
	}
}

/// <summary>Draws the copper lark seal: door plate, rings with the emblem pieces, gears between the rings.</summary>
public partial class SealBoard : Control
{
	public SealLockGame Game;

	private static readonly Vector2 Center = new Vector2(300f, 200f);

	/// <summary>Ring edges from the outside in; inside the last one is the fixed hub.</summary>
	private static readonly float[] Edges = { 162f, 127f, 93f, 61f, 28f };

	private static readonly Color Copper = new Color(0.62f, 0.37f, 0.2f);

	private static readonly Color CopperDark = new Color(0.3f, 0.17f, 0.09f);

	private static readonly Color Gold = new Color(1f, 0.8f, 0.42f);

	/// <summary>The lark emblem (own design, facing right), in units of the seal radius.</summary>
	private static readonly Vector2[] Lark =
	{
		new(0.92f, -0.12f), new(0.92f, -0.05f), new(0.72f, 0.03f), new(0.45f, 0.18f), new(0.25f, 0.28f),
		new(-0.22f, 0.86f), new(-0.10f, 0.22f), new(-0.30f, 0.22f), new(-0.93f, 0.32f), new(-0.68f, 0.02f),
		new(-0.95f, -0.38f), new(-0.35f, -0.10f), new(-0.15f, -0.18f), new(0.05f, -0.93f), new(0.40f, -0.22f),
		new(0.52f, -0.25f), new(0.70f, -0.33f),
	};

	private List<Vector2[]>[] _pieces;

	private double _lastDraw;

	private int _hover = -1;

	private SealLock L => Game.Lock;

	public override void _Ready()
	{
		BuildPieces();
	}

	/// <summary>Cuts the lark into the ring bands (each band split into wedges, so no piece has a hole).</summary>
	private void BuildPieces()
	{
		float scale = Edges[0] - 2f;
		Vector2[] lark = Array.ConvertAll(Lark, p => p * scale);
		int rings = Edges.Length - 1;
		_pieces = new List<Vector2[]>[rings];
		const int wedges = 40;
		for (int r = 0; r < rings; r++)
		{
			_pieces[r] = new List<Vector2[]>();
			float outer = Edges[r] - 3f, inner = Edges[r + 1] + 3f;
			for (int w = 0; w < wedges; w++)
			{
				float a0 = w * Mathf.Tau / wedges, a1 = (w + 1) * Mathf.Tau / wedges;
				Vector2[] quad =
				{
					new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * outer, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * outer,
					new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * inner, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * inner,
				};
				foreach (Vector2[] piece in Geometry2D.IntersectPolygons(lark, quad))
				{
					if (piece.Length >= 3)
					{
						_pieces[r].Add(piece);
					}
				}
			}
		}
	}

	private int RingAt(Vector2 position)
	{
		float d = position.DistanceTo(Center);
		for (int r = 0; r < Edges.Length - 1; r++)
		{
			if (d <= Edges[r] && d > Edges[r + 1])
			{
				return r;
			}
		}
		return -1;
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion)
		{
			_hover = RingAt(motion.Position);
			if (_hover >= 0)
			{
				Game.Selected = _hover;
			}
			MouseDefaultCursorShape = _hover >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
		}
		else if (@event is InputEventMouseButton { Pressed: true } click && RingAt(click.Position) is int ring && ring >= 0)
		{
			bool? clockwise = click.ButtonIndex switch
			{
				MouseButton.Left or MouseButton.WheelDown => true,
				MouseButton.Right or MouseButton.WheelUp => false,
				_ => null,
			};
			if (clockwise != null)
			{
				Game.Selected = ring;
				Game.Turn(ring, clockwise.Value);
				AcceptEvent();
			}
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationMouseExit)
		{
			_hover = -1;
		}
	}

	public override void _Draw()
	{
		if (_pieces == null)
		{
			return;
		}
		double now = Game.Clock;
		float dt = (float)Math.Clamp(now - _lastDraw, 0, 0.1);
		_lastDraw = now;
		Vector2 shake = Game.Shake.Next(dt);
		DrawSetTransform(shake);
		Font font = GetThemeFont("font", "Label");
		bool solved = Game.SolvedAt >= 0;
		float glow = solved ? Mathf.Clamp((float)(now - Game.SolvedAt) * 2f, 0f, 1f) : 0f;

		// Door plate with rivets and the recess for the seal.
		Rect2 plate = new Rect2(Center - new Vector2(250f, 190f), new Vector2(500f, 380f));
		DrawRect(plate, new Color(0.13f, 0.14f, 0.16f));
		DrawRect(plate, new Color(0.05f, 0.05f, 0.06f), false, 3f);
		for (int i = 0; i < 4; i++)
		{
			float x = i % 2 == 0 ? plate.Position.X + 16f : plate.End.X - 16f;
			float y = i < 2 ? plate.Position.Y + 16f : plate.End.Y - 16f;
			MinigameShell.DrawScrew(this, new Vector2(x, y), 5f, 0.6f + i);
		}
		DrawLine(plate.Position + new Vector2(30f, 40f), plate.Position + new Vector2(30f, plate.Size.Y - 40f), new Color(1f, 1f, 1f, 0.04f), 6f);
		Color engraving = new Color(0.6f, 0.55f, 0.45f, 0.7f);
		DrawString(font, new Vector2(plate.Position.X + 34f, plate.End.Y - 12f), "KUPFERLERCHE", HorizontalAlignment.Left, -1, 11, engraving);
		DrawString(font, new Vector2(plate.End.X - 134f, plate.End.Y - 12f), "FRACHTRAUM", HorizontalAlignment.Right, 100f, 11, engraving);
		DrawCircle(Center, Edges[0] + 12f, new Color(0.04f, 0.04f, 0.05f));
		if (glow > 0f)
		{
			DrawCircle(Center, Edges[0] + 24f + 6f * Mathf.Sin((float)now * 5f), new Color(Gold, 0.15f * glow));
		}

		// Rings from the outside in.
		for (int r = 0; r < L.Rings; r++)
		{
			DrawRing(r, now, glow, font);
		}
		// Gears between neighbouring rings (on the right, where they mesh).
		for (int r = 0; r + 1 < L.Rings; r++)
		{
			DrawGear(Center + new Vector2(Edges[r + 1], 0f), 9f, -Game.Visual[r] * 6f, r == Game.Selected);
		}
		// Fixed hub with a gem.
		DrawCircle(Center, Edges[^1], CopperDark);
		DrawCircle(Center, Edges[^1] - 3f, Copper);
		DrawCircle(Center, 12f, solved ? new Color(0.5f, 1f, 0.7f) : new Color(0.35f, 0.85f, 1f, 0.7f + 0.3f * Mathf.Sin((float)now * 2f)));
		DrawCircle(Center - new Vector2(4f, 4f), 4f, new Color(1f, 1f, 1f, 0.6f));

		// Hint arrow.
		if (now < Game.HintUntil && L.NextRing() is int hint && hint >= 0)
		{
			float mid = (Edges[hint] + Edges[hint + 1]) / 2f;
			bool clockwise = L.ShortestTurn(hint) > 0;
			float start = -Mathf.Pi * 0.75f, end = start + (clockwise ? 0.9f : -0.9f);
			float pulse = 0.6f + 0.4f * Mathf.Sin((float)now * 8f);
			DrawArc(Center, mid, start, end, 16, new Color(Holo.Strong, pulse), 4f);
			Vector2 tip = Center + new Vector2(Mathf.Cos(end), Mathf.Sin(end)) * mid;
			Vector2 tangent = new Vector2(-Mathf.Sin(end), Mathf.Cos(end)) * (clockwise ? 1f : -1f);
			DrawColoredPolygon(new[] { tip + tangent * 10f, tip + tangent.Orthogonal() * 7f, tip - tangent.Orthogonal() * 7f }, new Color(Holo.Strong, pulse));
		}

		if (solved)
		{
			DrawResult(now, font);
		}
		DrawSetTransform(Vector2.Zero);
	}

	private void DrawRing(int r, double now, float glow, Font font)
	{
		float outer = Edges[r], inner = Edges[r + 1];
		float mid = (outer + inner) / 2f, width = outer - inner;
		bool selected = r == Game.Selected && Game.SolvedAt < 0;
		bool aligned = L.IsAligned(r);
		float snap = Mathf.Clamp(1f - (float)(now - Game.AlignedAt[r]) * 2f, 0f, 1f);
		// Copper band with dark edges and a soft highlight.
		Color band = Copper.Darkened(r % 2 == 0 ? 0.05f : 0.18f);
		DrawArc(Center, mid, 0f, Mathf.Tau, 96, band, width);
		DrawArc(Center, outer - 1f, 0f, Mathf.Tau, 96, CopperDark, 2f);
		DrawArc(Center, inner + 1f, 0f, Mathf.Tau, 96, new Color(1f, 0.85f, 0.6f, 0.25f), 1.5f);
		DrawArc(Center, mid, Mathf.Pi * 1.1f, Mathf.Pi * 1.45f, 24, new Color(1f, 0.9f, 0.7f, 0.08f), width * 0.7f);

		float angle = Game.Visual[r];
		// Engraved notches turning with the ring; the notch at 0 marks "up".
		for (int n = 0; n < SealLock.Steps; n++)
		{
			float a = angle + n * Mathf.Tau / SealLock.Steps - Mathf.Pi / 2f;
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			bool zero = n == 0;
			DrawLine(Center + d * (outer - 3f), Center + d * (outer - (zero ? 11f : 6f)), zero ? Gold : CopperDark, zero ? 2.5f : 1.5f);
		}
		// The lark pieces of this ring, turned.
		Color piece = aligned ? Gold.Lerp(Colors.White, 0.35f * snap + 0.25f * glow) : new Color(0.86f, 0.62f, 0.32f);
		Color shadow = new Color(0.12f, 0.06f, 0.03f, 0.6f);
		Transform2D turn = new Transform2D(angle, Vector2.Zero);
		List<Vector2[]> drawn = new List<Vector2[]>(_pieces[r].Count);
		foreach (Vector2[] polygon in _pieces[r])
		{
			Vector2[] points = new Vector2[polygon.Length];
			for (int i = 0; i < polygon.Length; i++)
			{
				points[i] = Center + turn * polygon[i];
			}
			drawn.Add(points);
		}
		// All shadows first, then all pieces on top: no seams between the wedges.
		foreach (Vector2[] points in drawn)
		{
			DrawColoredPolygon(Array.ConvertAll(points, p => p + new Vector2(1.5f, 2f)), shadow);
		}
		foreach (Vector2[] points in drawn)
		{
			DrawColoredPolygon(points, piece);
		}
		if (selected)
		{
			DrawArc(Center, outer - 0.5f, 0f, Mathf.Tau, 96, new Color(Holo.Accent, 0.9f), 2f);
			DrawArc(Center, inner + 0.5f, 0f, Mathf.Tau, 96, new Color(Holo.Accent, 0.6f), 1.5f);
		}
		if (snap > 0f)
		{
			DrawArc(Center, mid, 0f, Mathf.Tau, 96, new Color(Gold, 0.35f * snap), width + 6f * snap);
		}
		// Fixed index mark at the top of the recess.
		if (r == 0)
		{
			Vector2 top = Center + new Vector2(0f, -outer - 6f);
			DrawColoredPolygon(new[] { top + new Vector2(0f, 8f), top + new Vector2(-7f, -4f), top + new Vector2(7f, -4f) }, Holo.Accent);
		}
	}

	private void DrawGear(Vector2 c, float radius, float angle, bool active)
	{
		const int teeth = 8;
		Vector2[] points = new Vector2[teeth * 2];
		for (int i = 0; i < points.Length; i++)
		{
			float a = angle + i * Mathf.Pi / teeth;
			points[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? radius : radius * 0.72f);
		}
		DrawColoredPolygon(points, active ? new Color(0.75f, 0.78f, 0.82f) : new Color(0.5f, 0.52f, 0.56f));
		DrawCircle(c, radius * 0.35f, new Color(0.15f, 0.15f, 0.17f));
	}

	private void DrawResult(double now, Font font)
	{
		float t = (float)(now - Game.SolvedAt);
		float fade = Mathf.Clamp((t - 0.7f) * 2.5f, 0f, 1f);
		if (fade <= 0f)
		{
			return;
		}
		Rect2 band = new Rect2(Center.X - 230f, Center.Y + Edges[0] - 40f, 460f, 70f);
		DrawRect(band, new Color(0.01f, 0.03f, 0.04f, 0.8f * fade));
		DrawString(font, new Vector2(band.Position.X, band.Position.Y + 26f), "SIEGEL GELÖST", HorizontalAlignment.Center, band.Size.X, 22, new Color(Gold, fade));
		MinigameShell.DrawStars(this, new Vector2(Center.X, band.Position.Y + 50f), L.Stars, Mathf.Clamp((t - 0.9f) * 1.6f, 0f, 1f), 11f);
	}
}
