using System;
using System.Linq;
using Godot;

/// <summary>
/// Mini-game "Schaltkreis" (frontend). The rules live in the backend (<see cref="CircuitPuzzle"/>): this window only
/// draws the board and forwards clicks and keys. Rotate conduit tiles so the current flows from the input on the left
/// to the generator on the right. Mouse: left click / wheel down = clockwise, right click / wheel up = back.
/// Keys: arrows or WASD move the cursor, E/Space turn clockwise, Q back, H = hint (costs time), Esc = cancel.
/// </summary>
public partial class CircuitGame : CanvasLayer
{
	/// <summary>Seconds a turn animation needs (snappy on purpose).</summary>
	private const float TurnSharpness = 30f;

	internal CircuitPuzzle Puzzle { get; private set; }

	/// <summary>Game time inside this window (for animations).</summary>
	internal double Clock { get; private set; }

	internal Vector2I Cursor { get; set; }

	/// <summary>The keyboard was used last: show the cursor even without the mouse over the board.</summary>
	internal bool KeyboardCursor { get; set; }

	/// <summary>Remaining visual turn of each tile in radians (animates towards 0).</summary>
	internal float[,] TurnOffset { get; private set; }

	/// <summary>When a tile lit up (current arrived), -1 = dark. Staggered along the current for the flow animation.</summary>
	internal double[,] LitAt { get; private set; }

	internal Cell? HintCell { get; private set; }

	internal double HintUntil { get; private set; }

	/// <summary>Clock time the board was solved, -1 while playing.</summary>
	internal double SolvedAt { get; private set; } = -1;

	internal Shake Shake { get; } = new Shake();

	public static bool IsOpen { get; private set; }

	private Action<bool> _done;

	private MinigameShell _shell;

	private CircuitBoard _board;

	private Label _moves;

	private bool _finishing;

	public static void Open(Action<bool> done)
	{
		if (Engine.GetMainLoop() is not SceneTree tree || IsOpen)
		{
			return;
		}
		tree.Root.AddChild(new CircuitGame { _done = done });
	}

	public override void _Ready()
	{
		IsOpen = true;
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
		GetTree().Paused = true;
		Puzzle = CircuitPuzzle.Generate(GamePlatform.Random);
		TurnOffset = new float[Puzzle.Cols, Puzzle.Rows];
		LitAt = new double[Puzzle.Cols, Puzzle.Rows];
		for (int x = 0; x < Puzzle.Cols; x++)
		{
			for (int y = 0; y < Puzzle.Rows; y++)
			{
				LitAt[x, y] = -1;
			}
		}
		Cursor = new Vector2I(0, Puzzle.StartRow);
		Build();
		RefreshLit();
		// Automated tests only (debug builds): STARCAFE_TEST_AUTOWIN=1 wins after 1.5 s.
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_AUTOWIN") == "1")
		{
			GetTree().CreateTimer(1.5, processAlways: true).Timeout += () => Finish(true, null);
		}
		// Demo (debug builds): STARCAFE_TEST_DEMO=1 solves the board tile by tile, as a player would.
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1")
		{
			DemoStep();
		}
	}

	private void DemoStep()
	{
		if (!IsInsideTree() || SolvedAt >= 0 || _finishing)
		{
			return;
		}
		if (Puzzle.NextWrongTile() is Cell cell)
		{
			KeyboardCursor = true;
			Turn(new Vector2I(cell.X, cell.Y), clockwise: true);
		}
		GetTree().CreateTimer(0.28, processAlways: true).Timeout += DemoStep;
	}

