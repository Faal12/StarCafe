using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Mini-game "Funkpeilung" (frontend): the radio behind the bar. The rules live in the backend (<see cref="RadioFix"/>):
/// this window draws the set – direction-finding scope, frequency dial, oscilloscope, level meter, knobs – and passes on
/// the knobs. Keys: A/D tune (Shift = fine), Q/E turn the antenna, hold Space to fix the bearing. Mouse: drag or use the
/// wheel on a knob or on the dial/scope, hold the PEILEN button. No timer.
/// </summary>
public partial class RadioGame : CanvasLayer
{
	internal RadioFix Radio { get; private set; }

	internal double Clock { get; private set; }

	internal double FixedAt { get; private set; } = -1;

	/// <summary>The PEILEN button is held with the mouse.</summary>
	internal bool MouseHolding { get; set; }

	/// <summary>Where the antenna pointed and how strong it was (the direction-finding trace on the scope).</summary>
	internal readonly List<(double Bearing, double Strength, double At)> Trace = new();

	public static bool IsOpen { get; private set; }

	private Action<bool> _done;

	private MinigameShell _shell;

	private RadioPanel _panel;

	private AudioStreamPlayer _static;

	private double _beepClock;

	private int _beepIndex;

	private double _traceIn;

	private bool _finishing;

	private bool _wasStrong;

	/// <summary>The rhythm of the signal: dot, dash, dot, dot (in units of 0.13 s, positive = on, negative = off).</summary>
	internal static readonly int[] Rhythm = { 1, -1, 3, -1, 1, -1, 1, -5 };

	private const double Unit = 0.13;

	public static void Open(Action<bool> done)
	{
		if (Engine.GetMainLoop() is not SceneTree tree || IsOpen)
		{
			return;
		}
		tree.Root.AddChild(new RadioGame { _done = done });
	}

