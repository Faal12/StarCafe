using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Pickpocketing a guest (phase 5), frontend. Two stages on one holo dial:
/// <b>gather</b> – hold Q while the guest looks away, the ring fills with time; let go past the mark and the pocket opens.
/// <b>Loot</b> – the things in the pocket sit around the dial; each costs time (shown in red on the ring while pointing
/// at it). Click or press 1–9 to take, Q / Esc / click the middle to pull the hand out before the time runs out.
/// The rules are in the backend (<see cref="GuestSimulation"/>, <see cref="PickpocketAttempt"/>); this panel only reads
/// the keys and draws. The layout lives in Scenes/Ui/PickpocketHud.tscn. The game is not paused.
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

	private PocketDial _dial;

	private Control _frame;

	private double _rustleIn;

	private bool _wasHolding;

	private PickpocketPhase _lastPhase;

	private PickpocketStage _lastStage;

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

	public override void _Ready()
	{
		_instance = this;
		_defaultHint = _hint.Text;
		_root.Visible = false;
		// The drawn dial (guest's head, time ring with the pocket, suspicion eye) replaces the two plain bars.
		Node column = _grip.GetParent();
		foreach (string bar in new[] { "GripLabel", "Grip", "SuspicionLabel", "Suspicion" })
		{
			if (column.GetNodeOrNull<Control>(bar) is Control control)
			{
				control.Visible = false;
			}
		}
		_dial = new PocketDial { Hud = this, CustomMinimumSize = new Vector2(600f, 300f), MouseFilter = Control.MouseFilterEnum.Stop };
		column.AddChild(_dial);
		column.MoveChild(_dial, _title.GetIndex() + 1);
		_frame = column.GetParent() as Control;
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
		_lastStage = PickpocketStage.Gather;
		_dial.Reset(attempt, guest.Faction);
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
		// Centred at the bottom of the screen, above the hotbar.
		if (_frame != null)
		{
			Vector2 screen = _frame.GetViewportRect().Size;
			_frame.Position = new Vector2((screen.X - _frame.Size.X) / 2f, screen.Y - _frame.Size.Y - 86f);
		}
		bool holding = _attempt.Stage == PickpocketStage.Gather && Input.IsActionPressed("pickpocket");
		StarCafeGame.Current.Guests.UpdatePickpocket(_attempt, delta, holding);
		_dial.Tick(holding, delta);
		PlaySounds(holding, delta);
		ShowStatus(holding);
		_guest.ShowAlert(_attempt.Phase);
		ShowWhisper();
		if (_attempt.Done)
		{
			Finish();
		}
	}

	private void ShowStatus(bool holding)
	{
		if (_attempt.Stage == PickpocketStage.Loot)
		{
			(string text, Color color) = _attempt.Phase switch
			{
				PickpocketPhase.Looking => ("◉ Schaut her – die Zeit läuft schneller!", new Color(1f, 0.45f, 0.4f)),
				PickpocketPhase.Turning => ("⚠ Dreht sich wieder um – beeil dich", Holo.Strong),
				_ => ("Tasche offen: nimm, was die Zeit hergibt – dann raus (Q)", Holo.Accent),
			};
			_status.Text = text;
			_status.AddThemeColorOverride("font_color", color);
			return;
		}
		bool pastMark = _attempt.Bank >= PickpocketAttempt.MinBank;
		switch (_attempt.Phase)
		{
		case PickpocketPhase.Turning:
			_status.Text = pastMark ? "⚠ Dreht sich um – jetzt loslassen öffnet die Tasche" : "⚠ Dreht sich um – loslassen!";
			_status.AddThemeColorOverride("font_color", Holo.Strong);
			break;
		case PickpocketPhase.Looking:
			_status.Text = holding ? "◉ SCHAUT HER – LOSLASSEN!" : "◉ schaut her … warten";
			_status.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.4f));
			break;
		default:
			_status.Text = !holding ? "Ruhig – jetzt zugreifen (Q halten)"
				: pastMark ? "Genug Zeit – loslassen öffnet die Tasche, länger halten gibt mehr Zeit"
				: "Finger gleiten hinein … bis zur Marke halten";
			_status.AddThemeColorOverride("font_color", Holo.Accent);
			break;
		}
	}

	private void ShowWhisper()
	{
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
			_hint.Text = _attempt.Stage == PickpocketStage.Loot ? LootHint : _defaultHint;
			_hint.AddThemeColorOverride("font_color", new Color(0.55f, 0.68f, 0.74f));
		}
	}

	private const string LootHint = "Klick oder 1–9 = nehmen (kostet Zeit) · Q, Esc oder Mitte = Hand raus";

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!IsOpen)
		{
			return;
		}
		bool loot = _attempt.Stage == PickpocketStage.Loot;
		if (@event.IsActionPressed("ui_cancel"))
		{
			if (loot)
			{
				Leave();
			}
			else
			{
				StarCafeGame.Current.Guests.AbortPickpocket(_attempt);
				Finish();
			}
			GetViewport().SetInputAsHandled();
		}
		else if (loot && @event.IsActionPressed("pickpocket") && !@event.IsEcho())
		{
			Leave();
			GetViewport().SetInputAsHandled();
		}
		else if (loot && @event is InputEventKey { Pressed: true, Echo: false } key && key.PhysicalKeycode is >= Key.Key1 and <= Key.Key9)
		{
			Take((int)(key.PhysicalKeycode - Key.Key1));
			GetViewport().SetInputAsHandled();
		}
	}

	/// <summary>Takes a thing from the open pocket (from the dial or a number key).</summary>
	internal void Take(int index)
	{
		if (_attempt == null || _attempt.Stage != PickpocketStage.Loot)
		{
			return;
		}
		if (!StarCafeGame.Current.Guests.TakeFromPocket(_attempt, index))
		{
			return;
		}
		PocketSlot slot = _attempt.Pocket[index];
		_dial.Took(index);
		if (slot.Credits > 0)
		{
			MinigameSfx.Play(this, "coins", 0.55f, 1.1f);
		}
		else if (slot.ItemId != null)
		{
			MinigameSfx.Play(this, "pocket_rustle", 0.6f);
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.5f, 1.3f);
		}
		else
		{
			MinigameSfx.Play(this, "letgo", 0.5f, 0.8f); // empty inner pocket
		}
		if (_attempt.Done)
		{
			Finish();
		}
	}

	/// <summary>Pulls the hand out with what was taken.</summary>
	internal void Leave()
	{
		if (_attempt == null || _attempt.Stage != PickpocketStage.Loot)
		{
			return;
		}
		StarCafeGame.Current.Guests.LeavePocket(_attempt);
		MinigameSfx.Play(this, "letgo", 0.45f);
		Finish();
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
			if (result.Credits > 0 || result.Items.Count > 0)
			{
				MinigameSfx.Play(this, "coins", 0.8f);
			}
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
		else if (_wasHolding && _attempt.Stage == PickpocketStage.Gather)
		{
			MinigameSfx.Play(this, "letgo", 0.4f);
			_rustleIn = 0;
		}
		if (_attempt.Stage == PickpocketStage.Loot && _lastStage == PickpocketStage.Gather)
		{
			// The pocket opens.
			MinigameSfx.Play(this, "pocket_rustle", 0.8f, 0.85f);
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.5f, 1.5f);
			_hint.Text = LootHint;
		}
		if (_attempt.Phase != _lastPhase && _attempt.Phase == PickpocketPhase.Turning)
		{
			BarSfx.Play(this, BarSfx.Kind.Tick, 0.5f, 0.7f);
		}
		_wasHolding = holding;
		_lastPhase = _attempt.Phase;
		_lastStage = _attempt.Stage;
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
/// The pickpocket dial: the guest's head on the left (turned away, turning, looking at you), the time ring in the
/// middle and the suspicion eye on the right. Gathering fills the ring up to a mark; in the open pocket the things sit
/// around the ring as tokens, the ring runs down, and pointing at a token shows its cost in red on the ring.
/// </summary>
public partial class PocketDial : Control
{
	public PickpocketHud Hud;