	private void Build()
	{
		_shell = MinigameShell.Build(this, "Generator  ·  Schaltkreis",
			"Führe den Strom vom Eingang links zum Generator rechts. Klick dreht ein Leitungsstück (rechts / Mausrad: zurück). "
			+ "Rote Stücke sind kaputt – Strom hinein gibt Funken.");
		_board = new CircuitBoard { Game = this };
		_board.CustomMinimumSize = _board.BoardSize;
		_board.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
		_shell.Body.AddChild(_board);
		_moves = Holo.Text_("", 13, Holo.TextDim);
		_moves.HorizontalAlignment = HorizontalAlignment.Center;
		_shell.Body.AddChild(_moves);
		_shell.AddButton($"Tipp (H)  −{CircuitPuzzle.HintCost:0} s", ShowHint);
		_shell.AddButton("Abbrechen (Esc)", () => Finish(false, null));
		_shell.Say("Tastatur: Pfeile/WASD wählen, E/Leertaste drehen, Q zurück", Holo.TextDim);
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		float dt = (float)delta;
		for (int x = 0; x < Puzzle.Cols; x++)
		{
			for (int y = 0; y < Puzzle.Rows; y++)
			{
				float offset = TurnOffset[x, y];
				if (offset != 0f)
				{
					offset *= Mathf.Exp(-TurnSharpness * dt);
					TurnOffset[x, y] = Mathf.Abs(offset) < 0.004f ? 0f : offset;
				}
			}
		}
		if (SolvedAt < 0 && !_finishing && Puzzle.Tick(delta))
		{
			PlayerCombat.Instance?.TakeDamage(CircuitPuzzle.TimeoutDamage, Vector2.Zero, "Kurzschluss");
			MinigameSfx.Play(this, "burst", 0.8f);
			Finish(false, "Zeit abgelaufen – der Generator spuckt Funken.");
			return;
		}
		_shell.ShowTime(Puzzle.TimeLeft, 15);
		_moves.Text = $"Züge {Puzzle.Moves}   ·   Ziel ≤ {Puzzle.Par}   ·   Funken {Puzzle.SparksHit}";
		_board.QueueRedraw();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			Finish(false, null);
			return;
		}
		if (@event is not InputEventKey { Pressed: true } key || SolvedAt >= 0)
		{
			return;
		}
		Vector2I move = key.PhysicalKeycode switch
		{
			Key.Left or Key.A => new Vector2I(-1, 0),
			Key.Right or Key.D => new Vector2I(1, 0),
			Key.Up or Key.W => new Vector2I(0, -1),
			Key.Down or Key.S => new Vector2I(0, 1),
			_ => Vector2I.Zero,
		};
		bool handled = true;
		if (move != Vector2I.Zero)
		{
			Cursor = new Vector2I(Mathf.Clamp(Cursor.X + move.X, 0, Puzzle.Cols - 1), Mathf.Clamp(Cursor.Y + move.Y, 0, Puzzle.Rows - 1));
			KeyboardCursor = true;
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.25f, 1.6f);
		}
		else if (!key.Echo && key.PhysicalKeycode is Key.E or Key.Space or Key.Enter)
		{
			KeyboardCursor = true;
			Turn(Cursor, clockwise: true);
		}
		else if (!key.Echo && key.PhysicalKeycode == Key.Q)
		{
			KeyboardCursor = true;
			Turn(Cursor, clockwise: false);
		}
		else if (!key.Echo && key.PhysicalKeycode == Key.H)
		{
			ShowHint();
		}
		else
		{
			handled = false;
		}
		if (handled)
		{
			GetViewport().SetInputAsHandled();
		}
	}

	/// <summary>Turns a tile (from the board or the keyboard) and plays the feedback.</summary>
	internal void Turn(Vector2I cell, bool clockwise)
	{
		if (SolvedAt >= 0 || _finishing)
		{
			return;
		}
		Cursor = cell;
		CircuitMove move = Puzzle.Rotate(cell.X, cell.Y, clockwise);
		if (!move.Rotated)
		{
			if (Puzzle.IsDamaged(cell.X, cell.Y))
			{
				BarSfx.Play(this, BarSfx.Kind.Buzz, 0.45f, 1.3f);
				Shake.Kick(2f);
				_shell.Say("Dieses Stück ist durchgebrannt – leite den Strom drum herum.", new Color(1f, 0.6f, 0.45f));
			}
			return;
		}
		// The mask is already turned; draw it from the old angle back to rest.
		TurnOffset[cell.X, cell.Y] += clockwise ? -Mathf.Pi / 2f : Mathf.Pi / 2f;
		MinigameSfx.Play(this, "rotate", 0.55f, clockwise ? 1.05f : 0.92f);
		RefreshLit();
		if (move.NewlyPowered > 0 && !move.Solved)
		{
			MinigameSfx.Play(this, "power", 0.18f, 1.5f + 0.05f * move.NewlyPowered);
		}
		if (move.NewSparks > 0)
		{
			MinigameSfx.Play(this, "spark", 0.75f, 1.15f);
			PlayerCombat.Instance?.TakeDamage(CircuitPuzzle.SparkDamage, Vector2.Zero, "Funkenschlag");
			Shake.Kick(7f);
			_shell.Say("Funken! Beschädigte Leitung – drum herum führen.", new Color(1f, 0.5f, 0.4f));
		}
		if (move.Solved)
		{
			OnSolved();
		}
	}

	private void ShowHint()
	{
		if (SolvedAt >= 0 || _finishing)
		{
			return;
		}
		Cell? hint = Puzzle.Hint();
		if (hint == null)
		{
			_shell.Say("Der Weg ist schon richtig – schau auf den Generator.", Holo.Accent);
			return;
		}
		HintCell = hint;
		HintUntil = Clock + 3.0;
		Cursor = new Vector2I(hint.Value.X, hint.Value.Y);
		KeyboardCursor = true;
		BarSfx.Play(this, BarSfx.Kind.Page, 0.5f, 1.2f);
		_shell.Say($"Tipp: das markierte Stück ist falsch gedreht (−{CircuitPuzzle.HintCost:0} s).", Holo.Strong);
	}

	/// <summary>Lights tiles the current reaches, one after another along the flow; dark tiles go out at once.</summary>
	private void RefreshLit()
	{
		int firstNew = int.MaxValue;
		for (int x = 0; x < Puzzle.Cols; x++)
		{
			for (int y = 0; y < Puzzle.Rows; y++)
			{
				if (Puzzle.IsPowered(x, y) && LitAt[x, y] < 0)
				{
					firstNew = Math.Min(firstNew, Puzzle.PowerDepth(x, y));
				}
			}
		}
		for (int x = 0; x < Puzzle.Cols; x++)
		{
			for (int y = 0; y < Puzzle.Rows; y++)
			{
				if (!Puzzle.IsPowered(x, y))
				{
					LitAt[x, y] = -1;
				}
				else if (LitAt[x, y] < 0)
				{
					LitAt[x, y] = Clock + (Puzzle.PowerDepth(x, y) - firstNew) * 0.05;
				}
			}
		}
	}

	private void OnSolved()
	{
		SolvedAt = Clock;
		MinigameSfx.Play(this, "power", 0.8f);
		GetTree().CreateTimer(0.35, processAlways: true).Timeout += () => BarSfx.Play(this, BarSfx.Kind.Ding, 0.8f);
		int stars = Puzzle.Stars;
		_shell.Say(stars == 3 ? "Strom fließt! Saubere Arbeit." : "Strom fließt! Der Generator läuft an.", Holo.Accent);
		GetTree().CreateTimer(2.0, processAlways: true).Timeout += () => Finish(true, null);
	}

	private void Finish(bool success, string message)
	{
		if (!IsOpen || _finishing)
		{
			return;
		}
		_finishing = true;
		IsOpen = false;
		GetTree().Paused = false;
		if (message != null)
		{
			InventoryHud.Toast(message, new Color(1f, 0.55f, 0.45f));
		}
		Action<bool> done = _done;
		QueueFree();
		done?.Invoke(success);
	}
}