	public override void _Ready()
	{
		IsOpen = true;
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
		GetTree().Paused = true;
		// The signal comes from aft and below – the scope shows the bow at the top.
		Radio = new RadioFix(GamePlatform.Random, targetBearing: 150 + GamePlatform.Random.NextDouble() * 60);
		_shell = MinigameShell.Build(this, "Funkgerät  ·  Peilung",
			"Stimm die Frequenz ab, bis aus dem Rauschen ein Rhythmus wird. Dann dreh die Richtantenne, bis der Pegel am höchsten ist, "
			+ "und halte die Peilung. Kein Zeitdruck.");
		_panel = new RadioPanel { Game = this, CustomMinimumSize = new Vector2(660f, 380f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		_shell.Body.AddChild(_panel);
		_shell.AddButton("Abbrechen (Esc)", () => Finish(false));
		_static = new AudioStreamPlayer { Stream = RadioSound.Static(), ProcessMode = ProcessModeEnum.Always };
		AddChild(_static);
		_static.Play();
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_AUTOWIN") == "1")
		{
			GetTree().CreateTimer(1.5, processAlways: true).Timeout += () => Finish(true);
		}
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		if (FixedAt < 0 && !_finishing)
		{
			ReadKeys(delta);
			if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1")
			{
				Demo(delta);
			}
			bool holding = MouseHolding || Input.IsKeyPressed(Key.Space) || (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1" && Radio.Strength >= RadioFix.LockThreshold);
			if (Radio.Update(delta, holding))
			{
				OnFixed();
			}
		}
		RecordTrace(delta);
		PlaySignal(delta);
		ShowStatus();
		_shell.Timer.Text = $"{Radio.Frequency:0.0} · {Radio.Bearing:000}°";
		_shell.Timer.AddThemeColorOverride("font_color", Radio.Strength >= RadioFix.LockThreshold ? new Color(0.45f, 1f, 0.62f) : Holo.Accent);
		_panel.QueueRedraw();
	}

	private void ReadKeys(double delta)
	{
		bool fine = Input.IsKeyPressed(Key.Shift);
		double tune = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1 : 0) - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1 : 0);
		double turn = (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Up) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.Down) ? 1 : 0);
		if (tune != 0)
		{
			Radio.Tune(tune * delta * (fine ? 0.8 : 5.0));
		}
		if (turn != 0)
		{
			Radio.Rotate(turn * delta * (fine ? 18.0 : 70.0));
		}
	}

	/// <summary>Debug demo: tunes and turns towards the signal like a calm operator.</summary>
	private void Demo(double delta)
	{
		double df = Radio.TargetFrequency - Radio.Frequency;
		if (Math.Abs(df) > 0.05)
		{
			Radio.Tune(Math.Sign(df) * Math.Min(Math.Abs(df), delta * 4.0));
			return;
		}
		double db = RadioFix.Normalize(Radio.TargetBearing - Radio.Bearing);
		if (db > 180)
		{
			db -= 360;
		}
		if (Math.Abs(db) > 1)
		{
			Radio.Rotate(Math.Sign(db) * Math.Min(Math.Abs(db), delta * 60.0));
		}
	}

	private void RecordTrace(double delta)
	{
		_traceIn -= delta;
		if (_traceIn <= 0)
		{
			_traceIn = 0.05;
			Trace.Add((Radio.Bearing, Radio.Strength, Clock));
			Trace.RemoveAll(t => Clock - t.At > 8.0);
		}
	}

	/// <summary>Static fades out as the signal gets clearer; the signal beeps in its rhythm, louder with the strength.</summary>
	private void PlaySignal(double delta)
	{
		double clarity = Radio.Clarity;
		bool station = Radio.Station != null;
		float noise = (float)(0.55 * (1.0 - 0.8 * clarity) * (station ? 0.4 : 1.0));
		_static.VolumeDb = FixedAt >= 0 ? -80f : Mathf.LinearToDb(Mathf.Max(0.001f, noise * 0.5f));
		if (clarity < 0.15 || FixedAt >= 0)
		{
			return;
		}
		_beepClock -= delta;
		if (_beepClock > 0)
		{
			return;
		}
		int part = Rhythm[_beepIndex % Rhythm.Length];
		_beepIndex++;
		_beepClock = Math.Abs(part) * Unit;
		if (part > 0)
		{
			float volume = (float)(0.15 + 0.7 * Radio.Strength) * (float)clarity;
			AudioStreamPlayer beep = new AudioStreamPlayer
			{
				Stream = RadioSound.Beep(part * Unit),
				VolumeDb = Mathf.LinearToDb(Mathf.Clamp(volume, 0.01f, 1f) * 0.5f),
				ProcessMode = ProcessModeEnum.Always,
			};
			AddChild(beep);
			beep.Finished += beep.QueueFree;
			beep.Play();
		}
	}

	private void ShowStatus()
	{
		if (FixedAt >= 0)
		{
			return;
		}
		bool strong = Radio.Strength >= RadioFix.LockThreshold;
		if (strong && !_wasStrong)
		{
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.5f, 1.7f);
		}
		_wasStrong = strong;
		if (Radio.Station is RadioStation station)
		{
			_shell.Say($"{station.Name} – Musik und Parolen. Nicht das Licht. Weiter suchen.", Holo.TextDim);
		}
		else if (Radio.Clarity < 0.3)
		{
			_shell.Say("Nur Rauschen. Frequenz suchen: A/D (Umschalt = fein)", Holo.TextDim);
		}
		else if (Radio.Clarity < 0.85)
		{
			_shell.Say("Da ist etwas! Ein Rhythmus im Rauschen – genauer abstimmen.", Holo.Strong);
		}
		else if (!strong)
		{
			_shell.Say("Das Signal ist klar. Jetzt die Antenne drehen (Q/E), bis der Pegel ganz oben ist.", Holo.Accent);
		}
		else
		{
			_shell.Say("Stark! Leertaste (oder PEILEN) halten, um die Richtung festzuhalten.", new Color(0.45f, 1f, 0.62f));
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			Finish(false);
		}
	}

	private void OnFixed()
	{
		FixedAt = Clock;
		MinigameSfx.Play(this, "power", 0.7f, 1.2f);
		GetTree().CreateTimer(0.3, processAlways: true).Timeout += () => BarSfx.Play(this, BarSfx.Kind.Ding, 0.7f, 1.1f);
		_shell.Say($"Peilung fest: {Radio.Bearing:000}° – achtern, tief unten im Schiff.", new Color(0.45f, 1f, 0.62f));
		GetTree().CreateTimer(2.6, processAlways: true).Timeout += () => Finish(true);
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

/// <summary>The radio set: scope, dial, oscilloscope, meter, knobs and the PEILEN button.</summary>
public partial class RadioPanel : Control
{
	public RadioGame Game;

	private static readonly Color Amber = new Color(1f, 0.72f, 0.28f);

	private static readonly Color Screen = new Color(0.06f, 0.05f, 0.03f);

	private static readonly Color Body = new Color(0.17f, 0.19f, 0.18f);

	private static readonly Vector2 Scope = new Vector2(160f, 190f);

	private const float ScopeRadius = 138f;

	private static readonly Rect2 Dial = new Rect2(330f, 18f, 312f, 70f);

	private static readonly Rect2 Osc = new Rect2(330f, 104f, 176f, 112f);

	private static readonly Vector2 Meter = new Vector2(578f, 196f);

	private static readonly Vector2 FreqKnob = new Vector2(380f, 300f);

	private static readonly Vector2 AntKnob = new Vector2(490f, 300f);

	private static readonly Vector2 FixButton = new Vector2(600f, 300f);

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	private enum Grab { None, Frequency, Antenna }

	private Grab _grab = Grab.None;

	private RadioFix R => Game.Radio;

	public override void _GuiInput(InputEvent @event)
	{
		if (Game.FixedAt >= 0)
		{
			return;
		}
		if (@event is InputEventMouseButton button)
		{
			Vector2 p = button.Position;
			bool onFreq = p.DistanceTo(FreqKnob) < 38f || Dial.HasPoint(p);
			bool onAnt = p.DistanceTo(AntKnob) < 38f || p.DistanceTo(Scope) < ScopeRadius;
			if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && button.Pressed)
			{
				double dir = button.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
				bool fine = button.ShiftPressed;
				if (onFreq)
				{
					R.Tune(dir * (fine ? 0.05 : 0.3));
				}
				else if (onAnt)
				{
					R.Rotate(dir * (fine ? 1.0 : 5.0));
				}
				AcceptEvent();
			}
			else if (button.ButtonIndex == MouseButton.Left)
			{
				if (button.Pressed)
				{
					_grab = p.DistanceTo(FreqKnob) < 38f ? Grab.Frequency : p.DistanceTo(AntKnob) < 38f ? Grab.Antenna : Grab.None;
					if (Dial.HasPoint(p))
					{
						R.Tune(RadioFix.MinFrequency + (p.X - Dial.Position.X - 12f) / (Dial.Size.X - 24f) * (RadioFix.MaxFrequency - RadioFix.MinFrequency) - R.Frequency);
					}
					else if (p.DistanceTo(Scope) < ScopeRadius && p.DistanceTo(Scope) > 20f)
					{
						Vector2 d = p - Scope;
						R.Rotate(RadioFix.Normalize(Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y))) - R.Bearing);
					}
					Game.MouseHolding = p.DistanceTo(FixButton) < 32f;
				}
				else
				{
					_grab = Grab.None;
					Game.MouseHolding = false;
				}
				AcceptEvent();
			}
		}
		else if (@event is InputEventMouseMotion motion && _grab != Grab.None)
		{
			if (_grab == Grab.Frequency)
			{
				R.Tune(motion.Relative.X * (motion.ShiftPressed ? 0.005 : 0.03));
			}
			else
			{
				R.Rotate(motion.Relative.X * (motion.ShiftPressed ? 0.15 : 0.8));
			}
			AcceptEvent();
		}
	}

	public override void _Draw()
	{
		Font font = GetThemeFont("font", "Label");
		double now = Game.Clock;
		// Body of the set.
		DrawRect(new Rect2(Vector2.Zero, Size), Body);
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.05f, 0.06f, 0.06f), false, 3f);
		DrawRect(new Rect2(4f, 4f, Size.X - 8f, 3f), new Color(1f, 1f, 1f, 0.06f));
		foreach (Vector2 s in new[] { new Vector2(12f, 12f), new Vector2(Size.X - 12f, 12f), new Vector2(12f, Size.Y - 12f), new Vector2(Size.X - 12f, Size.Y - 12f) })
		{
			MinigameShell.DrawScrew(this, s, 4f, 0.8f);
		}
		DrawScope(now, font);
		DrawDial(font);
		DrawOscilloscope(now);
		DrawMeter(font);
		DrawKnob(FreqKnob, (float)((R.Frequency - RadioFix.MinFrequency) / (RadioFix.MaxFrequency - RadioFix.MinFrequency)) * 5.5f, "FREQUENZ", "A / D", font);
		DrawKnob(AntKnob, Mathf.DegToRad((float)R.Bearing), "ANTENNE", "Q / E", font);
		DrawFixButton(now, font);
		DrawString(font, new Vector2(26f, 24f), "KUPFERLERCHE · BORDFUNK", HorizontalAlignment.Left, -1, 10, new Color(0.7f, 0.72f, 0.68f, 0.5f));
	}

	/// <summary>Round direction-finding scope: the ship in the middle, the antenna beam, the trace of strengths.</summary>
	private void DrawScope(double now, Font font)
	{
		DrawCircle(Scope, ScopeRadius + 8f, new Color(0.08f, 0.09f, 0.09f));
		DrawCircle(Scope, ScopeRadius, Screen);
		Color grid = new Color(Amber, 0.14f);
		for (int i = 1; i <= 3; i++)
		{
			DrawArc(Scope, ScopeRadius * i / 3.6f, 0f, Mathf.Tau, 64, grid, 1f);
		}
		for (int i = 0; i < 12; i++)
		{
			float a = i * Mathf.Tau / 12f - Mathf.Pi / 2f;
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawLine(Scope + d * (ScopeRadius - (i % 3 == 0 ? 14f : 7f)), Scope + d * ScopeRadius, new Color(Amber, 0.5f), i % 3 == 0 ? 2f : 1f);
		}
		DrawString(font, Scope + new Vector2(-20f, -ScopeRadius + 26f), "BUG", HorizontalAlignment.Center, 40f, 10, new Color(Amber, 0.6f));
		DrawString(font, Scope + new Vector2(-30f, ScopeRadius - 18f), "ACHTERN", HorizontalAlignment.Center, 60f, 10, new Color(Amber, 0.6f));
		// The ship, seen from above (bow up).
		Vector2[] ship =
		{
			Scope + new Vector2(0f, -30f), Scope + new Vector2(10f, -14f), Scope + new Vector2(12f, 18f), Scope + new Vector2(22f, 28f),
			Scope + new Vector2(8f, 26f), Scope + new Vector2(0f, 32f), Scope + new Vector2(-8f, 26f), Scope + new Vector2(-22f, 28f),
			Scope + new Vector2(-12f, 18f), Scope + new Vector2(-10f, -14f),
		};
		DrawPolyline(ClosePolygon(ship), new Color(Amber, 0.75f), 1.5f);
		// The trace: one dot per moment, farther out the stronger the signal was – it forms a lobe towards the signal.
		foreach ((double bearing, double strength, double at) in Game.Trace)
		{
			float age = (float)(now - at) / 8f;
			Vector2 d = Direction(bearing);
			float r = 36f + (float)strength * (ScopeRadius - 46f);
			DrawCircle(Scope + d * r, 2.2f, new Color(Amber, 0.75f * (1f - age)));
		}
		// The antenna beam.
		float beamAngle = Mathf.DegToRad((float)R.Bearing) - Mathf.Pi / 2f;
		for (int i = 0; i < 6; i++)
		{
			float spread = Mathf.DegToRad(4f + i * 3f);
			Vector2[] sector = { Scope, Scope + new Vector2(Mathf.Cos(beamAngle - spread), Mathf.Sin(beamAngle - spread)) * ScopeRadius, Scope + new Vector2(Mathf.Cos(beamAngle + spread), Mathf.Sin(beamAngle + spread)) * ScopeRadius };
			DrawColoredPolygon(sector, new Color(Amber, 0.05f));
		}
		Vector2 tip = Scope + Direction(R.Bearing) * ScopeRadius;
		DrawLine(Scope, tip, new Color(Amber, 0.9f), 2f);
		// A blip at the edge when the beam lies on the signal.
		double off = RadioFix.AngleBetween(R.Bearing, R.TargetBearing);
		if (R.Clarity > 0.3 && off < 25)
		{
			float pulse = 0.6f + 0.4f * Mathf.Sin((float)now * 9f);
			float strength = (float)R.Strength;
			DrawCircle(tip, 5f + 6f * strength * pulse, new Color(Amber, 0.25f * strength));
			DrawCircle(tip, 3.5f, new Color(1f, 0.9f, 0.6f, strength));
		}
		if (Game.FixedAt >= 0)
		{
			Vector2 fix = Scope + Direction(R.Bearing) * (ScopeRadius - 18f);
			DrawArc(fix, 12f + 4f * Mathf.Sin((float)now * 6f), 0f, Mathf.Tau, 24, new Color(0.45f, 1f, 0.62f), 2f);
		}
		// Glass.
		DrawArc(Scope, ScopeRadius - 4f, Mathf.Pi * 1.1f, Mathf.Pi * 1.5f, 24, new Color(1f, 1f, 1f, 0.06f), 6f);
		DrawArc(Scope, ScopeRadius + 4f, 0f, Mathf.Tau, 72, new Color(0.3f, 0.32f, 0.32f), 3f);
		DrawString(font, Scope + new Vector2(-50f, ScopeRadius + 30f), $"PEILUNG {R.Bearing:000}°", HorizontalAlignment.Center, 100f, 12, Amber);
	}

	/// <summary>The backlit frequency scale with the broadcasters and the red needle.</summary>
	private void DrawDial(Font font)
	{
		DrawRect(Dial, Screen);
		DrawRect(Dial, new Color(0.3f, 0.32f, 0.32f), false, 2f);
		DrawRect(new Rect2(Dial.Position + new Vector2(2f, 2f), new Vector2(Dial.Size.X - 4f, 18f)), new Color(Amber, 0.06f));
		float X(double f) => Dial.Position.X + 12f + (float)((f - RadioFix.MinFrequency) / (RadioFix.MaxFrequency - RadioFix.MinFrequency)) * (Dial.Size.X - 24f);
		for (int f = (int)RadioFix.MinFrequency; f <= (int)RadioFix.MaxFrequency; f++)
		{
			bool big = f % 5 == 0;
			float x = X(f);
			DrawLine(new Vector2(x, Dial.End.Y - 8f), new Vector2(x, Dial.End.Y - (big ? 22f : 14f)), new Color(Amber, big ? 0.8f : 0.4f), big ? 1.5f : 1f);
			if (f % 10 == 0)
			{
				DrawString(font, new Vector2(x - 15f, Dial.End.Y - 26f), f.ToString(), HorizontalAlignment.Center, 30f, 11, new Color(Amber, 0.85f));
			}
		}
		foreach (RadioStation station in RadioFix.Stations)
		{
			float x = X(station.Frequency);
			DrawRect(new Rect2(x - 1.5f, Dial.Position.Y + 6f, 3f, 10f), new Color(Amber, 0.6f));
			DrawString(font, new Vector2(x - 45f, Dial.Position.Y + 30f), station.Name.ToUpperInvariant(), HorizontalAlignment.Center, 90f, 9, new Color(Amber, 0.55f));
		}
		float needle = X(R.Frequency);
		DrawLine(new Vector2(needle, Dial.Position.Y + 3f), new Vector2(needle, Dial.End.Y - 3f), new Color(1f, 0.3f, 0.22f), 2.5f);
		DrawString(font, new Vector2(Dial.End.X - 70f, Dial.Position.Y + 16f), $"{R.Frequency:0.00}", HorizontalAlignment.Right, 60f, 12, Amber);
	}

	/// <summary>Oscilloscope: noise when off the signal, the signal's rhythm as a clean wave when tuned.</summary>
	private void DrawOscilloscope(double now)
	{
		DrawRect(Osc, Screen);
		DrawRect(Osc, new Color(0.3f, 0.32f, 0.32f), false, 2f);
		Color grid = new Color(Amber, 0.1f);
		for (int i = 1; i < 4; i++)
		{
			DrawLine(new Vector2(Osc.Position.X + Osc.Size.X * i / 4f, Osc.Position.Y), new Vector2(Osc.Position.X + Osc.Size.X * i / 4f, Osc.End.Y), grid, 1f);
			DrawLine(new Vector2(Osc.Position.X, Osc.Position.Y + Osc.Size.Y * i / 4f), new Vector2(Osc.End.X, Osc.Position.Y + Osc.Size.Y * i / 4f), grid, 1f);
		}
		float clarity = (float)R.Clarity;
		float strength = (float)R.Strength;
		bool station = R.Station != null;
		const int points = 96;
		Vector2[] wave = new Vector2[points];
		double window = 1.6; // seconds shown
		for (int i = 0; i < points; i++)
		{
			float t = i / (float)(points - 1);
			double time = now - window + t * window;
			float on = Envelope(time);
			float signal = on * Mathf.Sin((float)time * 60f) * (0.25f + 0.75f * strength);
			float voice = station ? 0.5f * Mathf.Sin((float)time * 23f) * Mathf.Sin((float)time * 3.1f) : 0f;
			float noise = _rng.RandfRange(-1f, 1f) * (1f - 0.85f * clarity) * (station ? 0.4f : 1f);
			float y = Mathf.Clamp(signal * clarity + voice + noise * 0.7f, -1f, 1f);
			wave[i] = new Vector2(Osc.Position.X + 4f + t * (Osc.Size.X - 8f), Osc.GetCenter().Y - y * (Osc.Size.Y / 2f - 6f));
		}
		DrawPolyline(wave, new Color(Amber, 0.25f), 4f);
		DrawPolyline(wave, Amber, 1.4f);
	}

	/// <summary>1 while the signal's rhythm is "on" at <paramref name="time"/>.</summary>
	private static float Envelope(double time)
	{
		int total = 0;
		foreach (int part in RadioGame.Rhythm)
		{
			total += Math.Abs(part);
		}
		double t = (time / 0.13) % total;
		if (t < 0)
		{
			t += total;
		}
		foreach (int part in RadioGame.Rhythm)
		{
			if (t < Math.Abs(part))
			{
				return part > 0 ? 1f : 0f;
			}
			t -= Math.Abs(part);
		}
		return 0f;
	}

	/// <summary>Level meter: an analogue needle and a row of lamps.</summary>
	private void DrawMeter(Font font)
	{
		Rect2 box = new Rect2(Meter - new Vector2(64f, 92f), new Vector2(128f, 112f));
		DrawRect(box, new Color(0.85f, 0.8f, 0.66f));
		DrawRect(box, new Color(0.3f, 0.32f, 0.32f), false, 2f);
		Vector2 pivot = new Vector2(Meter.X, box.End.Y - 14f);
		float start = Mathf.Pi * 1.2f, end = Mathf.Pi * 1.8f;
		DrawArc(pivot, 70f, start, end, 32, new Color(0.2f, 0.18f, 0.15f), 1.5f);
		float threshold = start + (end - start) * (float)RadioFix.LockThreshold;
		DrawArc(pivot, 70f, threshold, end, 16, new Color(0.15f, 0.55f, 0.25f), 4f);
		for (int i = 0; i <= 10; i++)
		{
			float a = start + (end - start) * i / 10f;
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawLine(pivot + d * 70f, pivot + d * (i % 5 == 0 ? 60f : 65f), new Color(0.2f, 0.18f, 0.15f), 1.2f);
		}
		float level = Mathf.Clamp((float)R.Strength + _rng.RandfRange(-0.02f, 0.02f) * (1f - (float)R.Clarity), 0f, 1f);
		float na = start + (end - start) * level;
		DrawLine(pivot, pivot + new Vector2(Mathf.Cos(na), Mathf.Sin(na)) * 74f, new Color(0.75f, 0.12f, 0.08f), 2f);
		DrawCircle(pivot, 4f, new Color(0.2f, 0.18f, 0.15f));
		DrawString(font, new Vector2(box.Position.X, box.Position.Y + 16f), "PEGEL", HorizontalAlignment.Center, box.Size.X, 10, new Color(0.2f, 0.18f, 0.15f));
	}

	private void DrawKnob(Vector2 c, float angle, string label, string keys, Font font)
	{
		DrawCircle(c + new Vector2(2f, 3f), 34f, new Color(0f, 0f, 0f, 0.35f));
		DrawCircle(c, 34f, new Color(0.1f, 0.1f, 0.1f));
		DrawCircle(c, 30f, new Color(0.24f, 0.25f, 0.26f));
		for (int i = 0; i < 18; i++)
		{
			float a = angle + i * Mathf.Tau / 18f;
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawLine(c + d * 27f, c + d * 33f, new Color(0.12f, 0.12f, 0.12f), 2f);
		}
		DrawCircle(c, 20f, new Color(0.32f, 0.33f, 0.35f));
		Vector2 mark = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
		DrawLine(c + mark * 6f, c + mark * 19f, Amber, 3f);
		DrawCircle(c - new Vector2(6f, 7f), 6f, new Color(1f, 1f, 1f, 0.08f));
		DrawString(font, new Vector2(c.X - 50f, c.Y + 52f), label, HorizontalAlignment.Center, 100f, 10, new Color(0.8f, 0.82f, 0.78f));
		DrawString(font, new Vector2(c.X - 50f, c.Y + 66f), keys, HorizontalAlignment.Center, 100f, 9, new Color(0.6f, 0.62f, 0.58f, 0.8f));
	}

	private void DrawFixButton(double now, Font font)
	{
		bool ready = R.Strength >= RadioFix.LockThreshold;
		bool done = Game.FixedAt >= 0;
		Color lamp = done ? new Color(0.45f, 1f, 0.62f) : ready ? new Color(0.45f, 1f, 0.62f, 0.6f + 0.4f * Mathf.Sin((float)now * 8f)) : new Color(0.3f, 0.12f, 0.1f);
		DrawCircle(FixButton + new Vector2(2f, 3f), 30f, new Color(0f, 0f, 0f, 0.35f));
		DrawCircle(FixButton, 30f, new Color(0.1f, 0.1f, 0.1f));
		DrawCircle(FixButton, 24f, lamp.Darkened(0.4f));
		DrawCircle(FixButton, 20f, lamp);
		float progress = done ? 1f : (float)R.Lock;
		if (progress > 0f)
		{
			DrawArc(FixButton, 27f, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * progress, 32, new Color(1f, 1f, 1f, 0.9f), 4f);
		}
		DrawString(font, new Vector2(FixButton.X - 50f, FixButton.Y + 52f), "PEILEN", HorizontalAlignment.Center, 100f, 10, new Color(0.8f, 0.82f, 0.78f));
		DrawString(font, new Vector2(FixButton.X - 50f, FixButton.Y + 66f), "Leertaste halten", HorizontalAlignment.Center, 100f, 9, new Color(0.6f, 0.62f, 0.58f, 0.8f));
		if (done)
		{
			float t = (float)(now - Game.FixedAt);
			MinigameShell.DrawStars(this, new Vector2(Osc.GetCenter().X + 70f, Osc.Position.Y - 0f + 236f), R.Stars, Mathf.Clamp((t - 0.5f) * 1.6f, 0f, 1f), 10f);
		}
	}

	private static Vector2 Direction(double bearing)
	{
		float a = Mathf.DegToRad((float)bearing);
		return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
	}

	private static Vector2[] ClosePolygon(Vector2[] points)
	{
		Vector2[] closed = new Vector2[points.Length + 1];
		Array.Copy(points, closed, points.Length);
		closed[^1] = points[0];
		return closed;
	}
}