	private static readonly Vector2 Dial = new Vector2(300f, 184f);

	private const float Ring = 92f;

	private const float TokenOrbit = 122f;

	private const float TokenRadius = 23f;

	private PickpocketAttempt _attempt;

	private float _bank, _suspicion, _turn, _shake, _open;

	private bool _holding;

	private double _clock;

	private int _hover = -1;

	private Color _coat = new Color(0.3f, 0.32f, 0.36f);

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	private readonly List<(Vector2 From, double At, string Text, Color Color)> _flights = new();

	public void Reset(PickpocketAttempt attempt, string faction)
	{
		_attempt = attempt;
		_bank = _suspicion = _turn = _shake = _open = 0f;
		_hover = -1;
		_flights.Clear();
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

	public void Tick(bool holding, double delta)
	{
		if (_attempt == null)
		{
			return;
		}
		float dt = (float)delta;
		_clock += delta;
		_holding = holding;
		_bank = Mathf.Lerp(_bank, (float)_attempt.Bank, 1f - Mathf.Exp(-16f * dt));
		_suspicion = Mathf.Lerp(_suspicion, (float)_attempt.Suspicion, 1f - Mathf.Exp(-10f * dt));
		float turnTarget = _attempt.Phase switch { PickpocketPhase.Turning => 0.55f, PickpocketPhase.Looking => 1f, _ => 0f };
		_turn = Mathf.Lerp(_turn, turnTarget, 1f - Mathf.Exp(-(_attempt.Phase == PickpocketPhase.Calm ? 5f : 9f) * dt));
		_shake = holding && _attempt.Phase != PickpocketPhase.Calm ? 1f : Mathf.MoveToward(_shake, 0f, dt * 4f);
		_open = Mathf.MoveToward(_open, _attempt.Stage == PickpocketStage.Loot ? 1f : 0f, dt * 4f);
		QueueRedraw();
	}

	/// <summary>A token was taken: it flies into the middle with its label.</summary>
	public void Took(int index)
	{
		PocketSlot slot = _attempt.Pocket[index];
		string text = slot.Credits > 0 ? $"+₡{slot.Credits}" : slot.ItemId != null ? slot.Label : "leer";
		Color color = slot.Credits > 0 ? Holo.Strong : slot.ItemId != null ? Holo.Accent : Holo.TextDim;
		_flights.Add((TokenPosition(index), _clock, text, color));
	}

	internal Vector2 TokenPosition(int index)
	{
		int count = Math.Max(1, _attempt.Pocket.Count);
		// Spread over the upper part of the ring, left to right.
		float spread = Mathf.DegToRad(Mathf.Min(220f, 62f * (count - 1)));
		float start = -Mathf.Pi / 2f - spread / 2f;
		float angle = count == 1 ? -Mathf.Pi / 2f : start + spread * index / (count - 1);
		float r = Mathf.Lerp(Ring - 10f, TokenOrbit, _open);
		return Dial + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
	}

	private int TokenAt(Vector2 position)
	{
		if (_attempt == null || _attempt.Stage != PickpocketStage.Loot)
		{
			return -1;
		}
		for (int i = 0; i < _attempt.Pocket.Count; i++)
		{
			if (!_attempt.Pocket[i].Taken && position.DistanceTo(TokenPosition(i)) <= TokenRadius + 4f)
			{
				return i;
			}
		}
		return -1;
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion)
		{
			_hover = TokenAt(motion.Position);
			bool overCenter = _attempt?.Stage == PickpocketStage.Loot && motion.Position.DistanceTo(Dial) < 40f;
			MouseDefaultCursorShape = _hover >= 0 || overCenter ? CursorShape.PointingHand : CursorShape.Arrow;
		}
		else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && _attempt?.Stage == PickpocketStage.Loot)
		{
			int token = TokenAt(click.Position);
			if (token >= 0)
			{
				Hud.Take(token);
				_hover = -1;
			}
			else if (click.Position.DistanceTo(Dial) < 40f)
			{
				Hud.Leave();
			}
			AcceptEvent();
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
		if (_attempt == null)
		{
			return;
		}
		Font font = GetThemeFont("font", "Label");
		DrawGuest(new Vector2(78f, 150f), font);
		DrawRing(font);
		DrawEye(new Vector2(530f, 150f), font);
		DrawFlights(font);
	}