/// <summary>Draws the circuit board: metal plates, conduits with flowing current, sparks, input plug and turbine.</summary>
public partial class CircuitBoard : Control
{
	public CircuitGame Game;

	public const float Tile = 86f;

	private const float Left = 92f, Right = 120f, Top = 14f, Bottom = 14f;

	private static readonly Color Casing = new Color(0.2f, 0.23f, 0.27f);

	private static readonly Color CasingEdge = new Color(0.07f, 0.09f, 0.11f);

	private static readonly Color Channel = new Color(0.27f, 0.31f, 0.35f);

	private static readonly Color Energy = new Color(0.72f, 1f, 1f);

	private static readonly Color EnergyGlow = new Color(0.3f, 0.9f, 1f);

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	private Vector2I? _hover;

	private float _turbineAngle;

	private float _turbineSpeed = 0.5f;

	private double _lastDraw;

	public Vector2 BoardSize => new Vector2(Left + Game.Puzzle.Cols * Tile + Right, Top + Game.Puzzle.Rows * Tile + Bottom);

	private CircuitPuzzle P => Game.Puzzle;

	private Vector2 TileOrigin(int x, int y) => new Vector2(Left + x * Tile, Top + y * Tile);

	private Vector2I? CellAt(Vector2 position)
	{
		int x = Mathf.FloorToInt((position.X - Left) / Tile);
		int y = Mathf.FloorToInt((position.Y - Top) / Tile);
		return P.Inside(x, y) ? new Vector2I(x, y) : null;
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion)
		{
			_hover = CellAt(motion.Position);
			if (_hover != null)
			{
				Game.KeyboardCursor = false;
				Game.Cursor = _hover.Value;
			}
			MouseDefaultCursorShape = _hover != null ? CursorShape.PointingHand : CursorShape.Arrow;
			return;
		}
		if (@event is InputEventMouseButton { Pressed: true } mouse && CellAt(mouse.Position) is Vector2I cell)
		{
			bool? clockwise = mouse.ButtonIndex switch
			{
				MouseButton.Left or MouseButton.WheelDown => true,
				MouseButton.Right or MouseButton.WheelUp => false,
				_ => null,
			};
			if (clockwise != null)
			{
				Game.Turn(cell, clockwise.Value);
				AcceptEvent();
			}
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationMouseExit)
		{
			_hover = null;
		}
	}

	public override void _Draw()
	{
		double now = Game.Clock;
		float delta = (float)Math.Clamp(now - _lastDraw, 0, 0.1);
		_lastDraw = now;
		Vector2 shake = Game.Shake.Next(delta);
		DrawSetTransform(shake);

		DrawBackplate();
		DrawInput(now);
		for (int x = 0; x < P.Cols; x++)
		{
			for (int y = 0; y < P.Rows; y++)
			{
				DrawTile(x, y, now, shake);
			}
		}
		DrawSelection(now);
		DrawGenerator(now, delta);
		if (Game.SolvedAt >= 0)
		{
			DrawResult(now);
		}
		DrawSetTransform(Vector2.Zero);
	}

	private void DrawBackplate()
	{
		Rect2 plate = new Rect2(Left - 10f, Top - 10f, P.Cols * Tile + 20f, P.Rows * Tile + 20f);
		DrawRect(plate, new Color(0.025f, 0.045f, 0.06f, 0.95f));
		DrawRect(plate, new Color(Holo.Line, 0.35f), false, 1.5f);
		foreach (Vector2 corner in new[] { plate.Position, new Vector2(plate.End.X, plate.Position.Y), new Vector2(plate.Position.X, plate.End.Y), plate.End })
		{
			MinigameShell.DrawScrew(this, corner + (plate.GetCenter() - corner).Normalized() * 6f, 3.4f, 0.7f);
		}
	}

	private void DrawTile(int x, int y, double now, Vector2 shake)
	{
		Rect2 r = new Rect2(TileOrigin(x, y) + new Vector2(3f, 3f), new Vector2(Tile - 6f, Tile - 6f));
		bool damaged = P.IsDamaged(x, y);
		// Plate with a light top edge and a dark bottom edge.
		DrawRect(r, damaged ? new Color(0.15f, 0.06f, 0.06f) : new Color(0.085f, 0.12f, 0.15f));
		DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, 2f)), new Color(1f, 1f, 1f, damaged ? 0.05f : 0.08f));
		DrawRect(new Rect2(r.Position.X, r.End.Y - 2f, r.Size.X, 2f), new Color(0f, 0f, 0f, 0.35f));
		DrawRect(r, damaged ? new Color(0.6f, 0.18f, 0.15f, 0.7f) : new Color(0.3f, 0.6f, 0.7f, 0.22f), false, 1f);
		float screwAngle = (x * 37 + y * 11) % 7 * 0.45f;
		foreach (Vector2 s in new[] { new Vector2(7f, 7f), new Vector2(r.Size.X - 7f, 7f), new Vector2(7f, r.Size.Y - 7f), new Vector2(r.Size.X - 7f, r.Size.Y - 7f) })
		{
			MinigameShell.DrawScrew(this, r.Position + s, 2.4f, screwAngle);
		}
		if (damaged)
		{
			DrawHazardEdge(r);
		}

		// Conduit, turned by the running animation.
		Vector2 center = r.GetCenter();
		float lit = LitAmount(x, y, now);
		DrawSetTransform(shake + center, Game.TurnOffset[x, y]);
		int mask = P.Mask(x, y);
		int entry = EntryDirection(x, y);
		foreach (int dir in CircuitPuzzle.Directions)
		{
			if ((mask & dir) != 0)
			{
				DrawArm(dir, damaged, lit, dir == entry, now, x, y);
			}
		}
		DrawCircle(Vector2.Zero, 12f, CasingEdge);
		DrawCircle(Vector2.Zero, 10f, Casing);
		DrawCircle(Vector2.Zero, 5.5f, lit > 0f ? Channel.Lerp(Energy, lit) : (damaged ? new Color(0.35f, 0.15f, 0.12f) : Channel));
		if (lit > 0f)
		{
			DrawCircle(Vector2.Zero, 13f, new Color(EnergyGlow, 0.18f * lit));
		}
		DrawSetTransform(shake);

		if (damaged)
		{
			DrawDamage(x, y, center, now);
		}
	}

	/// <summary>One arm of a conduit from the hub to the tile edge (local, unrotated coordinates).</summary>
	private void DrawArm(int dir, bool damaged, float lit, bool isEntry, double now, int x, int y)
	{
		Vector2 d = (Vector2)Step(dir);
		Vector2 end = d * (Tile / 2f);
		if (damaged)
		{
			// Burnt-through conduit: broken in the middle, charred.
			DrawLine(d * 8f, d * 18f, CasingEdge, 22f);
			DrawLine(d * 8f, d * 18f, new Color(0.28f, 0.16f, 0.14f), 18f);
			DrawLine(d * 28f, end, CasingEdge, 22f);
			DrawLine(d * 28f, end, new Color(0.28f, 0.16f, 0.14f), 18f);
			DrawLine(d * 28f, end, new Color(0.12f, 0.07f, 0.06f), 7f);
			return;
		}
		DrawLine(Vector2.Zero, end, CasingEdge, 22f);
		DrawLine(Vector2.Zero, end, Casing, 18f);
		DrawLine(d.Orthogonal() * 5f, end + d.Orthogonal() * 5f, new Color(1f, 1f, 1f, 0.07f), 2f);
		if (lit <= 0f)
		{
			DrawLine(Vector2.Zero, end, Channel, 8f);
			return;
		}
		DrawLine(Vector2.Zero, end, new Color(EnergyGlow, 0.25f * lit), 16f);
		DrawLine(Vector2.Zero, end, Channel.Lerp(Energy, lit), 7f);
		if (lit >= 1f)
		{
			// Energy pulses: into the hub on the side the current comes from, out of it on all others.
			for (int k = 0; k < 2; k++)
			{
				float t = Mathf.PosMod((float)now * 1.7f + k * 0.5f + (x + y) * 0.13f, 1f);
				Vector2 p = isEntry ? end * (1f - t) : end * t;
				DrawCircle(p, 2.8f, new Color(1f, 1f, 1f, 0.9f));
				DrawCircle(p, 5f, new Color(EnergyGlow, 0.3f));
			}
		}
	}

	private void DrawHazardEdge(Rect2 r)
	{
		const float stripe = 7f;
		Color yellow = new Color(0.95f, 0.75f, 0.2f, 0.75f);
		Color dark = new Color(0.08f, 0.06f, 0.04f, 0.75f);
		for (float t = 0f; t < r.Size.X; t += stripe)
		{
			Color c = (int)(t / stripe) % 2 == 0 ? yellow : dark;
			float w = Mathf.Min(stripe, r.Size.X - t);
			DrawRect(new Rect2(r.Position.X + t, r.Position.Y, w, 3f), c);
			DrawRect(new Rect2(r.Position.X + t, r.End.Y - 3f, w, 3f), c);
		}
	}

	/// <summary>Idle crackle on every damaged tile, big arcs when current runs into it.</summary>
	private void DrawDamage(int x, int y, Vector2 center, double now)
	{
		bool sparking = P.Sparking.Contains(new Cell(x, y));
		if (sparking)
		{
			float flicker = 0.6f + 0.4f * Mathf.Sin((float)now * 47f);
			DrawCircle(center, 26f * flicker, new Color(1f, 0.85f, 0.35f, 0.18f));
			for (int i = 0; i < 3; i++)
			{
				float angle = _rng.RandfRange(0f, Mathf.Tau);
				Vector2 target = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * _rng.RandfRange(18f, 38f);
				MinigameShell.DrawArcBolt(this, center, target, _rng, new Color(1f, 0.92f, 0.55f, 0.95f), 1.6f, 5, 5f);
			}
			DrawCircle(center, 5f, new Color(1f, 1f, 0.85f));
		}
		else if (_rng.Randf() < 0.06f)
		{
			Vector2 a = center + new Vector2(_rng.RandfRange(-10f, 10f), _rng.RandfRange(-10f, 10f));
			MinigameShell.DrawArcBolt(this, a, a + new Vector2(_rng.RandfRange(-14f, 14f), _rng.RandfRange(-14f, 14f)), _rng, new Color(1f, 0.7f, 0.35f, 0.8f), 1.2f, 3, 3f);
		}
	}

	private void DrawSelection(double now)
	{
		Vector2I? cell = Game.KeyboardCursor ? Game.Cursor : _hover;
		if (Game.HintCell is Cell hint && now < Game.HintUntil)
		{
			Rect2 h = new Rect2(TileOrigin(hint.X, hint.Y), new Vector2(Tile, Tile)).Grow(-1f);
			float pulse = 0.5f + 0.5f * Mathf.Sin((float)now * 9f);
			DrawRect(h.Grow(3f * pulse), new Color(Holo.Strong, 0.35f + 0.4f * pulse), false, 3f);
		}
		if (cell == null || Game.SolvedAt >= 0)
		{
			return;
		}
		Rect2 r = new Rect2(TileOrigin(cell.Value.X, cell.Value.Y), new Vector2(Tile, Tile)).Grow(-1f);
		bool damaged = P.IsDamaged(cell.Value.X, cell.Value.Y);
		Color color = damaged ? new Color(1f, 0.45f, 0.35f) : Holo.Accent;
		DrawRect(r.Grow(2f), new Color(color, 0.18f), false, 6f);
		DrawRect(r, color, false, 2f);
		if (!damaged)
		{
			// Small turn arrow in the corner.
			Vector2 c = r.Position + new Vector2(r.Size.X - 13f, 13f);
			DrawArc(c, 6f, -Mathf.Pi * 0.9f, Mathf.Pi * 0.4f, 12, color, 1.6f);
			Vector2 tip = c + new Vector2(Mathf.Cos(Mathf.Pi * 0.4f), Mathf.Sin(Mathf.Pi * 0.4f)) * 6f;
			DrawColoredPolygon(new[] { tip + new Vector2(-4f, -1f), tip + new Vector2(2f, -3f), tip + new Vector2(1f, 3f) }, color);
		}
	}

	private void DrawInput(double now)
	{
		float y = Top + P.StartRow * Tile + Tile / 2f;
		Rect2 box = new Rect2(10f, y - 24f, 46f, 48f);
		DrawRect(box.Grow(2f), CasingEdge);
		DrawRect(box, new Color(0.1f, 0.16f, 0.2f));
		DrawRect(box, new Color(Holo.Accent, 0.7f), false, 1.5f);
		Vector2 c = box.GetCenter();
		Vector2[] bolt = { c + new Vector2(3f, -15f), c + new Vector2(-8f, 2f), c + new Vector2(-1f, 2f), c + new Vector2(-4f, 15f), c + new Vector2(8f, -3f), c + new Vector2(1f, -3f) };
		float glow = 0.75f + 0.25f * Mathf.Sin((float)now * 4f);
		DrawColoredPolygon(bolt, new Color(Energy, glow));
		// Cable into the first tile.
		Vector2 from = new Vector2(box.End.X, y), to = new Vector2(Left + 3f, y);
		DrawLine(from, to, CasingEdge, 22f);
		DrawLine(from, to, Casing, 18f);
		DrawLine(from, to, new Color(EnergyGlow, 0.25f), 16f);
		DrawLine(from, to, Energy, 7f);
		for (int k = 0; k < 2; k++)
		{
			float t = Mathf.PosMod((float)now * 1.7f + k * 0.5f, 1f);
			DrawCircle(from.Lerp(to, t), 2.8f, Colors.White);
		}
	}

	private void DrawGenerator(double now, float delta)
	{
		float y = Top + P.EndRow * Tile + Tile / 2f;
		float right = Left + P.Cols * Tile;
		Vector2 c = new Vector2(right + 64f, y);
		bool running = Game.SolvedAt >= 0;
		// Cable from the last column into the generator.
		Vector2 from = new Vector2(right - 3f, y), to = new Vector2(c.X - 40f, y);
		DrawLine(from, to, CasingEdge, 22f);
		DrawLine(from, to, Casing, 18f);
		DrawLine(from, to, running ? Energy : Channel, 7f);

		_turbineSpeed = Mathf.MoveToward(_turbineSpeed, running ? 16f : 0.5f, delta * (running ? 14f : 4f));
		_turbineAngle += _turbineSpeed * delta;
		Color ring = running ? new Color(0.4f, 1f, 0.6f) : new Color(1f, 0.55f, 0.3f);
		if (running)
		{
			float bloom = Mathf.Clamp((float)(now - Game.SolvedAt) * 2f, 0f, 1f);
			DrawCircle(c, 52f + 6f * Mathf.Sin((float)now * 6f), new Color(0.4f, 1f, 0.6f, 0.12f * bloom));
		}
		DrawCircle(c, 42f, CasingEdge);
		DrawCircle(c, 39f, new Color(0.14f, 0.17f, 0.2f));
		DrawArc(c, 39f, 0f, Mathf.Tau, 48, new Color(ring, 0.85f), 3f);
		for (int i = 0; i < 6; i++)
		{
			float a = _turbineAngle + i * Mathf.Tau / 6f;
			Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			Vector2 side = dir.Orthogonal();
			Vector2[] blade = { c + dir * 8f + side * 3f, c + dir * 33f + side * 10f, c + dir * 34f - side * 2f, c + dir * 8f - side * 4f };
			DrawColoredPolygon(blade, running ? new Color(0.55f, 0.9f, 0.7f) : new Color(0.45f, 0.5f, 0.56f));
		}
		DrawCircle(c, 9f, CasingEdge);
		DrawCircle(c, 6.5f, running ? new Color(0.75f, 1f, 0.85f) : new Color(0.35f, 0.4f, 0.45f));
		Font font = GetThemeFont("font", "Label");
		DrawString(font, new Vector2(c.X - 40f, c.Y + 62f), running ? "LÄUFT" : "GEN", HorizontalAlignment.Center, 80f, 12, ring);
	}

	private void DrawResult(double now)
	{
		float t = (float)(now - Game.SolvedAt);
		float fade = Mathf.Clamp((t - 0.45f) * 3f, 0f, 1f);
		if (fade <= 0f)
		{
			return;
		}
		Rect2 area = new Rect2(Left - 10f, Top - 10f, P.Cols * Tile + 20f, P.Rows * Tile + 20f);
		DrawRect(area, new Color(0.01f, 0.03f, 0.04f, 0.72f * fade));
		Font font = GetThemeFont("font", "Label");
		Vector2 c = area.GetCenter();
		DrawString(font, new Vector2(area.Position.X, c.Y - 30f), "STROM FLIESST", HorizontalAlignment.Center, area.Size.X, 26, new Color(Energy, fade));
		MinigameShell.DrawStars(this, c + new Vector2(0f, 22f), P.Stars, Mathf.Clamp((t - 0.6f) * 1.6f, 0f, 1f), 18f);
		DrawString(font, new Vector2(area.Position.X, c.Y + 72f), $"{P.Moves} Züge  ·  Ziel ≤ {P.Par}", HorizontalAlignment.Center, area.Size.X, 13, new Color(Holo.TextDim, fade));
	}

	/// <summary>0 = dark, 1 = fully lit (fades in over 0.12 s from <see cref="CircuitGame.LitAt"/>).</summary>
	private float LitAmount(int x, int y, double now)
	{
		double at = Game.LitAt[x, y];
		return at < 0 || now < at ? 0f : Mathf.Clamp((float)(now - at) / 0.12f, 0f, 1f);
	}

	/// <summary>The side the current comes in from (W for the first tile), 0 if dark.</summary>
	private int EntryDirection(int x, int y)
	{
		int depth = P.PowerDepth(x, y);
		if (depth < 0)
		{
			return 0;
		}
		if (depth == 0)
		{
			return CircuitPuzzle.W;
		}
		foreach (int dir in CircuitPuzzle.Directions)
		{
			if ((P.Mask(x, y) & dir) == 0)
			{
				continue;
			}
			Cell n = CircuitPuzzle.Step(new Cell(x, y), dir);
			if (P.Inside(n.X, n.Y) && P.PowerDepth(n.X, n.Y) == depth - 1 && (P.Mask(n.X, n.Y) & CircuitPuzzle.Opposite(dir)) != 0)
			{
				return dir;
			}
		}
		return 0;
	}

	private static Vector2I Step(int dir) => dir switch
	{
		CircuitPuzzle.N => new Vector2I(0, -1),
		CircuitPuzzle.S => new Vector2I(0, 1),
		CircuitPuzzle.E => new Vector2I(1, 0),
		_ => new Vector2I(-1, 0),
	};
}