/// <summary>Sounds of the radio, made in code: soft static and a clean beep.</summary>
internal static class RadioSound
{
	private const int Rate = 22050;

	private static AudioStreamWav _static;

	private static readonly Dictionary<int, AudioStreamWav> Beeps = new();

	/// <summary>Two seconds of soft, slightly crackling static, looping.</summary>
	public static AudioStreamWav Static()
	{
		if (_static != null)
		{
			return _static;
		}
		Random random = new Random(7);
		int n = Rate * 2;
		float[] samples = new float[n];
		float low = 0f, band = 0f;
		for (int i = 0; i < n; i++)
		{
			float white = (float)(random.NextDouble() * 2.0 - 1.0);
			low += (white - low) * 0.18f;            // take the hiss off
			band += (low - band) * 0.02f;            // a little rumble
			float crackle = random.NextDouble() < 0.0015 ? (float)(random.NextDouble() * 2.0 - 1.0) * 0.8f : 0f;
			samples[i] = (low - band) * 0.9f + crackle;
		}
		// Fade the ends into each other so the loop does not click.
		int fade = Rate / 20;
		for (int i = 0; i < fade; i++)
		{
			float t = i / (float)fade;
			samples[i] = samples[i] * t + samples[n - fade + i] * (1f - t);
		}
		_static = ToWav(samples, n - fade, loop: true);
		return _static;
	}

