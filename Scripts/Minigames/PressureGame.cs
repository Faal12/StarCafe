using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Mini-game "Druckventil" (frontend). The rules live in the backend (<see cref="PressureValve"/>): this window only
/// draws a manometer, the hand wheel and the steam, and passes on whether the player holds the valve
/// (Space or the left mouse button). Keep the needle in the green zone until the ring is full.
/// </summary>
public partial class PressureGame : CanvasLayer
{
	internal PressureValve Valve { get; private set; }

	internal double Clock { get; private set; }

	internal double DoneAt { get; private set; } = -1;

	internal Shake Shake { get; } = new Shake();

	/// <summary>Red flash after a steam burst (1 → 0).</summary>
	internal float BurstFlash { get; private set; }

	public static bool IsOpen { get; private set; }

	private Action<bool> _callback;

	private MinigameShell _shell;

	private PressureGauge _gauge;

	private AudioStreamPlayer _hiss;

	private AudioStreamPlayer _hum;

	private bool _finishing;

	public static void Open(Action<bool> done)
	{
		if (Engine.GetMainLoop() is not SceneTree tree || IsOpen)
		{
			return;
		}
		tree.Root.AddChild(new PressureGame { _callback = done });
	}

	public override void _Ready()
	{
		IsOpen = true;
		Layer = 32;
		ProcessMode = ProcessModeEnum.Always;
		GetTree().Paused = true;
		Valve = new PressureValve(GamePlatform.Random);
		_shell = MinigameShell.Build(this, "Generator  ·  Druckventil",
			"Halte Leertaste oder die linke Maustaste: das Handrad öffnet das Ventil und lässt Dampf ab. "
			+ "Halte die Nadel im grünen Bereich, bis der Ring voll ist. Gelbe Lampe = gleich kommt ein Druckstoß.");
		_gauge = new PressureGauge { Game = this, CustomMinimumSize = new Vector2(620f, 360f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		_shell.Body.AddChild(_gauge);
		_shell.AddButton("Abbrechen (Esc)", () => Finish(false, null));
		_shell.Say(" ", Holo.TextDim);
		_hum = MinigameSfx.Loop(this, "hum_loop", 0.16f);
		_hiss = MinigameSfx.Loop(this, "hiss_loop", 0f);
		// Automated tests only (debug builds): STARCAFE_TEST_AUTOWIN=1 wins after 1.5 s.
		if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_AUTOWIN") == "1")
		{
			GetTree().CreateTimer(1.5, processAlways: true).Timeout += () => Finish(true, null);
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel"))
		{
			GetViewport().SetInputAsHandled();
			Finish(false, null);
		}
	}

	public override void _Process(double delta)
	{
		Clock += delta;
		BurstFlash = Mathf.MoveToward(BurstFlash, 0f, (float)delta * 2.2f);
		if (!_finishing && !Valve.Done)
		{
			bool holding = Input.IsKeyPressed(Key.Space) || Input.IsMouseButtonPressed(MouseButton.Left);
			// Demo (debug builds): STARCAFE_TEST_DEMO=1 plays like a careful operator.
			if (OS.IsDebugBuild() && OS.GetEnvironment("STARCAFE_TEST_DEMO") == "1")
			{
				holding = Valve.Pressure > Valve.Zone + PressureValve.ZoneSize * (Valve.SurgeWarning ? 0.2f : 0.5f);
			}
			React(Valve.Update(delta, holding));
		}
		MinigameSfx.SetVolume(_hiss, Valve.Done ? 0f : 0.55f * Valve.Opening);
		_shell.ShowTime(Valve.TimeLeft, 12);
		_gauge.QueueRedraw();
	}

	private void React(ValveEvent events)
	{
		if (events.HasFlag(ValveEvent.Opened))
		{
			MinigameSfx.Play(this, "rotate", 0.35f, 0.7f);
		}
		if (events.HasFlag(ValveEvent.SurgeWarning))
		{
			BarSfx.Play(this, BarSfx.Kind.Buzz, 0.45f, 1.5f);
			_shell.Say("Druckstoß kommt – Ventil vorher öffnen!", Holo.Strong);
		}
		if (events.HasFlag(ValveEvent.Surge))
		{
			MinigameSfx.Play(this, "surge", 0.8f);
			Shake.Kick(6f);
			_shell.Say("Druckstoß!", Holo.Strong);
		}
		if (events.HasFlag(ValveEvent.Burst))
		{
			MinigameSfx.Play(this, "burst", 0.85f);
			PlayerCombat.Instance?.TakeDamage(PressureValve.BurstDamage, Vector2.Zero, "Dampfstoß");
			Shake.Kick(13f);
			BurstFlash = 1f;
			_gauge.Burst();
			_shell.Say("Dampfstoß! Ventil früher öffnen.", new Color(1f, 0.5f, 0.4f));
		}
		if (events.HasFlag(ValveEvent.Completed))
		{
			DoneAt = Clock;
			MinigameSfx.Play(this, "power", 0.8f);
			GetTree().CreateTimer(0.35, processAlways: true).Timeout += () => BarSfx.Play(this, BarSfx.Kind.Ding, 0.8f);
			_shell.Say(Valve.Stars == 3 ? "Druck stabil – wie ein Profi." : "Druck stabil. Generator läuft an!", Holo.Accent);
			GetTree().CreateTimer(2.0, processAlways: true).Timeout += () => Finish(true, null);
		}
		else if (events.HasFlag(ValveEvent.TimedOut))
		{
			PlayerCombat.Instance?.TakeDamage(PressureValve.TimeoutDamage, Vector2.Zero, "Dampfstoß");
			MinigameSfx.Play(this, "burst", 0.9f);
			Finish(false, "Zu lange – das Ventil ist überhitzt. Gleich nochmal versuchen.");
		}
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
		Action<bool> callback = _callback;
		QueueFree();
		callback?.Invoke(success);
	}
}

/// <summary>Draws the manometer (scale, zones, sprung needle), the valve hand wheel and the steam.</summary>
public partial class PressureGauge : Control
{
	public PressureGame Game;

	private const float MaxBar = PressureValve.MaxPressure;

	private static readonly Vector2 Dial = new Vector2(196f, 182f);

	private static readonly Vector2 Wheel = new Vector2(478f, 214f);

	private static readonly Vector2 Nozzle = new Vector2(478f, 46f);

	private const float Radius = 150f;

	private float _needle = 40f;

	private float _needleVelocity;

	private float _wheelAngle;

	private double _lastDraw;

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	private readonly List<Puff> _puffs = new List<Puff>();

	private float _spawn;

	private sealed class Puff
	{
		public Vector2 Position;

		public Vector2 Velocity;

		public float Age;

		public float Life;

		public float Size;
	}

	private PressureValve V => Game.Valve;

	/// <summary>Screen angle of a pressure value: the scale runs from bottom left (0 bar) clockwise to bottom right.</summary>
	private static float Angle(float bar) => Mathf.DegToRad(135f + 270f * Mathf.Clamp(bar, 0f, MaxBar) / MaxBar);

	private static Vector2 OnDial(float bar, float radius) => Dial + new Vector2(Mathf.Cos(Angle(bar)), Mathf.Sin(Angle(bar))) * radius;

	/// <summary>A big cloud of steam from the dial and the nozzle.</summary>
	public void Burst()
	{
		for (int i = 0; i < 36; i++)
		{
			Vector2 origin = i % 3 == 0 ? Nozzle : Dial + new Vector2(_rng.RandfRange(-60f, 60f), _rng.RandfRange(-60f, 60f));
			Spawn(origin, new Vector2(_rng.RandfRange(-90f, 90f), _rng.RandfRange(-140f, -20f)), _rng.RandfRange(18f, 34f), _rng.RandfRange(0.7f, 1.3f));
		}
	}

	private void Spawn(Vector2 position, Vector2 velocity, float size, float life)
	{
		_puffs.Add(new Puff { Position = position, Velocity = velocity, Size = size, Life = life });
	}

	public override void _Draw()
	{
		double now = Game.Clock;
		float dt = (float)Math.Clamp(now - _lastDraw, 0, 0.1);
		_lastDraw = now;
		Simulate(dt, now);
		Vector2 shake = Game.Shake.Next(dt);
		DrawSetTransform(shake);

		DrawPipes();
		DrawDial(now);
		DrawWheel(now);
		DrawSteam();
		if (Game.BurstFlash > 0f)
		{
			DrawRect(new Rect2(Vector2.Zero, Size), new Color(1f, 0.3f, 0.2f, 0.28f * Game.BurstFlash));
		}
		if (Game.DoneAt >= 0)
		{
			DrawResult(now);
		}
		DrawSetTransform(Vector2.Zero);
	}

	private void Simulate(float dt, double now)
	{
		// Sprung needle: follows the pressure with a little overshoot, trembles in the danger zone.
		float target = V.Pressure + (V.Danger ? _rng.RandfRange(-1.5f, 1.5f) : 0f) + (V.SurgeWarning ? Mathf.Sin((float)now * 60f) * 0.8f : 0f);
		_needleVelocity += ((target - _needle) * 140f - _needleVelocity * 15f) * dt;
		_needle += _needleVelocity * dt;
		// The hand wheel turns with the valve: about three quarters of a turn from closed to fully open, and back.
		_wheelAngle = V.Opening * Mathf.Tau * 0.75f;
		// Steam from the nozzle while the valve is open.
		_spawn += V.Opening * dt * 38f;
		while (_spawn >= 1f)
		{
			_spawn -= 1f;
			Spawn(Nozzle + new Vector2(_rng.RandfRange(-4f, 4f), 0f), new Vector2(_rng.RandfRange(10f, 45f), _rng.RandfRange(-120f, -70f) * (0.6f + 0.6f * V.Opening)), _rng.RandfRange(6f, 11f), _rng.RandfRange(0.6f, 1.0f));
		}
		for (int i = _puffs.Count - 1; i >= 0; i--)
		{
			Puff p = _puffs[i];
			p.Age += dt;
			p.Position += p.Velocity * dt;
			p.Velocity *= 1f - 1.6f * dt;
			p.Velocity.Y -= 25f * dt;
			if (p.Age >= p.Life)
			{
				_puffs.RemoveAt(i);
			}
		}
	}

	private void DrawPipes()
	{
		Color edge = new Color(0.07f, 0.09f, 0.11f), body = new Color(0.22f, 0.26f, 0.3f), shine = new Color(1f, 1f, 1f, 0.08f);
		// Dial → valve.
		Vector2 a = Dial + new Vector2(Radius - 4f, 30f), b = new Vector2(Wheel.X, Dial.Y + 30f);
		DrawLine(a, b, edge, 26f);
		DrawLine(a, b, body, 22f);
		DrawLine(a - new Vector2(0f, 6f), b - new Vector2(0f, 6f), shine, 3f);
		// Valve → exhaust nozzle.
		Vector2 up = new Vector2(Wheel.X, Nozzle.Y + 8f);
		DrawLine(new Vector2(Wheel.X, Dial.Y + 42f), up, edge, 26f);
		DrawLine(new Vector2(Wheel.X, Dial.Y + 42f), up, body, 22f);
		DrawLine(new Vector2(Wheel.X - 6f, Dial.Y + 42f), up - new Vector2(6f, 0f), shine, 3f);
		// Flanges.
		foreach (float y in new[] { Nozzle.Y + 70f, Dial.Y - 40f })
		{
			DrawRect(new Rect2(Wheel.X - 19f, y - 5f, 38f, 10f), edge);
			DrawRect(new Rect2(Wheel.X - 17f, y - 4f, 34f, 8f), new Color(0.3f, 0.35f, 0.4f));
		}
		// Nozzle.
		DrawRect(new Rect2(Nozzle.X - 16f, Nozzle.Y - 2f, 32f, 14f), edge);
		DrawRect(new Rect2(Nozzle.X - 14f, Nozzle.Y, 28f, 10f), new Color(0.32f, 0.36f, 0.4f));
	}

	private void DrawDial(double now)
	{
		Font font = GetThemeFont("font", "Label");
		// Progress ring around the bezel.
		DrawArc(Dial, Radius + 12f, 0f, Mathf.Tau, 96, new Color(1f, 1f, 1f, 0.06f), 8f);
		float progress = (float)V.Progress;
		if (progress > 0f)
		{
			DrawArc(Dial, Radius + 12f, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * progress, 96, new Color(0.4f, 1f, 0.6f, 0.25f), 14f);
			DrawArc(Dial, Radius + 12f, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * progress, 96, new Color(0.45f, 1f, 0.62f), 7f);
		}
		// Bezel and face.
		DrawCircle(Dial, Radius + 3f, new Color(0.05f, 0.06f, 0.07f));
		DrawCircle(Dial, Radius, new Color(0.36f, 0.4f, 0.45f));
		DrawArc(Dial, Radius - 3f, Mathf.Pi * 1.05f, Mathf.Pi * 1.7f, 32, new Color(1f, 1f, 1f, 0.22f), 4f);
		DrawArc(Dial, Radius - 3f, Mathf.Pi * 0.1f, Mathf.Pi * 0.75f, 32, new Color(0f, 0f, 0f, 0.3f), 4f);
		DrawCircle(Dial, Radius - 10f, new Color(0.04f, 0.065f, 0.085f));

		// Danger band and the wandering green zone.
		float band = Radius - 26f;
		DrawArc(Dial, band, Angle(PressureValve.DangerFrom), Angle(MaxBar), 24, new Color(1f, 0.3f, 0.25f, 0.85f), 12f);
		bool inZone = V.InZone && Game.DoneAt < 0;
		float zoneGlow = inZone ? 0.75f + 0.25f * Mathf.Sin((float)now * 8f) : 0.55f;
		DrawArc(Dial, band, Angle(V.Zone), Angle(V.Zone + PressureValve.ZoneSize), 24, new Color(0.35f, 1f, 0.55f, 0.25f * zoneGlow), 22f);
		DrawArc(Dial, band, Angle(V.Zone), Angle(V.Zone + PressureValve.ZoneSize), 24, new Color(0.4f, 1f, 0.6f, zoneGlow), 12f);

		// Scale: a line every 5 bar, numbers every 20.
		for (int bar = 0; bar <= (int)MaxBar; bar += 5)
		{
			bool major = bar % 10 == 0;
			Color tick = bar >= PressureValve.DangerFrom ? new Color(1f, 0.55f, 0.45f) : new Color(0.75f, 0.85f, 0.9f, major ? 0.9f : 0.45f);
			DrawLine(OnDial(bar, Radius - 14f), OnDial(bar, Radius - (major ? 34f : 24f)), tick, major ? 2.5f : 1.2f);
			if (bar % 20 == 0)
			{
				Vector2 p = OnDial(bar, Radius - 52f);
				DrawString(font, p + new Vector2(-20f, 6f), bar.ToString(), HorizontalAlignment.Center, 40f, 14, new Color(0.8f, 0.9f, 0.95f));
			}
		}
		DrawString(font, Dial + new Vector2(-40f, -38f), "BAR", HorizontalAlignment.Center, 80f, 11, new Color(0.6f, 0.72f, 0.78f));

		// Digital readout.
		Rect2 readout = new Rect2(Dial + new Vector2(-44f, 44f), new Vector2(88f, 34f));
		DrawRect(readout, new Color(0.01f, 0.02f, 0.03f));
		DrawRect(readout, new Color(Holo.Line, 0.5f), false, 1f);
		Color digits = V.Danger ? new Color(1f, 0.45f, 0.38f) : inZone ? new Color(0.45f, 1f, 0.62f) : Holo.Accent;
		DrawString(font, readout.Position + new Vector2(0f, 25f), $"{Mathf.RoundToInt(V.Pressure)}", HorizontalAlignment.Center, readout.Size.X, 22, digits);
		DrawString(font, Dial + new Vector2(-60f, 100f), $"STABIL {Mathf.RoundToInt(progress * 100f)} %", HorizontalAlignment.Center, 120f, 11, new Color(0.45f, 1f, 0.62f, 0.85f));

		// Needle with shadow.
		float angle = Angle(_needle);
		Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
		Vector2 side = dir.Orthogonal();
		Vector2[] needle = { Dial + dir * (Radius - 22f), Dial + side * 5f - dir * 4f, Dial - dir * 26f + side * 3f, Dial - dir * 26f - side * 3f, Dial - side * 5f - dir * 4f };
		Vector2 shadowOffset = new Vector2(3f, 4f);
		Vector2[] shadow = Array.ConvertAll(needle, p => p + shadowOffset);
		DrawColoredPolygon(shadow, new Color(0f, 0f, 0f, 0.35f));
		DrawColoredPolygon(needle, new Color(0.95f, 0.32f, 0.22f));
		DrawLine(Dial, Dial + dir * (Radius - 26f), new Color(1f, 0.7f, 0.6f, 0.6f), 1f);
		DrawCircle(Dial, 12f, new Color(0.07f, 0.08f, 0.09f));
		DrawCircle(Dial, 9.5f, new Color(0.45f, 0.5f, 0.55f));
		DrawCircle(Dial - new Vector2(3f, 3f), 3.5f, new Color(1f, 1f, 1f, 0.35f));

		// Warning lamp in its own housing, top left: blinks amber before a surge, red in the danger zone.
		Vector2 lamp = new Vector2(34f, 30f);
		bool blink = V.SurgeWarning && Mathf.PosMod((float)now * 10f, 2f) < 1f;
		Color lampColor = V.Danger ? new Color(1f, 0.28f, 0.22f) : blink ? new Color(1f, 0.78f, 0.25f) : new Color(0.22f, 0.18f, 0.12f);
		DrawRect(new Rect2(lamp - new Vector2(18f, 18f), new Vector2(36f, 36f)), new Color(0.06f, 0.07f, 0.08f));
		DrawRect(new Rect2(lamp - new Vector2(18f, 18f), new Vector2(36f, 36f)), new Color(Holo.Line, 0.35f), false, 1f);
		if (V.Danger || blink)
		{
			DrawCircle(lamp, 24f, new Color(lampColor, 0.22f));
		}
		DrawCircle(lamp, 11f, new Color(0.03f, 0.03f, 0.04f));
		DrawCircle(lamp, 9f, lampColor);
		DrawCircle(lamp - new Vector2(3f, 3f), 2.6f, new Color(1f, 1f, 1f, 0.35f));
		string lampText = V.Danger ? "GEFAHR" : "DRUCKSTOSS";
		Color lampLabel = V.Danger || V.SurgeWarning ? lampColor : new Color(0.45f, 0.52f, 0.58f);
		DrawString(font, lamp + new Vector2(24f, 5f), lampText, HorizontalAlignment.Left, -1, 11, lampLabel);
	}

	private void DrawWheel(double now)
	{
		Font font = GetThemeFont("font", "Label");
		// Valve body behind the wheel.
		DrawRect(new Rect2(Wheel.X - 30f, Wheel.Y - 26f, 60f, 52f), new Color(0.07f, 0.09f, 0.11f));
		DrawRect(new Rect2(Wheel.X - 27f, Wheel.Y - 23f, 54f, 46f), new Color(0.27f, 0.31f, 0.35f));
		float open = V.Opening;
		Color rim = new Color(0.78f, 0.2f, 0.16f).Lerp(new Color(0.95f, 0.35f, 0.25f), open);
		const float r = 62f;
		DrawCircle(Wheel + new Vector2(4f, 6f), r + 4f, new Color(0f, 0f, 0f, 0.25f));
		for (int i = 0; i < 5; i++)
		{
			float a = _wheelAngle + i * Mathf.Tau / 5f;
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawLine(Wheel + d * 10f, Wheel + d * (r - 4f), new Color(0.1f, 0.05f, 0.04f), 10f);
			DrawLine(Wheel + d * 10f, Wheel + d * (r - 4f), rim.Darkened(0.15f), 7f);
		}
		DrawArc(Wheel, r, 0f, Mathf.Tau, 48, new Color(0.1f, 0.05f, 0.04f), 16f);
		DrawArc(Wheel, r, 0f, Mathf.Tau, 48, rim, 12f);
		DrawArc(Wheel, r + 2f, Mathf.Pi * 1.1f, Mathf.Pi * 1.6f, 16, new Color(1f, 1f, 1f, 0.25f), 3f);
		// Grips on the rim.
		for (int i = 0; i < 10; i++)
		{
			float a = _wheelAngle + i * Mathf.Tau / 10f + 0.31f;
			DrawCircle(Wheel + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, 3f, rim.Darkened(0.35f));
		}
		DrawCircle(Wheel, 14f, new Color(0.1f, 0.05f, 0.04f));
		DrawCircle(Wheel, 11f, new Color(0.55f, 0.58f, 0.62f));
		DrawCircle(Wheel - new Vector2(3f, 3f), 4f, new Color(1f, 1f, 1f, 0.3f));
		string state = open > 0.95f ? "VENTIL AUF" : open > 0.02f ? "ÖFFNET …" : "VENTIL ZU";
		Color stateColor = open > 0.02f ? Holo.Accent : new Color(0.55f, 0.62f, 0.68f);
		DrawString(font, Wheel + new Vector2(-80f, r + 30f), state, HorizontalAlignment.Center, 160f, 13, stateColor);
		DrawString(font, Wheel + new Vector2(-80f, r + 48f), "halten: Leertaste / Maus", HorizontalAlignment.Center, 160f, 11, Holo.TextDim);
	}

	private void DrawSteam()
	{
		foreach (Puff p in _puffs)
		{
			float t = p.Age / p.Life;
			float size = p.Size * (1f + 1.8f * t);
			float alpha = (1f - t) * (1f - t) * 0.45f;
			DrawCircle(p.Position, size, new Color(0.88f, 0.94f, 0.97f, alpha));
			DrawCircle(p.Position + new Vector2(-size * 0.25f, -size * 0.25f), size * 0.5f, new Color(1f, 1f, 1f, alpha * 0.6f));
		}
	}

	private void DrawResult(double now)
	{
		float t = (float)(now - Game.DoneAt);
		float fade = Mathf.Clamp((t - 0.3f) * 3f, 0f, 1f);
		if (fade <= 0f)
		{
			return;
		}
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.03f, 0.04f, 0.7f * fade));
		Font font = GetThemeFont("font", "Label");
		Vector2 c = Size / 2f;
		DrawString(font, new Vector2(0f, c.Y - 34f), "DRUCK STABIL", HorizontalAlignment.Center, Size.X, 26, new Color(0.45f, 1f, 0.62f, fade));
		MinigameShell.DrawStars(this, c + new Vector2(0f, 18f), V.Stars, Mathf.Clamp((t - 0.5f) * 1.6f, 0f, 1f), 18f);
		double used = PressureValve.TimeLimit - V.TimeLeft;
		DrawString(font, new Vector2(0f, c.Y + 68f), $"{used:0} s  ·  Dampfstöße {V.Bursts}", HorizontalAlignment.Center, Size.X, 13, new Color(Holo.TextDim, fade));
	}
}
