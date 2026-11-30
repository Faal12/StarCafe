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

	public override void _Ready()
	{
		_instance = this;
		_defaultHint = _hint.Text;
		_root.Visible = false;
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
			BarSfx.Play(this, BarSfx.Kind.Clink, 0.5f);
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

	private void SetPlayerFree(bool free)
	{
		if (GetTree()?.GetFirstNodeInGroup("Player") is Player player)
		{
			player.CanMove = free;
		}
	}
}
