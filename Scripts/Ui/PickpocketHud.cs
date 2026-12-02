using System.Linq;
using Godot;

/// <summary>
/// Pickpocketing a guest (phase 5): small holo panel with the grip and the guest's suspicion. Hold Q to reach into
/// the pocket, let go when the guest turns around. The rules (phases, speeds, loot, "caught") are in the backend
/// (<see cref="GuestSimulation"/>, <see cref="PickpocketAttempt"/>); this panel only reads the key and shows the state.
/// The layout lives in Scenes/Ui/PickpocketHud.tscn. The game is not paused: the tavern keeps living around you.
/// </summary>
public partial class PickpocketHud : CanvasLayer
{
	private const float MaxDistance = 110f;

	/// <summary>Other guests this close count as witnesses.</summary>
	private const float WitnessRadius = 230f;

	/// <summary>A Sternenwacht guest this close makes everyone more careful.</summary>
	private const float WatchRadius = 320f;

	private static PickpocketHud _instance;

	[Export] private Control _root;

	[Export] private Label _title;

	[Export] private ProgressBar _grip;

	[Export] private ProgressBar _suspicion;

	[Export] private Label _status;

	[Export] private Label _hint;

	private Guest _guest;

	private PickpocketAttempt _attempt;

	private string _lastWhisper = "";

	private string _defaultHint;

	public static bool IsOpen { get; private set; }

	/// <summary>Starts an attempt on this guest (loads the panel on first use).</summary>
	public static void Start(Guest guest)
	{
		if (_instance == null || !IsInstanceValid(_instance))
		{
			PickpocketHud hud = GD.Load<PackedScene>("res://Scenes/Ui/PickpocketHud.tscn").Instantiate<PickpocketHud>();
			guest.GetTree().CurrentScene.AddChild(hud);
		}
		_instance.Begin(guest);
	}

	private PocketView _view;

	private double _rustleIn;

	private bool _wasHolding;

	private PickpocketPhase _lastPhase;

	public override void _Ready()
	{
		_instance = this;
		_defaultHint = _hint.Text;
		_root.Visible = false;
		// The drawn scene (guest's head, pocket and hand, suspicion eye) replaces the two plain bars.
		Node column = _grip.GetParent();
		foreach (string bar in new[] { "GripLabel", "Grip", "SuspicionLabel", "Suspicion" })
		{
			if (column.GetNodeOrNull<Control>(bar) is Control control)
			{
				control.Visible = false;
			}
		}
		_view = new PocketView { CustomMinimumSize = new Vector2(392f, 150f), MouseFilter = Control.MouseFilterEnum.Ignore };
		column.AddChild(_view);
		column.MoveChild(_view, _title.GetIndex() + 1);
	}

	public override void _ExitTree()
	{
		if (_instance == this)
		{
			_instance = null;
		}
		if (IsOpen)
		{
			IsOpen = false;
			SetPlayerFree(true);
		}
	}

	private void Begin(Guest guest)
	{
		if (IsOpen)
		{
			return;
		}
		(int witnesses, bool watch) = Surroundings(guest);
		PickpocketAttempt attempt = StarCafeGame.Current.Guests.BeginPickpocket(guest.Model, witnesses, watch);
		if (attempt == null)
		{
			return;
		}
		_guest = guest;
		_attempt = attempt;
		_lastWhisper = "";
		_wasHolding = false;
		_lastPhase = PickpocketPhase.Calm;
		_view.Reset(guest.Faction);
		_hint.Text = _defaultHint;
		_hint.AddThemeColorOverride("font_color", new Color(0.55f, 0.68f, 0.74f));
		_title.Text = "TASCHENDIEBSTAHL  ·  " + guest.DisplayName.ToUpperInvariant()
			+ (witnesses > 0 ? $"  ·  {witnesses} ZEUGE{(witnesses > 1 ? "N" : "")}" : "") + (watch ? "  ·  STERNENWACHT IN DER NÄHE" : "");
		IsOpen = true;
		_root.Visible = true;
		SetPlayerFree(false);
	}

	/// <summary>Other guests close to the target, and whether one of them is from the Sternenwacht.</summary>
	private static (int Witnesses, bool Watch) Surroundings(Guest target)
	{
		int witnesses = 0;
		bool watch = false;
		foreach (Guest other in target.GetParent().GetChildren().OfType<Guest>())
		{
			if (other == target || other.Current == GuestState.Leaving)
			{
				continue;
			}
			float distance = other.GlobalPosition.DistanceTo(target.GlobalPosition);
			if (distance < WitnessRadius)
			{
				witnesses++;
			}
			if (distance < WatchRadius && other.Faction == "Sternenwacht")
			{
				watch = true;
			}
		}
		return (witnesses, watch);
	}