	/// <summary>A clean beep of the given length with soft edges.</summary>
	public static AudioStreamWav Beep(double seconds)
	{
		int n = (int)(Rate * seconds);
		if (Beeps.TryGetValue(n, out AudioStreamWav known))
		{
			return known;
		}
		float[] samples = new float[n];
		int edge = Math.Min(n / 4, Rate / 100);
		for (int i = 0; i < n; i++)
		{
			float env = Math.Min(1f, Math.Min(i, n - 1 - i) / (float)Math.Max(1, edge));
			float t = i / (float)Rate;
			samples[i] = env * (0.8f * Mathf.Sin(Mathf.Tau * 760f * t) + 0.15f * Mathf.Sin(Mathf.Tau * 1520f * t));
		}
		AudioStreamWav wav = ToWav(samples, n, loop: false);
		Beeps[n] = wav;
		return wav;
	}

	private static AudioStreamWav ToWav(float[] samples, int length, bool loop)
	{
		byte[] data = new byte[length * 2];
		for (int i = 0; i < length; i++)
		{
			short value = (short)(Math.Clamp(samples[i], -1f, 1f) * 30000f);
			data[i * 2] = (byte)(value & 0xff);
			data[i * 2 + 1] = (byte)((value >> 8) & 0xff);
		}
		return new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = Rate,
			Stereo = false,
			Data = data,
			LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
			LoopBegin = 0,
			LoopEnd = loop ? length : 0,
		};
	}
}