	// ───────────── the time ring ─────────────

	private static float AngleOf(double seconds) => -Mathf.Pi / 2f + Mathf.Tau * (float)(seconds / PickpocketAttempt.MaxBank);

	private void DrawRing(Font font)
	{
		bool loot = _attempt.Stage == PickpocketStage.Loot;
		bool looking = _attempt.Phase == PickpocketPhase.Looking;
		Color accent = loot ? (looking ? new Color(1f, 0.45f, 0.38f) : Holo.Accent) : _bank >= PickpocketAttempt.MinBank ? new Color(0.45f, 1f, 0.62f) : Holo.Accent;
		// Face of the dial with fine ticks every half second.
		DrawCircle(Dial, Ring + 16f, new Color(0.02f, 0.04f, 0.06f, 0.92f));
		DrawArc(Dial, Ring + 16f, 0f, Mathf.Tau, 72, new Color(Holo.Line, 0.5f), 1.5f);
		for (int i = 0; i < 12; i++)
		{
			float a = AngleOf(i * 0.5);
			Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			bool whole = i % 2 == 0;
			DrawLine(Dial + d * (Ring + 9f), Dial + d * (Ring + (whole ? 15f : 12f)), new Color(Holo.Line, whole ? 0.8f : 0.4f), whole ? 2f : 1f);
		}
		DrawArc(Dial, Ring, 0f, Mathf.Tau, 72, new Color(1f, 1f, 1f, 0.07f), 12f);

		// The time: gathered (filling) or left (running down).
		float end = AngleOf(_bank);
		if (_bank > 0.01f)
		{
			DrawArc(Dial, Ring, -Mathf.Pi / 2f, end, 72, new Color(accent, 0.25f), 20f);
			DrawArc(Dial, Ring, -Mathf.Pi / 2f, end, 72, accent, 10f);
		}
		// Loot: the cost of the token under the mouse, in red at the end of the ring.
		if (loot && _hover >= 0 && _hover < _attempt.Pocket.Count)
		{
			double cost = _attempt.Pocket[_hover].Cost;
			float from = AngleOf(Math.Max(0, _bank - cost));
			bool fatal = cost >= _bank;
			Color red = new Color(1f, 0.3f, 0.25f, fatal ? 0.6f + 0.4f * Mathf.Sin((float)_clock * 14f) : 0.95f);
			DrawArc(Dial, Ring, fatal ? -Mathf.Pi / 2f : from, end, 32, red, 12f);
		}
		// The mark while gathering.
		if (!loot)
		{
			float m = AngleOf(PickpocketAttempt.MinBank);
			Vector2 d = new Vector2(Mathf.Cos(m), Mathf.Sin(m));
			bool reached = _bank >= PickpocketAttempt.MinBank;
			Color markColor = reached ? new Color(0.45f, 1f, 0.62f) : Holo.Strong;
			DrawLine(Dial + d * (Ring - 14f), Dial + d * (Ring + 18f), markColor, 3f);
			DrawColoredPolygon(new[] { Dial + d * (Ring + 26f), Dial + d * (Ring + 18f) + d.Orthogonal() * 5f, Dial + d * (Ring + 18f) - d.Orthogonal() * 5f }, markColor);
			DrawString(font, Dial + d * (Ring + 34f) + new Vector2(-4f, 4f), "ÖFFNEN", HorizontalAlignment.Left, -1, 10, markColor);
		}

		// Middle: the hand in the pocket while gathering, the "out" button in the pocket.
		if (!loot || _open < 1f)
		{
			DrawPocketHand(1f - _open, font);
		}
		if (loot)
		{
			DrawCircle(Dial, 38f, new Color(0.04f, 0.08f, 0.1f, _open));
			DrawArc(Dial, 38f, 0f, Mathf.Tau, 48, new Color(accent, 0.8f * _open), 2f);
			DrawString(font, Dial + new Vector2(-40f, -4f), "RAUS", HorizontalAlignment.Center, 80f, 15, new Color(Holo.Text, _open));
			DrawString(font, Dial + new Vector2(-40f, 14f), $"{_attempt.Bank:0.0} s", HorizontalAlignment.Center, 80f, 12, new Color(accent, _open));
			for (int i = 0; i < _attempt.Pocket.Count; i++)
			{
				DrawToken(i, font);
			}
		}
		else
		{
			DrawString(font, Dial + new Vector2(-50f, Ring - 34f), $"{_bank:0.0} s", HorizontalAlignment.Center, 100f, 13, accent);
		}
	}

