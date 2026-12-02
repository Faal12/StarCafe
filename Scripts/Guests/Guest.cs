using System.Collections.Generic;
using Godot;

/// <summary>
/// The figure of a guest in the tavern (placeholder). It only draws and moves what the backend decided
/// (<see cref="GuestModel"/> in <see cref="GuestSimulation"/>): walks in, sits down, shows ! … ☺,
/// walks out. Interact with E to take the order or serve a drink.
/// </summary>
public partial class Guest : Node2D
{
	private const float WalkSpeed = 120f;

	private const float InteractRadius = 62f;

	public GuestModel Model { get; private set; }

	public string Id => Model.Id;

	public string DisplayName => Model.DisplayName;

	public SpeciesDef Species => Model.Species;

	public string Faction => Model.Faction;

	public GuestOrder Order => Model.Order;

	public GuestState Current => Model.State;

	public int SeatIndex => Model.SeatIndex;

	private Label _bubble;

	private Control _patienceBar;

	private Panel _patienceFill;

	private Label _prompt;

	private bool _playerInRange;

	/// <summary>Result glyph shown above the head while the guest drinks.</summary>
	private string _reaction = "";

	public void Setup(GuestModel model)
	{
		Model = model;
	}

	public override void _Ready()
	{
		Name = "Gast_" + Id;
		WorldStage.BuildCharacterPlaceholder(this, new WorldItem { Label = DisplayName, Faction = Faction, Scale = Species?.Id == "vhorren" ? 1.15f : (Species?.Id == "quirren" ? 0.75f : 1f) });
		// Above the name label: patience bar, then the bubble (! / …), then the key prompt.
		_patienceBar = new Panel { Position = new Vector2(-20f, -116f), Size = new Vector2(40f, 4f), Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat bg = new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.55f) };
		bg.SetCornerRadiusAll(2);
		_patienceBar.AddThemeStyleboxOverride("panel", bg);
		AddChild(_patienceBar);
		_patienceFill = new Panel { Size = new Vector2(40f, 4f), MouseFilter = Control.MouseFilterEnum.Ignore };
		_patienceBar.AddChild(_patienceFill);
		_bubble = new Label { Position = new Vector2(-20f, -146f), Size = new Vector2(40f, 26f), HorizontalAlignment = HorizontalAlignment.Center };
		_bubble.AddThemeFontSizeOverride("font_size", 22);
		_bubble.AddThemeColorOverride("font_outline_color", Colors.Black);
		_bubble.AddThemeConstantOverride("outline_size", 6);
		AddChild(_bubble);
		_prompt = new Label { Position = new Vector2(-90f, -168f), Size = new Vector2(180f, 20f), HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
		_prompt.AddThemeFontSizeOverride("font_size", 12);
		_prompt.AddThemeColorOverride("font_color", Holo.Accent);
		_prompt.AddThemeColorOverride("font_outline_color", Colors.Black);
		_prompt.AddThemeConstantOverride("outline_size", 4);
		AddChild(_prompt);
		if (Model.OnDuty)
		{
			// Guest card in the world: guards and officials on duty (house rules apply to them).
			Label duty = new Label { Text = "IM DIENST", Position = new Vector2(-40f, -102f), Size = new Vector2(80f, 14f), HorizontalAlignment = HorizontalAlignment.Center };
			duty.AddThemeFontSizeOverride("font_size", 10);
			duty.AddThemeColorOverride("font_color", new Color(1f, 0.5f, 0.45f));
			duty.AddThemeColorOverride("font_outline_color", Colors.Black);
			duty.AddThemeConstantOverride("outline_size", 4);
			AddChild(duty);
		}
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = InteractRadius }, Position = new Vector2(0f, -10f) });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { _playerInRange = true; Refresh(); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { _playerInRange = false; Refresh(); } };
		AddChild(area);
		Refresh();
	}

	/// <summary>Walks along the given points, then sits down and tells the backend.</summary>
	public void WalkIn(IReadOnlyList<Vector2> path)
	{
		Walk(path, () => StarCafeGame.Current.Guests.Seated(Model));
	}

	/// <summary>Walks out through the airlock and fades away.</summary>
	public void WalkOut(bool annoyed)
	{
		if (annoyed)
		{
			InventoryHud.Toast($"{DisplayName} ist verärgert gegangen.", new Color(1f, 0.6f, 0.5f));
		}
		Refresh();
		Walk(GuestDirector.ExitPath(Position), () =>
		{
			Tween fade = CreateTween();
			fade.TweenProperty(this, "modulate:a", 0f, 0.4);
			fade.TweenCallback(Callable.From(QueueFree));
		});
	}

	public override void _Process(double delta)
	{
		ZIndex = Mathf.Clamp(Mathf.RoundToInt(Position.Y), -3999, 4000);
		if (Current is GuestState.WantsToOrder or GuestState.WaitingForDrink)
		{
			float left = (float)Model.PatienceFraction;
			_patienceFill.Size = new Vector2(40f * left, 4f);
			Color color = left > 0.5f ? Holo.Accent : (left > 0.25f ? Holo.Strong : new Color(1f, 0.4f, 0.35f));
			StyleBoxFlat fill = new StyleBoxFlat { BgColor = color };
			fill.SetCornerRadiusAll(2);
			_patienceFill.AddThemeStyleboxOverride("panel", fill);
		}
	}

	private bool CanPickpocket => StarCafeGame.Current.Guests.CanPickpocket(Model);

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!_playerInRange || @event.IsEcho())
		{
			return;
		}
		// Q: reach into this guest's pocket (phase 5). The panel runs the attempt.
		if (@event.IsActionPressed("pickpocket") && CanPickpocket && !PickpocketHud.IsOpen && !OrderPanel.IsOpen
			&& !EventPanel.IsOpen && !DialogueController.IsOpen && !BarCounterView.IsOpen)
		{
			GetViewport().SetInputAsHandled();
			PickpocketHud.Start(this);
			return;
		}
		if (!@event.IsActionPressed("interact") || PickpocketHud.IsOpen)
		{
			return;
		}
		if (Current == GuestState.WantsToOrder)
		{
			GetViewport().SetInputAsHandled();
			OrderPanel.ShowOrder(this, () => StarCafeGame.Current.Guests.AcceptOrder(Model));
		}
		else if (Current == GuestState.WaitingForDrink)
		{
			GetViewport().SetInputAsHandled();
			TryServe();
		}
	}

	private void TryServe()
	{
		ServeResult result = StarCafeGame.Current.Guests.Serve(Model);
		if (!result.Served)
		{
			OrderPanel.ShowWaiting(this);
			return;
		}
		OrderPanel.ShowRating(this, result.Drink.DisplayName, result.Rating, result);
		if (result.SteadyBonus > 0)
		{
			// Carried calmly all the way: a small extra tip.
			InventoryHud.Toast($"Ruhige Hand  +{result.SteadyBonus} ₡", Holo.Accent);
			BarSfx.Play(this, BarSfx.Kind.Clink, 0.35f, 1.4f);
		}
		_reaction = result.Rating.Band switch
		{
			"perfekt" => "♥",
			"gut" => "☺",
			"mittel" => "~",
			_ => "✗",
		};
		Refresh();
	}

	private void Walk(IReadOnlyList<Vector2> path, System.Action done)
	{
		Tween tween = CreateTween();
		Vector2 from = Position;
		foreach (Vector2 point in path)
		{
			tween.TweenProperty(this, "position", point, Mathf.Max(0.05f, from.DistanceTo(point) / WalkSpeed));
			from = point;
		}
		tween.TweenCallback(Callable.From(done));
	}

	/// <summary>Redraws bubble and prompt after the backend changed the guest.</summary>
	public void Refresh()
	{
		if (_bubble == null)
		{
			return;
		}
		_patienceBar.Visible = Current is GuestState.WantsToOrder or GuestState.WaitingForDrink;
		switch (Current)
		{
		case GuestState.WantsToOrder:
			_bubble.Text = "!";
			_bubble.AddThemeColorOverride("font_color", Holo.Strong);
			break;
		case GuestState.WaitingForDrink:
			_bubble.Text = "…";
			_bubble.AddThemeColorOverride("font_color", Holo.Accent);
			break;
		case GuestState.Drinking:
			_bubble.Text = _reaction;
			break;
		case GuestState.Arriving:
		case GuestState.Leaving:
			_bubble.Text = "";
			break;
		}
		bool orderOrServe = Current == GuestState.WantsToOrder || Current == GuestState.WaitingForDrink;
		bool steal = Model != null && CanPickpocket;
		_prompt.Visible = _playerInRange && (orderOrServe || steal);
		string main = Current == GuestState.WantsToOrder ? "[E] Bestellung" : (Current == GuestState.WaitingForDrink ? "[E] Servieren" : "");
		_prompt.Text = main + (steal ? (main.Length > 0 ? " · " : "") + "[Q] Tasche" : "");
	}

	/// <summary>
	/// While the Wirt reaches into the pocket: "?" when the guest is about to turn around, a red eye while looking.
	/// Null = back to the normal bubble.
	/// </summary>
	public void ShowAlert(PickpocketPhase? phase)
	{
		if (_bubble == null)
		{
			return;
		}
		switch (phase)
		{
		case PickpocketPhase.Turning:
			_bubble.Text = "?";
			_bubble.AddThemeColorOverride("font_color", Holo.Strong);
			break;
		case PickpocketPhase.Looking:
			_bubble.Text = "◉";
			_bubble.AddThemeColorOverride("font_color", new Color(1f, 0.4f, 0.35f));
			break;
		case PickpocketPhase.Calm:
			_bubble.Text = "";
			break;
		default:
			Refresh();
			break;
		}
	}
}