	public override void _Process(double delta)
	{
		if (!IsOpen)
		{
			return;
		}
		Player player = GetTree().GetFirstNodeInGroup("Player") as Player;
		bool gone = _guest == null || !IsInstanceValid(_guest) || _guest.Current == GuestState.Leaving;
		if (gone || player == null || player.GlobalPosition.DistanceTo(_guest.GlobalPosition) > MaxDistance || GetTree().Paused)
		{
			StarCafeGame.Current.Guests.AbortPickpocket(_attempt);
			Finish();
			return;
		}
		bool holding = Input.IsActionPressed("pickpocket");
		StarCafeGame.Current.Guests.UpdatePickpocket(_attempt, delta, holding);
		_grip.Value = _attempt.Progress;
		_suspicion.Value = _attempt.Suspicion;
		_view.Show((float)_attempt.Progress, (float)_attempt.Suspicion, _attempt.Phase, holding, delta);
		PlaySounds(holding, delta);
		switch (_attempt.Phase)
		{
		case PickpocketPhase.Turning:
			_status.Text = "⚠ dreht sich um – loslassen!";
			_status.AddThemeColorOverride("font_color", Holo.Strong);
			break;
		case PickpocketPhase.Looking:
			_status.Text = holding ? "◉ SCHAUT HER – LOSLASSEN!" : "◉ schaut her … warten";
			_status.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.4f));
			break;
		default:
			_status.Text = holding ? "Finger in der Tasche …" : "Ruhig – jetzt zugreifen (Q halten)";
			_status.AddThemeColorOverride("font_color", Holo.Accent);
			break;
		}
		_guest.ShowAlert(_attempt.Phase);
		if (!string.IsNullOrEmpty(_attempt.Whisper) && _attempt.Whisper != _lastWhisper)
		{
			// Floki keeps watch over the headset.
			_lastWhisper = _attempt.Whisper;
			_hint.Text = "*Floki: " + _attempt.Whisper + "*";
			_hint.AddThemeColorOverride("font_color", Holo.Accent);
			VoiceQueue.Clear();
			VoiceQueue.Enqueue(FlokiAdvisor.Name, _attempt.Whisper);
		}
		else if (string.IsNullOrEmpty(_attempt.Whisper) && _lastWhisper != "")
		{
			_lastWhisper = "";
			_hint.Text = _defaultHint;
			_hint.AddThemeColorOverride("font_color", new Color(0.55f, 0.68f, 0.74f));
		}
		if (_attempt.Done)
		{
			Finish();
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (IsOpen && @event.IsActionPressed("ui_cancel"))
		{
			StarCafeGame.Current.Guests.AbortPickpocket(_attempt);
			Finish();
			GetViewport().SetInputAsHandled();
		}
	}

	private void Finish()
	{
		IsOpen = false;
		_root.Visible = false;
		SetPlayerFree(true);
		if (_guest != null && IsInstanceValid(_guest))
		{
			_guest.ShowAlert(null);
		}
		PickpocketResult result = _attempt?.Result;
		_attempt = null;
		if (result == null)
		{
			return; // aborted: nothing happened
		}
		if (result.Success)
		{
			InventoryHud.Toast(result.Message, Holo.Accent);
			MinigameSfx.Play(this, "coins", 0.8f);
			return;
		}
		InventoryHud.Toast(result.Message, new Color(1f, 0.5f, 0.45f));
		BarSfx.Play(this, BarSfx.Kind.Buzz, 0.8f);
		if (GetTree().GetFirstNodeInGroup("Player") is Player player && player.Camera != null)
		{
			CombatFx.Shake(player.Camera, 6f, 6);
		}
		if (result.CaughtEvent != null)
		{
			EventPanel.ShowCaught(result.CaughtEvent);
		}
	}

	/// <summary>Cloth rustles while the fingers work, a soft slip when letting go, a little alert when the guest turns.</summary>
	private void PlaySounds(bool holding, double delta)
	{
		if (holding)
		{
			_rustleIn -= delta;
			if (_rustleIn <= 0)
			{
				MinigameSfx.Play(this, "pocket_rustle", _attempt.Phase == PickpocketPhase.Calm ? 0.45f : 0.7f);
				_rustleIn = 0.38 + GD.Randf() * 0.2;
			}
		}
		else if (_wasHolding)
		{
			MinigameSfx.Play(this, "letgo", 0.4f);
			_rustleIn = 0;
		}
		if (_attempt.Phase != _lastPhase && _attempt.Phase == PickpocketPhase.Turning)
		{
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.5f, 0.7f);
		}
		_wasHolding = holding;
		_lastPhase = _attempt.Phase;
	}

	private void SetPlayerFree(bool free)
	{
		if (GetTree()?.GetFirstNodeInGroup("Player") is Player player)
		{
			player.CanMove = free;
		}
	}
}