	/// <summary>The hand sliding into the coat pocket, in the middle of the dial (fades out when the pocket opens).</summary>
	private void DrawPocketHand(float alpha, Font font)
	{
		Rect2 pocket = new Rect2(Dial + new Vector2(-38f, -18f), new Vector2(76f, 54f));
		DrawRect(pocket, new Color(_coat.Darkened(0.35f), alpha));
		DrawRect(new Rect2(pocket.Position, new Vector2(pocket.Size.X, 5f)), new Color(_coat.Lightened(0.1f), alpha));
		for (float x = pocket.Position.X + 4f; x < pocket.End.X - 4f; x += 7f)
		{
			DrawLine(new Vector2(x, pocket.End.Y - 3f), new Vector2(x + 3.5f, pocket.End.Y - 3f), new Color(1f, 0.9f, 0.7f, 0.35f * alpha), 1f);
		}
		DrawCircle(pocket.End - new Vector2(18f, 12f), 6f, new Color(0.95f, 0.78f, 0.3f, alpha));
		float grip = (float)(_bank / PickpocketAttempt.MaxBank);
		Vector2 shake = _shake > 0f ? new Vector2(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f)) * 1.5f * _shake : Vector2.Zero;
		Vector2 wrist = new Vector2(Dial.X - 4f, Mathf.Lerp(Dial.Y - 46f, Dial.Y + 4f, grip)) + shake;
		Color hand = new Color(0.86f, 0.7f, 0.58f, alpha), outline = new Color(0.25f, 0.16f, 0.12f, alpha);
		DrawLine(new Vector2(wrist.X, Dial.Y - 62f), wrist, outline, 15f);
		DrawLine(new Vector2(wrist.X, Dial.Y - 62f), wrist, new Color(0.5f, 0.2f, 0.18f, alpha), 12f);
		DrawCircle(wrist + new Vector2(0f, 8f), 8.5f, outline);
		DrawCircle(wrist + new Vector2(0f, 8f), 7f, hand);
		for (int i = 0; i < 3; i++)
		{
			Vector2 from = wrist + new Vector2(-4.5f + i * 4.5f, 12f);
			Vector2 to = from + new Vector2(0f, _holding ? 7f : 9f);
			DrawLine(from, to, outline, 4.5f);
			DrawLine(from, to, hand, 3f);
		}
		DrawRect(new Rect2(pocket.Position.X, pocket.Position.Y + 8f, pocket.Size.X, 4f), new Color(_coat.Darkened(0.2f), alpha));
	}

	/// <summary>One thing from the pocket: a round token with an icon, its cost and the number key.</summary>
	private void DrawToken(int index, Font font)
	{
		PocketSlot slot = _attempt.Pocket[index];
		Vector2 c = TokenPosition(index);
		float a = _open;
		bool hover = index == _hover;
		if (slot.Taken)
		{
			DrawArc(c, TokenRadius, 0f, Mathf.Tau, 32, new Color(1f, 1f, 1f, 0.12f * a), 1.5f);
			return;
		}
		bool affordable = slot.Cost < _attempt.Bank;
		Color rim = hover ? (affordable ? Holo.Strong : new Color(1f, 0.4f, 0.35f)) : new Color(Holo.Line, 0.8f);
		if (hover)
		{
			DrawCircle(c, TokenRadius + 7f, new Color(rim, 0.18f * a));
		}
		DrawCircle(c, TokenRadius, new Color(0.05f, 0.09f, 0.12f, 0.95f * a));
		DrawArc(c, TokenRadius, 0f, Mathf.Tau, 36, new Color(rim, a), hover ? 2.5f : 1.5f);
		DrawIcon(slot, c, a, font);
		// Cost under the token, number key above.
		Color costColor = affordable ? new Color(1f, 0.55f, 0.45f, a) : new Color(1f, 0.3f, 0.25f, a);
		DrawString(font, c + new Vector2(-30f, -TokenRadius - 5f), $"−{slot.Cost:0.0} s", HorizontalAlignment.Center, 60f, 11, costColor);
		DrawCircle(c + new Vector2(TokenRadius - 3f, -TokenRadius + 3f), 7.5f, new Color(0.02f, 0.04f, 0.06f, a));
		DrawString(font, c + new Vector2(TokenRadius - 10f, -TokenRadius + 7.5f), (index + 1).ToString(), HorizontalAlignment.Center, 14f, 10, new Color(Holo.Accent, a));
		if (hover)
		{
			string label = slot.Hidden ? "Verdecktes Fach" : slot.Credits > 0 ? $"{slot.Label} · ₡{slot.Credits}" : slot.Label;
			DrawString(font, c + new Vector2(-80f, -TokenRadius - 21f), label, HorizontalAlignment.Center, 160f, 12, new Color(Holo.Text, a));
		}
	}

	private void DrawIcon(PocketSlot slot, Vector2 c, float a, Font font)
	{
		if (slot.Hidden)
		{
			DrawString(font, c + new Vector2(-12f, 9f), "?", HorizontalAlignment.Center, 24f, 24, new Color(Holo.Strong, a));
			return;
		}
		switch (slot.Kind)
		{
		case "muenzen":
			for (int i = 0; i < 3; i++)
			{
				Vector2 p = c + new Vector2(-3f + i * 3f, 7f - i * 5f);
				DrawCircle(p, 8f, new Color(0.55f, 0.42f, 0.15f, a));
				DrawCircle(p, 6.5f, new Color(0.95f, 0.78f, 0.3f, a));
			}
			break;
		case "beutel":
			DrawCircle(c + new Vector2(0f, 4f), 11f, new Color(0.45f, 0.3f, 0.16f, a));
			DrawCircle(c + new Vector2(0f, 4f), 9.5f, new Color(0.62f, 0.42f, 0.22f, a));
			DrawColoredPolygon(new[] { c + new Vector2(-6f, -6f), c + new Vector2(6f, -6f), c + new Vector2(3f, -12f), c + new Vector2(-3f, -12f) }, new Color(0.62f, 0.42f, 0.22f, a));
			DrawLine(c + new Vector2(-6f, -6f), c + new Vector2(6f, -6f), new Color(0.95f, 0.78f, 0.3f, a), 2f);
			DrawString(font, c + new Vector2(-8f, 9f), "₡", HorizontalAlignment.Center, 16f, 11, new Color(1f, 0.9f, 0.6f, a));
			break;
		case "gegenstand":
			ItemDef def = ItemLibrary.Get(slot.ItemId);
			Color color = def != null && Color.HtmlIsValid(def.Color) ? Color.FromHtml(def.Color) : Holo.Accent;
			DrawRect(new Rect2(c - new Vector2(12f, 9f), new Vector2(24f, 18f)), new Color(color.Darkened(0.4f), a));
			DrawRect(new Rect2(c - new Vector2(10f, 7f), new Vector2(20f, 14f)), new Color(color, a));
			DrawString(font, c + new Vector2(-12f, 4f), def?.Icon ?? "?", HorizontalAlignment.Center, 24f, 10, new Color(0.05f, 0.05f, 0.05f, a));
			break;
		default:
			DrawString(font, c + new Vector2(-14f, 4f), "leer", HorizontalAlignment.Center, 28f, 10, new Color(Holo.TextDim, a));
			break;
		}
	}

	private void DrawFlights(Font font)
	{
		for (int i = _flights.Count - 1; i >= 0; i--)
		{
			(Vector2 from, double at, string text, Color color) = _flights[i];
			float t = (float)(_clock - at);
			if (t > 1.2f)
			{
				_flights.RemoveAt(i);
				continue;
			}
			Vector2 p = from.Lerp(Dial, Mathf.Clamp(t * 2.5f, 0f, 1f)) + new Vector2(0f, -40f * t);
			DrawString(font, p + new Vector2(-60f, 0f), text, HorizontalAlignment.Center, 120f, 14, new Color(color, Mathf.Clamp(1.4f - t, 0f, 1f)));
		}
	}

	// ───────────── guest and eye ─────────────

	/// <summary>Head and shoulders: back of the head when calm, the face slides round as the guest turns.</summary>
	private void DrawGuest(Vector2 c, Font font)
	{
		Color skin = new Color(0.78f, 0.66f, 0.56f);
		Color hair = new Color(0.22f, 0.18f, 0.16f);
		Vector2[] shoulders = { c + new Vector2(-56f, 66f), c + new Vector2(-42f, 28f), c + new Vector2(42f, 28f), c + new Vector2(56f, 66f) };
		DrawColoredPolygon(shoulders, _coat);
		DrawLine(c + new Vector2(0f, 30f), c + new Vector2(0f, 66f), _coat.Darkened(0.3f), 2f);
		DrawCircle(c, 32f, hair);
		float face = _turn;
		PickpocketPhase phase = _attempt.Phase;
		if (face > 0.02f)
		{
			Vector2 faceCenter = c + new Vector2(19f * (1f - face), 2f);
			DrawCircle(faceCenter, 28f * Mathf.Lerp(0.55f, 1f, face), skin);
			DrawArc(c, 32f, Mathf.Pi * 1.05f, Mathf.Pi * 1.95f, 20, hair, 9f);
			float eyeOpen = Mathf.Clamp((face - 0.3f) / 0.7f, 0f, 1f);
			Color eye = phase == PickpocketPhase.Looking ? new Color(0.85f, 0.2f, 0.15f) : new Color(0.15f, 0.12f, 0.1f);
			foreach (float side in face > 0.7f ? new[] { -1f, 1f } : new[] { 1f })
			{
				Vector2 e = faceCenter + new Vector2(side * 10f * face, -3f);
				DrawCircle(e, 4.8f, Colors.White);
				DrawCircle(e + new Vector2(-2f * (1f - face), 0f), 2.5f * Mathf.Max(0.4f, eyeOpen), eye);
			}
			if (phase == PickpocketPhase.Looking)
			{
				DrawLine(faceCenter + new Vector2(-15f, -12f), faceCenter + new Vector2(-4f, -8f), hair, 2.5f);
				DrawLine(faceCenter + new Vector2(15f, -12f), faceCenter + new Vector2(4f, -8f), hair, 2.5f);
				for (int i = 0; i < 3; i++)
				{
					float a = -Mathf.Pi / 2f + (i - 1) * 0.5f;
					Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
					DrawLine(c + d * 40f, c + d * 48f, new Color(1f, 0.4f, 0.35f), 2f);
				}
			}
		}
		else
		{
			DrawCircle(c + new Vector2(29f, 4f), 5f, skin.Darkened(0.1f));
			float bob = Mathf.Sin((float)_clock * 2f) * 2f;
			DrawString(font, c + new Vector2(32f, -32f + bob), "♪", HorizontalAlignment.Left, -1, 14, new Color(Holo.Accent, 0.7f));
		}
		if (phase == PickpocketPhase.Turning)
		{
			float pulse = 0.7f + 0.3f * Mathf.Sin((float)_clock * 10f);
			DrawString(font, c + new Vector2(-8f, -40f), "?", HorizontalAlignment.Left, -1, 22, new Color(Holo.Strong, pulse));
		}
		string label = phase switch { PickpocketPhase.Looking => "SCHAUT HER", PickpocketPhase.Turning => "DREHT SICH …", _ => "ABGELENKT" };
		Color labelColor = phase switch { PickpocketPhase.Looking => new Color(1f, 0.45f, 0.4f), PickpocketPhase.Turning => Holo.Strong, _ => Holo.Accent };
		DrawString(font, new Vector2(c.X - 70f, c.Y + 90f), label, HorizontalAlignment.Center, 140f, 11, labelColor);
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
			float x = Mathf.Lerp(-28f, 28f, t);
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
		Rect2 bar = new Rect2(c.X - 32f, c.Y + 34f, 64f, 6f);
		DrawRect(bar, new Color(0f, 0f, 0f, 0.5f));
		DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * open, bar.Size.Y)), red);
		DrawString(font, new Vector2(c.X - 50f, c.Y + 58f), "MISSTRAUEN", HorizontalAlignment.Center, 100f, 10, Holo.TextDim);
	}
}
