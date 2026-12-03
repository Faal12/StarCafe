using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Mini-game "Andocken" (frontend): guiding the ships of a convoy to the airlocks of the Kupferlerche. The rules live in the
/// backend (<see cref="DockingApproach"/>): this window shows the docking camera of the airlock (the ship comes closer on its
/// own, through a corridor of guide gates) and the instruments – offset scope, roll gauge, range tape, the convoy – and passes
/// on the thrusters. Keys: WASD/arrows = manoeuvring thrusters, Q/E = roll, hold Space = the ship waits. Mouse: hold the left
/// button in the camera = push the ship towards the pointer, wheel = roll, hold the right button = wait. No timer.
/// </summary>
public partial class DockingGame : CanvasLayer
{
	internal DockingApproach Dock { get; private set; }

	internal double Clock { get; private set; }

	internal double DoneAt { get; private set; } = -1;

	internal double DockedAt { get; private set; } = -10;

	internal double BouncedAt { get; private set; } = -10;

	internal double NextShipAt { get; private set; } = -10;

	internal DockingProblem BounceReason { get; private set; }

	internal Shake Shake { get; } = new Shake();

	/// <summary>What the thrusters do right now (−1–1; Y up), for the gas puffs and the sound.</summary>
	internal Vector2 Thrust { get; private set; }

	internal double RollInput { get; private set; }

	internal bool Holding { get; private set; }

	/// <summary>Set by the camera while the left mouse button pushes the ship (−1–1, Y up).</summary>
	internal Vector2? MousePush { get; set; }

	internal bool MouseHold { get; set; }

	internal double WheelRoll { get; set; }

	/// <summary>Gas puffs of the manoeuvring thrusters (metres relative to the ship, screen axes).</summary>
	internal readonly List<(Vector2 Pos, Vector2 Vel, double At)> Puffs = new();

	public static bool IsOpen { get; private set; }

	private Action<int> _done;

	private IReadOnlyList<DockingShip> _ships;

	private MinigameShell _shell;

	private DockPanel _panel;

	private AudioStreamPlayer _engine;

	private AudioStreamPlayer _thruster;

	private float _thrusterLevel;

	private double _puffIn;

	private bool _finishing;

	private bool _wasAligned;

	private static bool Demo => OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1";

	/// <summary>Opens the window. <paramref name="done"/> gets the stars (1–3), or 0 when cancelled.</summary>
	public static void Open(IReadOnlyList<DockingShip> ships, Action<int> done)
	{
		if (Engine.GetMainLoop() is not SceneTree tree || IsOpen)
		{
			return;
		}
		tree.Root.AddChild(new DockingGame { _ships = ships, _done = done });
	}