/// <summary>
/// The drawn pickpocket scene: the guest's head (turned away, turning, looking straight at you), the coat pocket with
/// the Wirt's hand going in as the grip grows, coins glinting at the bottom, and an eye that opens with the suspicion.
/// Everything eases smoothly so the turning head is a readable warning, not a jump scare.
/// </summary>
public partial class PocketView : Control
{
	private float _grip, _suspicion, _turn, _turnTarget, _shake;

	private bool _holding;

	private PickpocketPhase _phase;

	private double _clock;

	private Color _coat = new Color(0.26f, 0.3f, 0.38f);

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	public void Reset(string faction)
	{
		_grip = _suspicion = _turn = _turnTarget = 0f;
		// The coat takes a hint of the guest's faction colour.
		_coat = faction switch
		{
			"Imperium" => new Color(0.3f, 0.32f, 0.4f),
			"Rebellen" => new Color(0.38f, 0.3f, 0.24f),
			"Silberkiel" => new Color(0.32f, 0.36f, 0.42f),
			"GraueHaende" => new Color(0.28f, 0.28f, 0.3f),
			"Sternenwacht" => new Color(0.22f, 0.3f, 0.42f),
			"Funkenwerkstatt" => new Color(0.4f, 0.32f, 0.22f),
			"Weitwanderer" => new Color(0.36f, 0.32f, 0.26f),
			"Soeldner" => new Color(0.3f, 0.3f, 0.24f),
			_ => new Color(0.3f, 0.32f, 0.36f),
		};
	}

	public void Show(float grip, float suspicion, PickpocketPhase phase, bool holding, double delta)
	{
		float dt = (float)delta;
		_clock += delta;
		_grip = Mathf.Lerp(_grip, grip, 1f - Mathf.Exp(-14f * dt));
		_suspicion = Mathf.Lerp(_suspicion, suspicion, 1f - Mathf.Exp(-10f * dt));
		_turnTarget = phase switch { PickpocketPhase.Turning => 0.55f, PickpocketPhase.Looking => 1f, _ => 0f };
		_turn = Mathf.Lerp(_turn, _turnTarget, 1f - Mathf.Exp(-(phase == PickpocketPhase.Calm ? 5f : 9f) * dt));
		// The hand trembles when it is still in the pocket while the guest turns.
		_shake = holding && phase != PickpocketPhase.Calm ? 1f : Mathf.MoveToward(_shake, 0f, dt * 4f);
		_holding = holding;
		_phase = phase;
		QueueRedraw();
	}

	public override void _Draw()
	{
		Font font = GetThemeFont("font", "Label");
		DrawGuest(new Vector2(70f, 78f), font);
		DrawPocket(new Rect2(160f, 18f, 130f, 118f), font);
		DrawEye(new Vector2(345f, 62f), font);
	}

