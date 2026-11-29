using System.Linq;
using Godot;

/// <summary>
/// "Tablett" mini-game, frontend part: reports how the player moves (Shift = walk_careful is gentler) and draws the
/// wobble bar. The rules (sloshing, spilling, puddle, deed) are in <see cref="Tray"/> in the backend.
/// </summary>
public partial class TrayBalance : Node
{
	/// <summary>Sloshing per px/s of sudden speed change (any direction).</summary>
	[Export]
	public float Impulse { get; set; } = 0.0011f;

	/// <summary>How fast the sloshing calms down when walking evenly (per second).</summary>
	[Export]
	public float Settle { get; set; } = 0.6f;

	/// <summary>Swing frequency of the marker (Hz) – purely visual.</summary>
	[Export]
	public float SwingHz { get; set; } = 1.6f;

	private double _clock;

	/// <summary>Extra wobble per additional drink.</summary>
	[Export]
	public float PerDrink { get; set; } = 0.22f;

	private CharacterBody2D _player;

	private Vector2 _lastVelocity;

	private readonly Tray _tray = new Tray();

	private float _tilt => (float)_tray.Tilt;

	private Control _hud;

	private Control _marker;

	private Label _caption;

	private readonly RandomNumberGenerator _rng = new RandomNumberGenerator();

	public override void _Ready()
	{
		_rng.Randomize();
		_player = GetTree().GetFirstNodeInGroup("Player") as CharacterBody2D;
		BuildHud();
	}

	public override void _PhysicsProcess(double delta)
	{
		int drinks = Tray.DrinkCount;
		_hud.Visible = drinks > 0 && !DialogueController.IsOpen && !EventPanel.IsOpen;
		if (_player == null || drinks == 0)
		{
			_tray.Reset();
			_lastVelocity = _player?.Velocity ?? Vector2.Zero;
			return;
		}
		Vector2 velocity = _player.Velocity;
		Vector2 change = velocity - _lastVelocity;
		_lastVelocity = velocity;
		_tray.Impulse = Impulse;
		_tray.Settle = Settle;
		_tray.PerDrink = PerDrink;
		if (_tray.Step(change.Length(), drinks, Input.IsActionPressed("walk_careful"), delta))
		{
			Spill();
		}
		_clock += delta;
		float swing = Mathf.Clamp(_tilt, 0f, 1f) * Mathf.Sin((float)(_clock * Mathf.Tau * SwingHz));
		float width = 150f;
		_marker.Position = new Vector2(width / 2f + swing * (width / 2f) - 5f, -1f);
		Color color = Mathf.Abs(_tilt) < 0.5f ? Holo.Accent : (Mathf.Abs(_tilt) < 0.8f ? Holo.Strong : new Color(1f, 0.4f, 0.35f));
		_marker.Modulate = color;
		_caption.Text = drinks == 1 ? "TABLETT · 1 GETRÄNK" : $"TABLETT · {drinks} GETRÄNKE";
	}

	private void Spill()
	{
		Vector2 at = _player.GlobalPosition + new Vector2(_rng.RandfRange(-12f, 12f), 6f);
		ItemStack drink = _tray.SpillOne(at.X, at.Y);
		if (drink == null)
		{
			return;
		}
		InventoryHud.Toast($"Verschüttet: {drink.DisplayName}!", new Color(1f, 0.55f, 0.45f));
		VoiceQueue.Enqueue(FlokiAdvisor.Name, SpillLines[_rng.RandiRange(0, SpillLines.Length - 1)]);
	}

	private static readonly string[] SpillLines =
	{
		"Und das, Chef, nennt man Schwerkraft.",
		"Ich trage das als Bodenpflege ein.",
		"Langsamer, Chef. Mit Umschalt. Ich sag's nur einmal. Heute.",
		"Das war ein guter Drink. War."
	};

	private void BuildHud()
	{
		CanvasLayer layer = new CanvasLayer { Layer = 15 };
		AddChild(layer);
		_hud = new Control { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_hud.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		_hud.Position = new Vector2(-75f, -118f);
		layer.AddChild(_hud);
		_caption = Holo.Caption("Tablett", 10);
		_caption.Position = new Vector2(0f, -18f);
		_caption.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f));
		_caption.AddThemeConstantOverride("outline_size", 4);
		_hud.AddChild(_caption);
		Panel track = new Panel { Size = new Vector2(150f, 8f), MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat style = new StyleBoxFlat { BgColor = new Color(0.03f, 0.06f, 0.09f, 0.8f), BorderColor = Holo.Line };
		style.SetBorderWidthAll(1);
		style.SetCornerRadiusAll(4);
		track.AddThemeStyleboxOverride("panel", style);
		_hud.AddChild(track);
		Panel center = new Panel { Position = new Vector2(74f, 0f), Size = new Vector2(2f, 8f), MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat centerStyle = new StyleBoxFlat { BgColor = new Color(1f, 1f, 1f, 0.25f) };
		center.AddThemeStyleboxOverride("panel", centerStyle);
		_hud.AddChild(center);
		Panel marker = new Panel { Size = new Vector2(10f, 10f), MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat markerStyle = new StyleBoxFlat { BgColor = Colors.White, ShadowColor = new Color(0.4f, 0.95f, 1f, 0.6f), ShadowSize = 5 };
		markerStyle.SetCornerRadiusAll(5);
		marker.AddThemeStyleboxOverride("panel", markerStyle);
		_hud.AddChild(marker);
		_marker = marker;
	}
}