	public override void _Ready()
	{
		IsOpen = true;
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
		GetTree().Paused = true;
		Dock = new DockingApproach(GamePlatform.Random, _ships);
		_shell = MinigameShell.Build(this, "Andockleitstand  ·  Schleuse",
			"Das Schiff kommt von selbst näher. Schieb es mit den Düsen mittig vor die Schleuse und dreh es gerade, "
			+ "bis das Zielkreuz im grünen Ring sitzt. Leertaste = das Schiff wartet. Kein Zeitdruck.");
		_panel = new DockPanel { Game = this, CustomMinimumSize = new Vector2(660f, 400f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		_shell.Body.AddChild(_panel);
		_shell.AddButton("Abbrechen (Esc)", () => Finish(0));
		_engine = MinigameSfx.Loop(this, "engine_loop", 0.2f);
		_thruster = MinigameSfx.Loop(this, "thruster_loop", 0f);
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_AUTOWIN") == "1")
		{
			GetTree().CreateTimer(1.5, processAlways: true).Timeout += () => Finish(3);
		}
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		if (DoneAt < 0 && !_finishing)
		{
			ReadInput();
			DockingEvent events = Dock.Update(delta, Thrust.X, Thrust.Y, RollInput, Holding);
			React(events);
			SpawnPuffs(delta);
		}
		else
		{
			Thrust = Vector2.Zero;
			RollInput = 0;
		}
		Puffs.RemoveAll(p => Clock - p.At > 0.7);
		PlayLoops(delta);
		ShowStatus();
		_shell.Timer.Text = Dock.Done ? "angedockt" : Dock.Latching ? "0.0 m" : $"{Dock.Range:0.0} m";
		_shell.Timer.AddThemeColorOverride("font_color", Dock.Problem == DockingProblem.None ? new Color(0.45f, 1f, 0.62f) : Holo.Accent);
		_panel.Redraw();
	}

	private void ReadInput()
	{
		double x = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1 : 0) - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1 : 0);
		double y = (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up) ? 1 : 0) - (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down) ? 1 : 0);
		double roll = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
		if (MousePush is Vector2 push)
		{
			x += push.X;
			y += push.Y;
		}
		if (Math.Abs(WheelRoll) > 0.01)
		{
			roll += Math.Sign(WheelRoll);
			WheelRoll -= Math.Sign(WheelRoll) * Math.Min(Math.Abs(WheelRoll), GetProcessDeltaTime());
		}
		bool hold = Input.IsKeyPressed(Key.Space) || MouseHold;
		if (Demo)
		{
			x = Math.Clamp(-(1.2 * Dock.OffsetX + 2.2 * Dock.VelocityX), -1, 1);
			y = Math.Clamp(-(1.2 * Dock.OffsetY + 2.2 * Dock.VelocityY), -1, 1);
			roll = Math.Clamp(-(0.12 * Dock.Roll + 0.3 * Dock.RollRate), -1, 1);
			hold = Dock.Range < 6 && Dock.Problem != DockingProblem.None;
		}
		Thrust = new Vector2((float)Math.Clamp(x, -1, 1), (float)Math.Clamp(y, -1, 1));
		RollInput = Math.Clamp(roll, -1, 1);
		Holding = hold;
	}

	private void React(DockingEvent events)
	{
		if (events.HasFlag(DockingEvent.Bounced))
		{
			BouncedAt = Clock;
			BounceReason = LastProblem;
			Shake.Kick(7f);
			MinigameSfx.Play(this, "bump", 0.8f, 1.1f);
			MinigameSfx.Play(this, "clamp", 0.35f, 0.7f);
		}
		if (events.HasFlag(DockingEvent.Docked))
		{
			DockedAt = Clock;
			Shake.Kick(2.5f);
			MinigameSfx.Play(this, "clamp", 0.8f, 1f);
			GetTree().CreateTimer(0.35, processAlways: true).Timeout += () => MinigameSfx.Play(this, "clamp", 0.6f, 1.15f);
			GetTree().CreateTimer(0.8, processAlways: true).Timeout += () => MinigameSfx.Play(this, "docked", 0.55f, 0.9f);
			GetTree().CreateTimer(1.2, processAlways: true).Timeout += () => BarSfx.Play(this, BarSfx.Kind.Ding, 0.6f, 1.05f);
		}
		if (events.HasFlag(DockingEvent.NextShip))
		{
			NextShipAt = Clock;
		}
		if (events.HasFlag(DockingEvent.AllDocked))
		{
			DoneAt = Clock;
			GetTree().CreateTimer(3.2, processAlways: true).Timeout += () => Finish(Dock.Stars);
		}
		LastProblem = Dock.Problem;
	}

	/// <summary>The problem just before contact (the backend already moved the ship back when it reports the bounce).</summary>
	private DockingProblem LastProblem { get; set; }

	/// <summary>Gas puffs from the side opposite to the push.</summary>
	private void SpawnPuffs(double delta)
	{
		_puffIn -= delta;
		if (_puffIn > 0 || Dock.Latching)
		{
			return;
		}
		_puffIn = 0.045;
		float extent = DockPanel.ShipExtent(Dock.Ship.Look);
		if (Mathf.Abs(Thrust.X) > 0.1f)
		{
			float side = -Mathf.Sign(Thrust.X);
			Puffs.Add((new Vector2(side * extent * 0.8f, (float)GD.RandRange(-0.5, 0.5)), new Vector2(side * 4f, (float)GD.RandRange(-0.6, 0.6)), Clock));
		}
		if (Mathf.Abs(Thrust.Y) > 0.1f)
		{
			float side = Mathf.Sign(Thrust.Y); // pushing up: gas leaves downwards (screen +Y)
			Puffs.Add((new Vector2((float)GD.RandRange(-0.6, 0.6), side * extent * 0.55f), new Vector2((float)GD.RandRange(-0.6, 0.6), side * 4f), Clock));
		}
		if (Math.Abs(RollInput) > 0.1)
		{
			float s = (float)Math.Sign(RollInput);
			Puffs.Add((new Vector2(extent * 0.7f, 0f), new Vector2(0f, s * 3f), Clock));
			Puffs.Add((new Vector2(-extent * 0.7f, 0f), new Vector2(0f, -s * 3f), Clock));
		}
	}

	private void PlayLoops(double delta)
	{
		bool active = DoneAt < 0 && !Dock.Latching;
		float closing = (float)Math.Clamp(Dock.ClosingSpeed / 5.0, 0, 1);
		MinigameSfx.SetVolume(_engine, active ? 0.08f + 0.3f * closing : 0.03f);
		if (_engine != null)
		{
			_engine.PitchScale = 0.75f + 0.35f * closing;
		}
		float want = active ? Mathf.Clamp(Thrust.Length() + (float)Math.Abs(RollInput) * 0.6f, 0f, 1f) * 0.55f : 0f;
		_thrusterLevel = Mathf.MoveToward(_thrusterLevel, want, (float)delta * 4f);
		MinigameSfx.SetVolume(_thruster, _thrusterLevel);
	}

	private void ShowStatus()
	{
		Color green = new Color(0.45f, 1f, 0.62f);
		if (DoneAt >= 0)
		{
			_shell.Say(Dock.Ships.Count > 1 ? "Der ganze Konvoi liegt fest. Willkommen an Bord!" : "Angedockt. Sauber.", green);
			return;
		}
		if (Dock.Latching)
		{
			_shell.Say($"Klammern greifen … {Dock.Ship.Name} liegt fest.", green);
			return;
		}
		if (Clock - NextShipAt < 2.0)
		{
			_shell.Say($"Nächstes Schiff: {Dock.Ship.Name}. {ShipNote(Dock.Ship.Look)}", Holo.Strong);
			return;
		}
		if (Clock - BouncedAt < 2.6)
		{
			string why = BounceReason switch
			{
				DockingProblem.Roll => "schief gedreht",
				DockingProblem.Sliding => "zu viel Seitendrift",
				_ => "nicht mittig",
			};
			_shell.Say($"Abgeprallt – {why}. Nichts passiert, das Schiff setzt zurück und versucht es noch einmal.", new Color(1f, 0.6f, 0.4f));
			return;
		}
		bool aligned = Dock.Problem == DockingProblem.None;
		if (aligned && !_wasAligned)
		{
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.45f, 1.6f);
		}
		_wasAligned = aligned;
		string wait = Dock.Range < 8 && !Holding ? "  ·  Leertaste = warten" : "";
		switch (Dock.Problem)
		{
			case DockingProblem.Offset:
				_shell.Say("Versatz: mit WASD (oder Maus halten) das Zielkreuz in den grünen Ring schieben." + wait, Holo.Accent);
				break;
			case DockingProblem.Roll:
				_shell.Say("Gedreht: mit Q/E (oder Mausrad) rollen, bis die Positionslichter waagerecht sind." + wait, Holo.Accent);
				break;
			case DockingProblem.Sliding:
				_shell.Say("Das Schiff rutscht seitlich – kurz gegensteuern, dann loslassen." + wait, Holo.Accent);
				break;
			default:
				_shell.Say(Holding ? "Ausgerichtet. Leertaste loslassen, dann kommt es herein." : "Ausgerichtet. Einfach kommen lassen.", green);
				break;
		}
	}

	internal static string ShipNote(string look) => look switch
	{
		"freighter" => "Schwer beladen – reagiert träge, früh gegensteuern.",
		"elder" => "Alt und eigenwillig – es rollt gern von selbst.",
		_ => "Klein und flink.",
	};

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			Finish(0);
		}
	}

	private void Finish(int stars)
	{
		if (!IsOpen || _finishing)
		{
			return;
		}
		_finishing = true;
		IsOpen = false;
		GetTree().Paused = false;
		Action<int> done = _done;
		QueueFree();
		done?.Invoke(stars);
	}
}