	/// <summary>Head and shoulders: back of the head when calm, the face slides round as the guest turns.</summary>
	private void DrawGuest(Vector2 c, Font font)
	{
		Color skin = new Color(0.78f, 0.66f, 0.56f);
		Color hair = new Color(0.22f, 0.18f, 0.16f);
		// Shoulders in the coat.
		Vector2[] shoulders = { c + new Vector2(-52f, 62f), c + new Vector2(-40f, 26f), c + new Vector2(40f, 26f), c + new Vector2(52f, 62f) };
		DrawColoredPolygon(shoulders, _coat);
		DrawLine(c + new Vector2(0f, 28f), c + new Vector2(0f, 62f), _coat.Darkened(0.3f), 2f);
		// Head: hair covers it while turned away; the face shows more the further the guest turns.
		DrawCircle(c, 30f, hair);
		float face = _turn;
		if (face > 0.02f)
		{
			// Face disc slides in from the right side.
			Vector2 faceCenter = c + new Vector2(18f * (1f - face), 2f);
			DrawCircle(faceCenter, 26f * Mathf.Lerp(0.55f, 1f, face), skin);
			DrawArc(c, 30f, Mathf.Pi * 1.05f, Mathf.Pi * 1.95f, 20, hair, 9f);
			float eyeOpen = Mathf.Clamp((face - 0.3f) / 0.7f, 0f, 1f);
			Color eye = _phase == PickpocketPhase.Looking ? new Color(0.85f, 0.2f, 0.15f) : new Color(0.15f, 0.12f, 0.1f);
			foreach (float side in face > 0.7f ? new[] { -1f, 1f } : new[] { 1f })
			{
				Vector2 e = faceCenter + new Vector2(side * 9f * face, -3f);
				DrawCircle(e, 4.5f, Colors.White);
				DrawCircle(e + new Vector2(-2f * (1f - face), 0f), 2.4f * Mathf.Max(0.4f, eyeOpen), eye);
			}
			if (_phase == PickpocketPhase.Looking)
			{
				// Frown and glare lines.
				DrawLine(faceCenter + new Vector2(-14f, -11f), faceCenter + new Vector2(-4f, -8f), hair, 2.5f);
				DrawLine(faceCenter + new Vector2(14f, -11f), faceCenter + new Vector2(4f, -8f), hair, 2.5f);
				for (int i = 0; i < 3; i++)
				{
					float a = -Mathf.Pi / 2f + (i - 1) * 0.5f;
					Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
					DrawLine(c + d * 38f, c + d * 46f, new Color(1f, 0.4f, 0.35f), 2f);
				}
			}
		}
		else
		{
			// Relaxed: a little "zz" of contentment and the ear.
			DrawCircle(c + new Vector2(27f, 4f), 5f, skin.Darkened(0.1f));
			float bob = Mathf.Sin((float)_clock * 2f) * 2f;
			DrawString(font, c + new Vector2(30f, -30f + bob), "♪", HorizontalAlignment.Left, -1, 14, new Color(Holo.Accent, 0.7f));
		}
		if (_phase == PickpocketPhase.Turning)
		{
			float pulse = 0.7f + 0.3f * Mathf.Sin((float)_clock * 10f);
			DrawString(font, c + new Vector2(-8f, -38f), "?", HorizontalAlignment.Left, -1, 22, new Color(Holo.Strong, pulse));
		}
		string label = _phase switch { PickpocketPhase.Looking => "SCHAUT HER", PickpocketPhase.Turning => "DREHT SICH …", _ => "ABGELENKT" };
		Color labelColor = _phase switch { PickpocketPhase.Looking => new Color(1f, 0.45f, 0.4f), PickpocketPhase.Turning => Holo.Strong, _ => Holo.Accent };
		DrawString(font, new Vector2(c.X - 70f, 150f), label, HorizontalAlignment.Center, 140f, 11, labelColor);
	}

