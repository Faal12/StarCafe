using Godot;
using Godot.Collections;

public partial class Player : CharacterBody2D
{
	/// <summary>
	/// Size of the hand-drawn figure in the world (texture 108×156, the drawn figure 143 px of it): 1.1 = about 157 px,
	/// a grown man next to the tables and chairs of the tavern. The one knob for his size: the head and chest heights
	/// below, the shadow and everything shown above him follow it.
	/// </summary>
	public static float SpriteScale { get; set; } = 1.1f;

	private const string SpriteFolder = "res://Assets/Sprites/Player/";

	/// <summary>World height of the top of the head above the feet (the node origin), for things shown above him.</summary>
	public static float HeadTop => -146f * SpriteScale;

	/// <summary>World height of the chest above the feet: where punches start and enemies hit.</summary>
	public static float ChestHeight => -59f * SpriteScale;

	private const float StepsPerSecond = 4f;
	private const float StepBob = 3.5f;
	private const float LeanDegrees = 3f;
	private const float SwayDegrees = 2.2f;
	private const float BreathSeconds = 3.2f;
	private const float SettleSeconds = 0.18f;

	[Export] public float Speed = 220f;
	[Export] private Sprite2D _sprite;
	[Export] private Camera2D _camera;
	[Export] public float CameraSmoothing = 7f;
	[Export] private Texture2D _idleFront;
	[Export] private Texture2D _idleBack;
	[Export] private Array<Texture2D> _walkFrames = new();

	public bool CanMove = true;

	/// <summary>Last direction the player walked in (for attacks without a mouse).</summary>
	public Vector2 Facing { get; private set; } = Vector2.Down;

	public Camera2D Camera => _camera;

	/// <summary>Speed multiplier (e.g. while swinging a weapon).</summary>
	public float SpeedFactor { get; set; } = 1f;

	private Vector2 _knockback;

	private float _walkClock;
	private float _idleClock;
	private float _lean;
	private bool _turnsLeft;
	private float _settle;
	private bool _wasMoving;
	private bool _facesAway;
	private Sprite2D _shadow;

	// Walk cycles towards and away from the camera (player_walk_down_1…, player_walk_up_1…). Optional: without them
	// he shows the front or back view with a step bob and a sway.
	private readonly System.Collections.Generic.List<Texture2D> _walkDown = new();
	private readonly System.Collections.Generic.List<Texture2D> _walkUp = new();

	// The sideways cycle (player_walk_1…, facing right): as many frames as lie in the folder (currently six);
	// the frames set in the scene are only the fallback.
	private readonly System.Collections.Generic.List<Texture2D> _walkSide = new();

	private Sprite2D _blend;

	/// <summary>How far into a frame the next one starts to show (0…1), and how strongly it shows at the switch.</summary>
	private const float BlendFrom = 0.6f, BlendStrength = 0.5f;

	/// <summary>Seconds to reach full speed and to stop: a quick ease instead of a jump, so steps and lean start softly.</summary>
	private const float SpeedUpSeconds = 0.08f, SlowDownSeconds = 0.07f;

	private Vector2 _walkVelocity;

	private System.Collections.Generic.List<Texture2D> SideCycle
	{
		get
		{
			if (_walkSide.Count == 0)
			{
				_walkSide.AddRange(_walkFrames);
			}
			return _walkSide;
		}
	}