/// <summary>The docking console: the camera of the airlock on the left, the instruments on the right.</summary>
public partial class DockPanel : Control
{
	public DockingGame Game;

	private DockCamera _camera;

	internal static readonly Color Green = new Color(0.45f, 1f, 0.62f);

	internal static readonly Color Amber = new Color(1f, 0.72f, 0.28f);

	private static readonly Color Ink = new Color(0.04f, 0.06f, 0.07f);

	private static readonly Vector2 OffsetScope = new Vector2(548f, 68f);

	private const float OffsetRadius = 52f;

	private static readonly Vector2 RollGauge = new Vector2(548f, 196f);

	private const float RollRadius = 44f;

	private static readonly Rect2 RangeTape = new Rect2(452f, 266f, 192f, 46f);

	private static readonly Rect2 ConvoyBox = new Rect2(452f, 320f, 192f, 68f);

	/// <summary>Half the width of a ship (m), for the puffs and the drawing.</summary>
	internal static float ShipExtent(string look) => look switch
	{
		"freighter" => 5.4f,
		"elder" => 8.6f,
		_ => 4.2f,
	};

	public override void _Ready()
	{
		_camera = new DockCamera { Game = Game, Position = new Vector2(12f, 12f), Size = new Vector2(424f, 376f), ClipContents = true };
		AddChild(_camera);
	}

	public void Redraw()
	{
		QueueRedraw();
		_camera?.QueueRedraw();
	}