	/// <summary>The coat pocket from the side: the hand goes in with the grip, coins glint at the bottom.</summary>
	private void DrawPocket(Rect2 area, Font font)
	{
		// Coat fabric (a fine twill) and the pocket with stitching.
		DrawRect(area, _coat.Darkened(0.1f));
		for (float d = -area.Size.Y; d < area.Size.X; d += 6f)
		{
			Vector2 a = new Vector2(area.Position.X + Mathf.Max(0f, d), area.Position.Y + Mathf.Max(0f, -d));
			Vector2 b = new Vector2(area.Position.X + Mathf.Min(area.Size.X, d + area.Size.Y), area.Position.Y + Mathf.Min(area.Size.Y, area.Size.X - d));
			DrawLine(a, b, new Color(1f, 1f, 1f, 0.035f), 1f);
		}
		Rect2 pocket = new Rect2(area.Position.X + 18f, area.Position.Y + 34f, area.Size.X - 36f, area.Size.Y - 44f);
		DrawRect(pocket, _coat.Darkened(0.35f));
		DrawRect(new Rect2(pocket.Position, new Vector2(pocket.Size.X, 6f)), _coat.Lightened(0.08f));
		for (float x = pocket.Position.X + 4f; x < pocket.End.X - 4f; x += 8f)
		{
			DrawLine(new Vector2(x, pocket.End.Y - 3f), new Vector2(x + 4f, pocket.End.Y - 3f), new Color(1f, 0.9f, 0.7f, 0.35f), 1f);
			DrawLine(new Vector2(x, pocket.Position.Y + 9f), new Vector2(x + 4f, pocket.Position.Y + 9f), new Color(1f, 0.9f, 0.7f, 0.25f), 1f);
		}
		// Loot at the bottom: a purse with a coin that glints.
		Vector2 loot = new Vector2(pocket.GetCenter().X + 8f, pocket.End.Y - 14f);
		DrawCircle(loot, 9f, new Color(0.55f, 0.38f, 0.2f));
		DrawCircle(loot + new Vector2(-10f, 3f), 5f, new Color(0.95f, 0.78f, 0.3f));
		float glint = Mathf.Max(0f, Mathf.Sin((float)_clock * 3f)) * 0.8f;
		DrawLine(loot + new Vector2(-13f, 0f), loot + new Vector2(-7f, 6f), new Color(1f, 1f, 0.9f, glint), 1.2f);

		// The hand: a glove coming down from above, deeper with the grip.
		Vector2 shake = _shake > 0f ? new Vector2(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f)) * 1.6f * _shake : Vector2.Zero;
		float depth = Mathf.Lerp(area.Position.Y + 8f, loot.Y - 20f, _grip);
		Vector2 wrist = new Vector2(loot.X - 6f, depth) + shake;
		Color hand = new Color(0.86f, 0.7f, 0.58f);
		Color outline = new Color(0.25f, 0.16f, 0.12f);
		// Sleeve (the Wirt's dark red jacket) from the top edge down to the wrist.
		DrawLine(new Vector2(wrist.X, area.Position.Y), wrist, outline, 17f);
		DrawLine(new Vector2(wrist.X, area.Position.Y), wrist, new Color(0.5f, 0.2f, 0.18f), 14f);
		DrawLine(wrist + new Vector2(-8f, 0f), wrist + new Vector2(8f, 0f), new Color(0.85f, 0.8f, 0.7f), 3f); // cuff
		// Palm and three fingers, curled a little while grabbing.
		DrawCircle(wrist + new Vector2(0f, 9f), 9.5f, outline);
		DrawCircle(wrist + new Vector2(0f, 9f), 8f, hand);
		for (int i = 0; i < 3; i++)
		{
			Vector2 from = wrist + new Vector2(-5f + i * 5f, 13f);
			Vector2 to = from + new Vector2(_holding ? 1.5f : 0f, _holding ? 9f : 11f);
			DrawLine(from, to, outline, 5f);
			DrawLine(from, to, hand, 3.4f);
		}
		// The pocket's front edge goes over the hand.
		DrawRect(new Rect2(pocket.Position.X, pocket.Position.Y + 9f, pocket.Size.X, 4f), _coat.Darkened(0.2f));
		DrawRect(area, new Color(Holo.Line, 0.4f), false, 1f);
		DrawString(font, new Vector2(area.Position.X, area.End.Y + 14f), $"GRIFF {Mathf.RoundToInt(_grip * 100f)} %", HorizontalAlignment.Center, area.Size.X, 11, Holo.Accent);
	}

	/// <summary>Suspicion as an eye that opens and a red bar below it.</summary>
	private void DrawEye(Vector2 c, Font font)
	{
		float open = Mathf.Clamp(_suspicion, 0f, 1f);
		Color red = new Color(1f, 0.4f, 0.35f);
		Color line = Holo.TextDim.Lerp(red, open);
		float h = 3f + 15f * open;
		Vector2[] upper = new Vector2[13], lower = new Vector2[13];
		for (int i = 0; i <= 12; i++)
		{
			float t = i / 12f;
			float x = Mathf.Lerp(-26f, 26f, t);
			float y = Mathf.Sin(t * Mathf.Pi) * h;
			upper[i] = c + new Vector2(x, -y);
			lower[i] = c + new Vector2(x, y * 0.7f);
		}
		Vector2[] white = new Vector2[24];
		for (int i = 0; i < 12; i++)
		{
			white[i] = upper[i];
			white[12 + i] = lower[12 - i];
		}
		DrawColoredPolygon(white, new Color(0.95f, 0.95f, 0.92f, 0.15f + 0.75f * open));
		if (open > 0.15f)
		{
			DrawCircle(c, Mathf.Min(h * 0.75f, 9f), line);
			DrawCircle(c, Mathf.Min(h * 0.35f, 4f), Colors.Black);
		}
		DrawPolyline(upper, line, 2f);
		DrawPolyline(lower, line, 1.5f);
		Rect2 bar = new Rect2(c.X - 30f, c.Y + 34f, 60f, 6f);
		DrawRect(bar, new Color(0f, 0f, 0f, 0.5f));
		DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * open, bar.Size.Y)), red);
		DrawString(font, new Vector2(c.X - 50f, c.Y + 58f), "MISSTRAUEN", HorizontalAlignment.Center, 100f, 10, Holo.TextDim);
	}
}