	public override void _Ready()
	{
		AddToGroup("Player");

		if (_sprite != null)
		{
			// The figure stands on the node origin: scaling, squashing and leaning all pivot at the feet.
			Texture2D texture = _sprite.Texture ?? _idleFront;
			float half = texture != null ? texture.GetHeight() / 2f : 78f;
			_sprite.Centered = true;
			_sprite.Offset = new Vector2(0f, -half);
			_sprite.Position = Vector2.Zero;
			_sprite.Scale = new Vector2(SpriteScale, SpriteScale);
			BuildShadow();

			// The next walk frame, faded in over the current one just before the switch (child of the figure, so it
			// shares position, size, lean and squash).
			_blend = new Sprite2D
			{
				Name = "NextFrame",
				Centered = true,
				Offset = _sprite.Offset,
				TextureFilter = _sprite.TextureFilter,
				Visible = false
			};
			_sprite.AddChild(_blend);
		}
		LoadFrames("player_walk_down_", _walkDown);
		LoadFrames("player_walk_up_", _walkUp);
		LoadFrames("player_walk_", _walkSide);

		if (_camera != null)
		{
			_camera.PositionSmoothingEnabled = true;
			_camera.PositionSmoothingSpeed = CameraSmoothing;
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		_knockback = _knockback.Lerp(Vector2.Zero, Mathf.Clamp((float)delta * 10f, 0f, 1f));
		if (!CanMove)
		{
			_walkVelocity = Vector2.Zero;
			Velocity = _knockback;
			MoveAndSlide();
			UpdateAnimation(Vector2.Zero, 0f, delta);
			return;
		}

		// WASD (actions in Project Settings → Input Map; physical keys, so it works on any keyboard layout).
		Vector2 direction = Input.GetVector("move_left", "move_right", "move_up", "move_down");
		if (direction != Vector2.Zero)
			Facing = direction.Normalized();

		// Shift: walk carefully (slower, steadier tray). Speed eases in and out over a few hundredths of a second.
		float pace = SpeedFactor * (Input.IsActionPressed("walk_careful") ? 0.55f : 1f);
		Vector2 target = direction * Speed * pace;
		float ease = (target == Vector2.Zero ? SlowDownSeconds : SpeedUpSeconds);
		_walkVelocity = _walkVelocity.MoveToward(target, Speed / ease * (float)delta);
		Velocity = _walkVelocity + _knockback;
		MoveAndSlide();

		UpdateAnimation(direction, pace, delta);
	}

	/// <summary>Pushes the player away (hit by a monster).</summary>
	public void Knock(Vector2 impulse) => _knockback += impulse;

	/// <summary>Moves the player instantly (elevator, fainting) and stops all motion.</summary>
	public void Teleport(Vector2 position)
	{
		GlobalPosition = position;
		_knockback = Vector2.Zero;
		_walkVelocity = Vector2.Zero;
		Velocity = Vector2.Zero;
		_camera?.ResetSmoothing();
	}

	// ---------- animation
	//
	// The hand-drawn walk frames face right; moving left mirrors them. Walking mostly up shows the back, mostly down the front, both with a
	// step bob and a little sway; sideways uses the walk cycle with a bob on every step and a lean into the walk.
	// Standing, he breathes slowly and keeps looking the way he last walked (back after walking up).
	// Only transform values change each tick; nothing is redrawn.

	private void UpdateAnimation(Vector2 direction, float pace, double delta)
	{
		if (_sprite == null)
			return;

		float dt = (float)delta;
		bool moving = direction != Vector2.Zero;
		bool up = moving && direction.Y < 0f && Mathf.Abs(direction.Y) > Mathf.Abs(direction.X);
		bool down = moving && direction.Y > 0f && Mathf.Abs(direction.Y) > Mathf.Abs(direction.X);
		bool side = moving && !up && !down;

		if (moving)
		{
			_facesAway = up;
		}
		if (Mathf.Abs(direction.X) > 0.01f)
		{
			_turnsLeft = direction.X < 0f;
		}

		// A short squash when he stops, as if his weight settles.
		if (_wasMoving && !moving)
		{
			_settle = SettleSeconds;
		}
		_wasMoving = moving;
		_settle = Mathf.Max(0f, _settle - dt);

		float bob = 0f;
		float squash = 0f;
		float targetLean = 0f;

		if (moving)
		{
			// The clock counts steps (two per walk cycle, whatever the number of frames). Faster steps when
			// running, slower when walking carefully with the tray.
			_walkClock += dt * StepsPerSecond * Mathf.Clamp(pace, 0.45f, 1.3f);
			_idleClock = 0f;
			// Up between the footfalls, a little squash on each contact.
			float step = Mathf.Abs(Mathf.Sin(_walkClock * Mathf.Pi));
			bob = step * StepBob;
			squash = (1f - step) * 0.035f;

			System.Collections.Generic.List<Texture2D> cycle = side ? SideCycle : up ? _walkUp : _walkDown;
			if (cycle.Count > 0)
			{
				float framesPerStep = cycle.Count / 2f;
				float position = _walkClock * framesPerStep;
				int frame = (int)position % cycle.Count;
				_sprite.Texture = cycle[frame];
				if (side)
				{
					// Sideways: the next frame fades in over the current one in the second half of each frame, so the
					// six drawings read as one fluid motion instead of a ticking switch.
					float into = position - Mathf.Floor(position);
					ShowNextFrame(cycle[(frame + 1) % cycle.Count], Mathf.SmoothStep(BlendFrom, 1f, into) * BlendStrength);
				}
				else
				{
					ShowNextFrame(null, 0f);
				}
				// Cycles of six frames or more draw the rise and fall themselves; the code only adds a hint.
				float drawn = cycle.Count >= 6 ? 0.25f : 1f;
				bob *= drawn;
				squash *= drawn;
				// Real walk frames: the legs move, so only a hint of sway towards and away from the camera.
				targetLean = side ? direction.X * LeanDegrees : Mathf.Sin(_walkClock * Mathf.Pi) * SwayDegrees * 0.35f;
			}
			else
			{
				_sprite.Texture = up ? _idleBack : _idleFront;
				targetLean = side ? direction.X * LeanDegrees : Mathf.Sin(_walkClock * Mathf.Pi) * SwayDegrees;
				ShowNextFrame(null, 0f);
			}
		}
		else
		{
			_walkClock = 0f;
			_idleClock += dt;
			_sprite.Texture = _facesAway ? _idleBack : _idleFront;
			ShowNextFrame(null, 0f);
		}

		// The lean follows softly, so starting, stopping and turning never jolt.
		_lean = Mathf.Lerp(_lean, targetLean, Mathf.Clamp(dt * 6f, 0f, 1f));

		// Breathing while standing: the chest rises a little, every few seconds.
		float breath = moving ? 0f : Mathf.Sin(_idleClock * Mathf.Tau / BreathSeconds) * 0.012f;
		float settle = _settle / SettleSeconds * 0.05f;

		// Sideways he faces where he walks (mirrored at once); front and back never mirror.
		float width = SpriteScale * (1f + squash * 0.6f + settle * 0.6f - breath * 0.5f);
		float height = SpriteScale * (1f - squash - settle + breath);
		_sprite.Scale = new Vector2(width, height);
		_sprite.FlipH = side && _turnsLeft;
		_sprite.Position = new Vector2(0f, -bob);
		_sprite.RotationDegrees = _lean;

		if (_shadow != null)
		{
			// The shadow stays on the floor and gets a little smaller and lighter when he is up in a step.
			float lift = bob / StepBob;
			_shadow.Scale = new Vector2(1f - lift * 0.12f, 1f - lift * 0.12f);
			_shadow.Modulate = new Color(1f, 1f, 1f, 1f - lift * 0.25f);
		}
	}

	/// <summary>The next walk frame over the current one, at the given opacity (null or 0 hides it).</summary>
	private void ShowNextFrame(Texture2D next, float alpha)
	{
		if (_blend == null)
		{
			return;
		}
		bool show = next != null && alpha > 0.01f;
		_blend.Visible = show;
		if (show)
		{
			_blend.Texture = next;
			_blend.FlipH = _sprite.FlipH;
			_blend.SelfModulate = new Color(1f, 1f, 1f, alpha);
		}
	}

	/// <summary>Loads prefix1.png, prefix2.png … from the sprite folder, as many as exist (up to 8).</summary>
	private static void LoadFrames(string prefix, System.Collections.Generic.List<Texture2D> into)
	{
		for (int i = 1; i <= 8; i++)
		{
			string path = SpriteFolder + prefix + i + ".png";
			if (!ResourceLoader.Exists(path))
			{
				break;
			}
			into.Add(GD.Load<Texture2D>(path));
		}
	}

	/// <summary>A soft oval shadow under the feet that grounds the figure on the floor (a gradient texture, drawn once).</summary>
	private void BuildShadow()
	{
		_shadow = new Sprite2D
		{
			Name = "Shadow",
			Texture = new GradientTexture2D
			{
				Gradient = new Gradient
				{
					Offsets = new[] { 0f, 0.55f, 1f },
					Colors = new[] { new Color(0f, 0f, 0f, 0.42f), new Color(0f, 0f, 0f, 0.22f), new Color(0f, 0f, 0f, 0f) }
				},
				Fill = GradientTexture2D.FillEnum.Radial,
				FillFrom = new Vector2(0.5f, 0.5f),
				FillTo = new Vector2(1f, 0.5f),
				Width = 64,
				Height = 64
			},
			// 64 px texture → about 75 × 26 px on the floor at the normal size.
			Offset = Vector2.Zero,
			Position = new Vector2(0f, -2f),
			ShowBehindParent = false
		};
		var holder = new Node2D { Name = "ShadowHolder", Scale = new Vector2(0.9f, 0.31f) * (SpriteScale / 0.85f) };
		holder.AddChild(_shadow);
		AddChild(holder);
		// Drawn before the figure.
		MoveChild(holder, _sprite.GetIndex());
	}
}