	public override void _Draw()
	{
		Font font = GetThemeFont("font", "Label");
		DockingApproach d = Game.Dock;
		// Console body.
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.14f, 0.16f, 0.17f));
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.04f, 0.05f, 0.05f), false, 3f);
		DrawRect(new Rect2(4f, 4f, Size.X - 8f, 3f), new Color(1f, 1f, 1f, 0.05f));
		// Copper frame around the camera.
		Rect2 cam = new Rect2(6f, 6f, 436f, 388f);
		DrawRect(cam, new Color(0.42f, 0.25f, 0.15f));
		DrawRect(cam.Grow(-2f), new Color(0.62f, 0.38f, 0.22f), false, 2f);
		foreach (Vector2 s in new[] { cam.Position + new Vector2(3f, 3f), new Vector2(cam.End.X - 3f, cam.Position.Y + 3f), new Vector2(cam.Position.X + 3f, cam.End.Y - 3f), cam.End - new Vector2(3f, 3f) })
		{
			MinigameShell.DrawScrew(this, s, 3f, 0.6f);
		}
		DrawOffsetScope(d, font);
		DrawRollGauge(d, font);
		DrawRangeTape(d, font);
		DrawConvoy(d, font);
	}

	/// <summary>Offset of the collar seen from the port (square-root scale, so the last metre is large), with the drift arrow.</summary>
	private void DrawOffsetScope(DockingApproach d, Font font)
	{
		Vector2 c = OffsetScope;
		DrawCircle(c, OffsetRadius + 6f, new Color(0.08f, 0.09f, 0.09f));
		DrawCircle(c, OffsetRadius, Ink);
		Color grid = new Color(Green, 0.14f);
		foreach (float m in new[] { 1f, 2.5f, 5f })
		{
			DrawArc(c, Scale(m), 0f, Mathf.Tau, 48, grid, 1f);
		}
		DrawLine(c - new Vector2(OffsetRadius, 0f), c + new Vector2(OffsetRadius, 0f), grid, 1f);
		DrawLine(c - new Vector2(0f, OffsetRadius), c + new Vector2(0f, OffsetRadius), grid, 1f);
		bool inside = d.Offset <= DockingApproach.Tolerance;
		DrawCircle(c, Scale((float)DockingApproach.Tolerance), new Color(Green, inside ? 0.22f : 0.1f));
		DrawArc(c, Scale((float)DockingApproach.Tolerance), 0f, Mathf.Tau, 32, new Color(Green, 0.8f), 1.5f);
		Vector2 off = new Vector2((float)d.OffsetX, -(float)d.OffsetY);
		float dist = off.Length();
		Vector2 dot = c + (dist > 0.001f ? off / dist * Scale(dist) : Vector2.Zero);
		Vector2 vel = new Vector2((float)d.VelocityX, -(float)d.VelocityY) * 28f;
		if (vel.Length() > 2f)
		{
			Color arrow = d.SlideSpeed > DockingApproach.SlideTolerance ? new Color(1f, 0.5f, 0.35f) : new Color(Amber, 0.8f);
			DrawLine(dot, dot + vel, arrow, 2f);
			Vector2 dir = vel.Normalized();
			DrawLine(dot + vel, dot + vel - dir.Rotated(0.5f) * 6f, arrow, 2f);
			DrawLine(dot + vel, dot + vel - dir.Rotated(-0.5f) * 6f, arrow, 2f);
		}
		DrawCircle(dot, 5f, inside ? Green : Amber);
		DrawCircle(dot, 2f, Ink);
		DrawArc(c, OffsetRadius + 3f, 0f, Mathf.Tau, 64, new Color(0.3f, 0.32f, 0.32f), 3f);
		DrawString(font, new Vector2(c.X - 70f, c.Y + OffsetRadius + 20f), $"VERSATZ {d.Offset:0.0} m", HorizontalAlignment.Center, 140f, 11, inside ? Green : Amber);
	}

	private static float Scale(float metres) => OffsetRadius * Mathf.Sqrt(Mathf.Min(metres, 6f) / 6f);

	/// <summary>Roll gauge: an arc with the green band, the needle and a small ship silhouette.</summary>
	private void DrawRollGauge(DockingApproach d, Font font)
	{
		Vector2 c = RollGauge;
		float r = RollRadius;
		DrawCircle(c, r + 6f, new Color(0.08f, 0.09f, 0.09f));
		DrawCircle(c, r, Ink);
		float tol = Mathf.DegToRad((float)DockingApproach.RollTolerance);
		DrawArc(c, r - 6f, -Mathf.Pi / 2f - tol, -Mathf.Pi / 2f + tol, 12, new Color(Green, 0.85f), 6f);
		for (int i = -6; i <= 6; i++)
		{
			float a = -Mathf.Pi / 2f + i * Mathf.Pi / 12f;
			Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawLine(c + dir * (r - (i % 3 == 0 ? 12f : 8f)), c + dir * (r - 2f), new Color(Green, 0.4f), 1f);
		}
		bool level = Math.Abs(d.Roll) <= DockingApproach.RollTolerance;
		float roll = Mathf.DegToRad((float)d.Roll);
		// A ship seen from the front: the wings show the roll.
		Vector2 right = new Vector2(Mathf.Cos(roll), Mathf.Sin(roll));
		Vector2 up = new Vector2(Mathf.Sin(roll), -Mathf.Cos(roll));
		Color ship = level ? Green : Amber;
		DrawLine(c - right * 26f, c + right * 26f, ship, 3f);
		DrawCircle(c, 8f, ship);
		DrawCircle(c, 4.5f, Ink);
		DrawLine(c, c + up * 14f, ship, 2f);
		DrawCircle(c - right * 26f, 3f, new Color(1f, 0.3f, 0.25f));
		DrawCircle(c + right * 26f, 3f, new Color(0.35f, 1f, 0.45f));
		DrawLine(c + up * (r - 2f), c + up * (r - 16f), new Color(1f, 0.35f, 0.25f), 2.5f);
		DrawArc(c, r + 3f, 0f, Mathf.Tau, 64, new Color(0.3f, 0.32f, 0.32f), 3f);
		DrawString(font, new Vector2(c.X - 70f, c.Y + r + 20f), $"ROLLE {d.Roll:+0;-0;0}°", HorizontalAlignment.Center, 140f, 11, level ? Green : Amber);
	}

	/// <summary>Range tape: the distance, the approach speed and the WARTEN lamp.</summary>
	private void DrawRangeTape(DockingApproach d, Font font)
	{
		Rect2 box = RangeTape;
		DrawRect(box, Ink);
		DrawRect(box, new Color(0.3f, 0.32f, 0.32f), false, 2f);
		Rect2 bar = new Rect2(box.Position.X + 8f, box.Position.Y + 28f, box.Size.X - 16f, 10f);
		DrawRect(bar, new Color(Amber, 0.12f));
		float max = 45f;
		float x = bar.Position.X + bar.Size.X * Mathf.Clamp((float)d.Range / max, 0f, 1f);
		DrawRect(new Rect2(bar.Position, new Vector2(x - bar.Position.X, bar.Size.Y)), new Color(Amber, 0.55f));
		// Chevrons running towards the port while the ship comes closer.
		if (!d.Latching && d.ClosingSpeed > 0.2)
		{
			float phase = Mathf.PosMod((float)Game.Clock * (float)d.ClosingSpeed * 6f, 14f);
			for (float cx = x - phase; cx > bar.Position.X + 4f; cx -= 14f)
			{
				DrawLine(new Vector2(cx, bar.Position.Y + 1f), new Vector2(cx - 4f, bar.GetCenter().Y), new Color(Ink, 0.8f), 1.5f);
				DrawLine(new Vector2(cx - 4f, bar.GetCenter().Y), new Vector2(cx, bar.End.Y - 1f), new Color(Ink, 0.8f), 1.5f);
			}
		}
		DrawRect(new Rect2(bar.Position.X - 2f, bar.Position.Y - 3f, 3f, bar.Size.Y + 6f), Green);
		DrawString(font, new Vector2(box.Position.X + 8f, box.Position.Y + 18f), $"ABSTAND {(d.Latching || d.Done ? 0 : d.Range):0.0} m", HorizontalAlignment.Left, -1, 11, Amber);
		DrawString(font, new Vector2(box.Position.X + 8f, box.Position.Y + 18f), $"{d.ClosingSpeed:0.0} m/s", HorizontalAlignment.Right, box.Size.X - 46f, 10, new Color(Amber, 0.7f));
		bool waiting = Game.Holding && !d.Latching && Game.DoneAt < 0;
		Vector2 lamp = new Vector2(box.End.X - 16f, box.Position.Y + 13f);
		DrawCircle(lamp, 7f, new Color(0.1f, 0.1f, 0.1f));
		DrawCircle(lamp, 5f, waiting ? new Color(1f, 0.78f, 0.3f) : new Color(0.3f, 0.22f, 0.1f));
		if (waiting)
		{
			DrawCircle(lamp, 9f, new Color(1f, 0.78f, 0.3f, 0.2f));
		}
	}

	/// <summary>The convoy: one line per ship – docked, approaching, waiting.</summary>
	private void DrawConvoy(DockingApproach d, Font font)
	{
		Rect2 box = ConvoyBox;
		DrawRect(box, Ink);
		DrawRect(box, new Color(0.3f, 0.32f, 0.32f), false, 2f);
		int count = d.Ships.Count;
		float line = Mathf.Min(20f, (box.Size.Y - 8f) / count);
		for (int i = 0; i < count; i++)
		{
			DockingShip ship = d.Ships[i];
			bool docked = i < d.ShipIndex || (i == d.ShipIndex && (d.Latching || d.Done));
			bool now = i == d.ShipIndex && !docked;
			Vector2 p = new Vector2(box.Position.X + 10f, box.Position.Y + 6f + line * i + line * 0.5f);
			Color c = docked ? Green : now ? Amber : new Color(0.6f, 0.62f, 0.6f, 0.6f);
			if (docked)
			{
				DrawLine(p + new Vector2(-3f, 0f), p + new Vector2(0f, 4f), c, 2f);
				DrawLine(p + new Vector2(0f, 4f), p + new Vector2(6f, -5f), c, 2f);
			}
			else if (now)
			{
				DrawColoredPolygon(new[] { p + new Vector2(-3f, -5f), p + new Vector2(5f, 0f), p + new Vector2(-3f, 5f) }, c);
			}
			else
			{
				DrawCircle(p, 3f, c);
			}
			string state = docked ? "angedockt" : now ? "im Anflug" : "wartet";
			DrawString(font, p + new Vector2(14f, 4f), ship.Name.ToUpperInvariant(), HorizontalAlignment.Left, -1, 10, c);
			DrawString(font, p + new Vector2(14f, 4f), state, HorizontalAlignment.Right, box.Size.X - 32f, 9, new Color(c, 0.75f));
		}
	}
}

/// <summary>The docking camera: space, the guide gates, the approaching ship, the reticle of the port.</summary>
public partial class DockCamera : Control
{
	public DockingGame Game;

	private readonly List<(Vector2 Pos, float Size, float Twinkle)> _stars = new();

	/// <summary>Pixels per metre at range 0 (the collar fills the reticle at contact).</summary>
	private const float Focal = 300f;

	private const float Near = 6f;

	private static float ScaleAt(double range) => Focal / ((float)Math.Max(range, 0) + Near);

	public override void _Ready()
	{
		RandomNumberGenerator rng = new RandomNumberGenerator { Seed = 41 };
		for (int i = 0; i < 140; i++)
		{
			_stars.Add((new Vector2(rng.RandfRange(0f, 424f), rng.RandfRange(0f, 376f)), rng.RandfRange(0.4f, 1.6f), rng.RandfRange(0f, 6f)));
		}
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (Game.DoneAt >= 0)
		{
			return;
		}
		if (@event is InputEventMouseButton button)
		{
			if (button.ButtonIndex == MouseButton.Left)
			{
				Game.MousePush = button.Pressed ? Push(button.Position) : null;
			}
			else if (button.ButtonIndex == MouseButton.Right)
			{
				Game.MouseHold = button.Pressed;
			}
			else if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && button.Pressed)
			{
				Game.WheelRoll += button.ButtonIndex == MouseButton.WheelDown ? 0.12 : -0.12;
			}
			AcceptEvent();
		}
		else if (@event is InputEventMouseMotion motion && Game.MousePush != null)
		{
			Game.MousePush = Push(motion.Position);
			AcceptEvent();
		}
	}

	/// <summary>Thrust towards the pointer, relative to where the ship is on screen (Y up).</summary>
	private Vector2 Push(Vector2 pointer)
	{
		Vector2 d = (pointer - ShipScreen()) / 70f;
		if (d.Length() > 1f)
		{
			d = d.Normalized();
		}
		return new Vector2(d.X, -d.Y);
	}

	private Vector2 Center => Size / 2f + new Vector2(0f, -6f);

	private Vector2 ShipScreen()
	{
		DockingApproach d = Game.Dock;
		float s = ScaleAt(d.Latching || d.Done ? 0 : d.Range);
		return Center + new Vector2((float)d.OffsetX, -(float)d.OffsetY) * s;
	}

	public override void _Draw()
	{
		Font font = GetThemeFont("font", "Label");
		DockingApproach d = Game.Dock;
		float now = (float)Game.Clock;
		Vector2 shake = Game.Shake.Next((float)GetProcessDeltaTime());
		DrawSetTransform(shake);
		DrawSpace(now);
		bool contact = d.Latching || d.Done;
		double range = contact ? 0 : d.Range;
		// Guide gates behind the ship, the ship, then the gates in front of it.
		float[] gates = { 4f, 9f, 15f, 22f, 30f, 40f };
		foreach (float g in gates)
		{
			if (g > range)
			{
				DrawGate(g, now, behind: true);
			}
		}
		DrawPuffs(range);
		DrawShip(d, range, now);
		foreach (float g in gates)
		{
			if (g <= range)
			{
				DrawGate(g, now, behind: false);
			}
		}
		DrawReticle(d, now);
		DrawSetTransform(Vector2.Zero);
		DrawOverlay(d, font, now);
	}

	private void DrawSpace(float now)
	{
		Vector2[] rect = { Vector2.Zero, new Vector2(Size.X, 0f), Size, new Vector2(0f, Size.Y) };
		Color top = new Color(0.02f, 0.03f, 0.07f), bottom = new Color(0.07f, 0.05f, 0.1f);
		DrawPolygon(rect, new[] { top, top, bottom, bottom });
		// A faint band of the galaxy.
		Vector2[] band = { new Vector2(0f, 250f), new Vector2(Size.X, 60f), new Vector2(Size.X, 140f), new Vector2(0f, 330f) };
		Color clear = new Color(0.35f, 0.3f, 0.5f, 0f), glow = new Color(0.4f, 0.32f, 0.55f, 0.1f);
		DrawPolygon(band, new[] { clear, clear, glow, glow });
		foreach ((Vector2 pos, float size, float twinkle) in _stars)
		{
			float a = 0.45f + 0.35f * Mathf.Sin(now * 1.3f + twinkle);
			DrawCircle(pos, size, new Color(0.85f, 0.88f, 1f, a));
		}
		// One of the Tresk worlds at the bottom, with a lit rim.
		Vector2 planet = new Vector2(Size.X + 60f, Size.Y + 120f);
		DrawCircle(planet, 230f, new Color(0.13f, 0.09f, 0.15f));
		DrawArc(planet, 228f, Mathf.Pi * 1.02f, Mathf.Pi * 1.5f, 48, new Color(0.95f, 0.6f, 0.35f, 0.5f), 3f);
		DrawArc(planet, 222f, Mathf.Pi * 1.02f, Mathf.Pi * 1.5f, 48, new Color(0.95f, 0.6f, 0.35f, 0.15f), 8f);
	}

	/// <summary>A square guide gate of the approach corridor at <paramref name="range"/> metres, with blinking corner lights.</summary>
	private void DrawGate(float range, float now, bool behind)
	{
		float s = ScaleAt(range);
		float half = 2.6f * s;
		float alpha = behind ? 0.35f : 0.75f;
		Color frame = new Color(DockPanel.Green, alpha * 0.5f);
		Vector2 c = Center;
		float corner = Mathf.Max(4f, half * 0.28f);
		foreach (Vector2 dir in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
		{
			Vector2 p = c + dir * half;
			DrawLine(p, p - new Vector2(dir.X * corner, 0f), frame, behind ? 1f : 2f);
			DrawLine(p, p - new Vector2(0f, dir.Y * corner), frame, behind ? 1f : 2f);
			// The lights run towards the port.
			float pulse = Mathf.PosMod(now * 1.2f - range * 0.05f, 1f);
			DrawCircle(p, Mathf.Max(1.2f, 0.12f * s), new Color(DockPanel.Green, alpha * (pulse < 0.2f ? 1f : 0.35f)));
		}
	}

	private void DrawPuffs(double range)
	{
		float s = ScaleAt(range);
		Vector2 ship = ShipScreen();
		float roll = Mathf.DegToRad((float)Game.Dock.Roll);
		foreach ((Vector2 pos, Vector2 vel, double at) in Game.Puffs)
		{
			float age = (float)(Game.Clock - at);
			Vector2 local = pos + vel * age;
			Vector2 p = ship + local.Rotated(roll) * s;
			float r = (0.18f + age * 0.8f) * s;
			DrawCircle(p, r, new Color(0.85f, 0.92f, 1f, 0.3f * (1f - age / 0.7f)));
		}
	}

	/// <summary>The ship seen from the front, centred on its docking collar, rolled. Drawn in metres (screen axes).</summary>
	private void DrawShip(DockingApproach d, double range, float now)
	{
		float s = ScaleAt(range);
		Vector2 o = ShipScreen();
		float roll = Mathf.DegToRad((float)d.Roll);
		Vector2 P(float x, float y) => o + new Vector2(x, y).Rotated(roll) * s;
		Vector2[] Poly(params float[] xy)
		{
			Vector2[] pts = new Vector2[xy.Length / 2];
			for (int i = 0; i < pts.Length; i++)
			{
				pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
			}
			return pts;
		}
		Vector2[] Ellipse(float rx, float ry, float cx = 0f, float cy = 0f, int n = 28)
		{
			Vector2[] pts = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				float a = i * Mathf.Tau / n;
				pts[i] = P(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
			}
			return pts;
		}
		void Fill(Vector2[] pts, Color c) => DrawColoredPolygon(pts, c);
		void Rect(float x, float y, float w, float h, Color c) => Fill(Poly(x, y, x + w, y, x + w, y + h, x, y + h), c);
		float wingTip;
		switch (d.Ship.Look)
		{
			case "freighter":
			{
				Color hull = new Color(0.26f, 0.36f, 0.37f);
				Rect(-5.2f, -3.2f, 10.4f, 6.4f, hull.Darkened(0.45f));
				Rect(-5f, -3f, 10f, 6f, hull);
				Rect(-5f, -3f, 10f, 0.5f, hull.Lightened(0.2f));
				Color[] boxes = { new Color(0.62f, 0.3f, 0.2f), new Color(0.72f, 0.56f, 0.28f), new Color(0.3f, 0.42f, 0.58f), new Color(0.55f, 0.35f, 0.25f) };
				for (int i = 0; i < 4; i++)
				{
					float x = -4.7f + i * 2.4f;
					Rect(x, -2.6f, 2.1f, 1.2f, boxes[i]);
					Rect(x, 1.4f, 2.1f, 1.2f, boxes[(i + 2) % 4]);
					Rect(x, -2.6f, 2.1f, 0.18f, boxes[i].Lightened(0.25f));
					Rect(x, 1.4f, 2.1f, 0.18f, boxes[(i + 2) % 4].Lightened(0.25f));
				}
				Rect(-5f, -0.9f, 10f, 1.8f, hull.Darkened(0.2f));
				for (int i = -2; i <= 2; i++)
				{
					if (i != 0)
					{
						DrawLine(P(i * 1.9f, -0.9f), P(i * 1.9f, 0.9f), hull.Darkened(0.5f), Mathf.Max(1f, 0.08f * s));
					}
				}
				wingTip = 5f;
				break;
			}
			case "elder":
			{
				Color hull = new Color(0.55f, 0.4f, 0.3f);
				// Solar wings with panel lines.
				foreach (float side in new[] { -1f, 1f })
				{
					Rect(side < 0 ? -8.6f : 3.2f, -0.8f, 5.4f, 1.6f, new Color(0.12f, 0.16f, 0.3f));
					for (int i = 1; i < 5; i++)
					{
						float x = side * (3.2f + i * 1.08f);
						DrawLine(P(x, -0.8f), P(x, 0.8f), new Color(0.35f, 0.45f, 0.7f, 0.6f), Mathf.Max(1f, 0.05f * s));
					}
					DrawLine(P(side * 3.2f, 0f), P(side * 8.6f, 0f), new Color(0.35f, 0.45f, 0.7f, 0.5f), Mathf.Max(1f, 0.04f * s));
				}
				float[] oct = new float[16];
				for (int i = 0; i < 8; i++)
				{
					float a = Mathf.Pi / 8f + i * Mathf.Tau / 8f;
					oct[i * 2] = Mathf.Cos(a) * 3.4f;
					oct[i * 2 + 1] = Mathf.Sin(a) * 3.4f;
				}
				Fill(Poly(oct), hull);
				// Patches of other metal.
				Rect(-2.8f, -2.4f, 1.6f, 1.1f, new Color(0.42f, 0.46f, 0.4f));
				Rect(1.3f, 1.2f, 1.5f, 1.2f, new Color(0.62f, 0.5f, 0.32f));
				Rect(1.6f, -2.6f, 1f, 0.9f, new Color(0.48f, 0.32f, 0.28f));
				Rect(-2.6f, 1.5f, 1.2f, 0.8f, new Color(0.4f, 0.38f, 0.45f));
				// Lanterns hanging below, warm and swaying.
				for (int i = -1; i <= 1; i++)
				{
					float sway = Mathf.Sin(now * 1.4f + i) * 0.15f;
					Vector2 hook = P(i * 1.4f, 3.1f);
					Vector2 lantern = P(i * 1.4f + sway, 3.9f);
					DrawLine(hook, lantern, new Color(0.3f, 0.25f, 0.2f), Mathf.Max(1f, 0.04f * s));
					DrawCircle(lantern, Mathf.Max(2f, 0.45f * s), new Color(1f, 0.7f, 0.3f, 0.25f));
					DrawCircle(lantern, Mathf.Max(1f, 0.18f * s), new Color(1f, 0.85f, 0.5f));
				}
				wingTip = 8.6f;
				break;
			}
			default:
			{
				Color hull = new Color(0.72f, 0.55f, 0.32f);
				Fill(Poly(-3f, 0.2f, -4.2f, 1.6f, -2.4f, 1.4f), hull.Darkened(0.25f));
				Fill(Poly(3f, 0.2f, 4.2f, 1.6f, 2.4f, 1.4f), hull.Darkened(0.25f));
				Fill(Ellipse(3.1f, 2.5f, 0.1f, 0.12f), hull.Darkened(0.45f));
				Fill(Ellipse(3f, 2.4f), hull);
				Fill(Ellipse(2.6f, 0.5f, 0f, -1.75f, 20), hull.Lightened(0.18f));
				Fill(Poly(-1.1f, -2.0f, 1.1f, -2.0f, 0.8f, -1.45f, -0.8f, -1.45f), new Color(0.3f, 0.62f, 0.66f));
				Rect(-3f, 0.9f, 6f, 0.35f, new Color(0.45f, 0.24f, 0.18f));
				wingTip = 4.2f;
				break;
			}
		}
		// Headlights.
		foreach (float x in new[] { -1.9f, 1.9f })
		{
			Vector2 light = P(x, -0.9f);
			DrawCircle(light, Mathf.Max(2f, 0.55f * s), new Color(1f, 0.95f, 0.8f, 0.12f));
			DrawCircle(light, Mathf.Max(1f, 0.16f * s), new Color(1f, 0.97f, 0.88f));
		}
		DrawCollar(P, s, d, now);
		// Navigation lights: red port side (left as we see it), green starboard, white blinking on top.
		NavLight(P(-wingTip, 0f), new Color(1f, 0.25f, 0.2f), s, 1f);
		NavLight(P(wingTip, 0f), new Color(0.3f, 1f, 0.45f), s, 1f);
		NavLight(P(0f, d.Ship.Look == "freighter" ? -3.2f : -2.7f), new Color(1f, 1f, 1f), s, Mathf.PosMod(now, 1.2f) < 0.12f ? 1f : 0.2f);
	}

	private void NavLight(Vector2 p, Color c, float s, float on)
	{
		DrawCircle(p, Mathf.Max(3f, 0.6f * s), new Color(c, 0.22f * on));
		DrawCircle(p, Mathf.Max(1.5f, 0.17f * s), new Color(c, Mathf.Max(0.3f, on)));
	}

	/// <summary>The docking collar with its three latches and the docking target (a cross on a stand-off).</summary>
	private void DrawCollar(Func<float, float, Vector2> P, float s, DockingApproach d, float now)
	{
		Vector2 c = P(0f, 0f);
		DrawCircle(c, 1.45f * s, new Color(0.2f, 0.21f, 0.22f));
		DrawCircle(c, 1.3f * s, new Color(0.58f, 0.6f, 0.62f));
		DrawCircle(c, 0.98f * s, new Color(0.09f, 0.1f, 0.11f));
		DrawArc(c, 1.15f * s, 0f, Mathf.Tau, 32, new Color(0.4f, 0.42f, 0.44f), Mathf.Max(1f, 0.05f * s));
		float roll = Mathf.DegToRad((float)d.Roll);
		float latch = d.Latching || d.Done ? Mathf.Clamp((float)(Game.Clock - Game.DockedAt) / 0.5f, 0f, 1f) : 0f;
		for (int i = 0; i < 3; i++)
		{
			float a = roll - Mathf.Pi / 2f + i * Mathf.Tau / 3f;
			Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			Vector2 side = new Vector2(-dir.Y, dir.X);
			float inner = 1.25f - 0.3f * latch;
			Vector2[] petal = { c + dir * 1.48f * s + side * 0.22f * s, c + dir * 1.48f * s - side * 0.22f * s, c + dir * inner * s - side * 0.15f * s, c + dir * inner * s + side * 0.15f * s };
			DrawColoredPolygon(petal, latch > 0 ? new Color(0.4f, 0.85f, 0.5f) : new Color(0.85f, 0.65f, 0.2f));
		}
		// The target: a white cross on a short stand-off.
		float arm = 0.45f * s;
		Vector2 right = new Vector2(Mathf.Cos(roll), Mathf.Sin(roll));
		Vector2 down = new Vector2(-Mathf.Sin(roll), Mathf.Cos(roll));
		DrawCircle(c, Mathf.Max(1.5f, 0.1f * s), new Color(0.95f, 0.95f, 0.92f));
		DrawLine(c - right * arm, c + right * arm, new Color(0.95f, 0.95f, 0.92f), Mathf.Max(1f, 0.09f * s));
		DrawLine(c - down * arm * 0.6f, c + down * arm * 0.6f, new Color(0.95f, 0.95f, 0.92f), Mathf.Max(1f, 0.09f * s));
		DrawLine(c - down * arm * 0.6f, c - down * arm * 0.6f - right * 0.15f * s, new Color(0.95f, 0.95f, 0.92f), Mathf.Max(1f, 0.09f * s));
	}

	/// <summary>The fixed reticle of the port: the collar's size at contact and the green tolerance ring.</summary>
	private void DrawReticle(DockingApproach d, float now)
	{
		Vector2 c = Center;
		float s0 = ScaleAt(0);
		bool good = d.Problem == DockingProblem.None || d.Latching || d.Done;
		Color col = good ? DockPanel.Green : DockPanel.Amber;
		float tol = (float)DockingApproach.Tolerance * s0;
		// Dashed tolerance ring.
		for (int i = 0; i < 24; i += 2)
		{
			float a = i * Mathf.Tau / 24f + now * 0.2f;
			DrawArc(c, tol, a, a + Mathf.Tau / 24f, 4, new Color(col, 0.85f), 1.5f);
		}
		DrawArc(c, 1.3f * s0, 0f, Mathf.Tau, 64, new Color(col, 0.25f), 1f);
		float gap = 8f, len = 24f;
		foreach (Vector2 dir in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
		{
			DrawLine(c + dir * gap, c + dir * (gap + len), new Color(col, 0.8f), 1.5f);
		}
		// Roll marks at the top of the big ring: the ship's top light must sit between them.
		float tolA = Mathf.DegToRad((float)DockingApproach.RollTolerance);
		foreach (float a in new[] { -tolA, tolA })
		{
			Vector2 dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
			DrawLine(c + dir * 1.3f * s0, c + dir * (1.3f * s0 + 10f), new Color(col, 0.7f), 2f);
		}
		if (d.Latching || d.Done)
		{
			float t = (float)(Game.Clock - Game.DockedAt);
			DrawArc(c, 1.3f * s0 + t * 60f, 0f, Mathf.Tau, 64, new Color(DockPanel.Green, Mathf.Max(0f, 0.8f - t * 0.6f)), 3f);
		}
	}

	/// <summary>Camera text, the fade between airlocks, the bounce flash.</summary>
	private void DrawOverlay(DockingApproach d, Font font, float now)
	{
		int port = Math.Min(d.ShipIndex, d.Ships.Count - 1) + 1;
		DrawString(font, new Vector2(12f, 20f), $"DOCKKAMERA · SCHLEUSE {port}", HorizontalAlignment.Left, -1, 10, new Color(0.8f, 0.9f, 0.85f, 0.7f));
		if (Mathf.PosMod(now, 1.6f) < 1.1f)
		{
			DrawCircle(new Vector2(Size.X - 46f, 16f), 3.5f, new Color(1f, 0.25f, 0.2f, 0.9f));
		}
		DrawString(font, new Vector2(Size.X - 40f, 20f), "REC", HorizontalAlignment.Left, -1, 10, new Color(0.8f, 0.9f, 0.85f, 0.7f));
		DrawString(font, new Vector2(12f, Size.Y - 12f), d.Ship.Name.ToUpperInvariant(), HorizontalAlignment.Left, -1, 11, new Color(0.95f, 0.8f, 0.55f, 0.85f));
		DrawString(font, new Vector2(12f, Size.Y - 12f), "WASD Düsen · Q/E Rolle · Leertaste warten", HorizontalAlignment.Right, Size.X - 24f, 9, new Color(0.8f, 0.9f, 0.85f, 0.5f));
		// Scan lines.
		for (float y = 0f; y < Size.Y; y += 3f)
		{
			DrawLine(new Vector2(0f, y), new Vector2(Size.X, y), new Color(0f, 0f, 0f, 0.07f), 1f);
		}
		float bounce = (float)(Game.Clock - Game.BouncedAt);
		if (bounce < 0.5f)
		{
			DrawRect(new Rect2(Vector2.Zero, Size), new Color(1f, 0.45f, 0.3f, 0.25f * (1f - bounce / 0.5f)));
		}
		// Switching to the next airlock: a short fade through black.
		float next = (float)(Game.Clock - Game.NextShipAt);
		float latchEnd = (float)(Game.Clock - Game.DockedAt) - (float)DockingApproach.LatchTime;
		float fade = 0f;
		if (d.Latching && latchEnd > -0.4f)
		{
			fade = Mathf.Clamp((latchEnd + 0.4f) / 0.4f, 0f, 1f);
		}
		else if (next < 0.6f)
		{
			fade = 1f - next / 0.6f;
		}
		if (fade > 0f)
		{
			DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, fade));
		}
		// The end: a band with the stars.
		if (Game.DoneAt >= 0)
		{
			float t = (float)(Game.Clock - Game.DoneAt);
			float show = Mathf.Clamp((t - 0.6f) * 2f, 0f, 1f);
			if (show > 0f)
			{
				Rect2 band = new Rect2(0f, Size.Y - 118f, Size.X, 84f);
				DrawRect(band, new Color(0.02f, 0.04f, 0.05f, 0.82f * show));
				DrawLine(band.Position, new Vector2(band.End.X, band.Position.Y), new Color(DockPanel.Green, 0.6f * show), 1.5f);
				DrawLine(new Vector2(0f, band.End.Y), band.End, new Color(DockPanel.Green, 0.6f * show), 1.5f);
				string text = d.Ships.Count > 1 ? "KONVOI ANGEDOCKT" : "ANGEDOCKT";
				DrawString(font, new Vector2(0f, band.Position.Y + 24f), text, HorizontalAlignment.Center, Size.X, 14, new Color(DockPanel.Green, show));
				MinigameShell.DrawStars(this, new Vector2(Size.X / 2f, band.Position.Y + 54f), d.Stars, Mathf.Clamp((t - 0.9f) * 1.5f, 0f, 1f), 16f);
			}
		}
	}
}
