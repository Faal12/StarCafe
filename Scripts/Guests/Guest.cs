using System.Collections.Generic;
using Godot;

/// <summary>
/// The figure of a guest in the tavern (placeholder). It only draws and moves what the backend decided
/// (<see cref="GuestModel"/> in <see cref="GuestSimulation"/>): walks in, sits down, shows ! … ☺,
/// walks out. Interact with E to take the order or serve a drink.
/// </summary>
public partial class Guest : Node2D, IWheelSource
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
		// All actions on a guest go through the action wheel above the Wirt.
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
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
		// Walking: sorted by the feet. Seated: just in front of the own table, so the chair does not hide the guest.
		bool seated = Current is not (GuestState.Arriving or GuestState.Leaving);
		float depth = Position.Y + (seated ? GuestDirector.SeatedLift : 0f);
		ZIndex = Mathf.Clamp(Mathf.RoundToInt(depth), -3999, 4000);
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

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	public Node2D WheelNode => this;

	public string WheelTitle => DisplayName;

	/// <summary>What the Wirt can do with this guest right now (order, serve, chat, pocket).</summary>
	public void CollectOptions(List<WheelOption> options)
	{
		if (Model == null || Current is GuestState.Arriving or GuestState.Leaving)
		{
			return;
		}
		GuestSimulation guests = StarCafeGame.Current.Guests;
		if (Current == GuestState.WantsToOrder)
		{
			options.Add(new WheelOption { Label = "Bestellung", Glyph = "!", Run = () => OrderPanel.ShowOrder(this, () => guests.AcceptOrder(Model)) });
		}
		else if (Current == GuestState.WaitingForDrink)
		{
			options.Add(new WheelOption { Label = "Servieren", Glyph = "◎", Run = TryServe });
		}
		options.Add(new WheelOption
		{
			Label = "Plaudern",
			Glyph = "…",
			Run = () => GuestChatPanel.Open(this),
			Enabled = guests.CanChat(Model),
			Reason = Model.Suspicious ? "Nach dem Diebstahl will niemand mit dir plaudern." : "Ihr habt schon geplaudert.",
		});
		if (guests.CanPickpocket(Model) || Model.Robbed || Model.Suspicious)
		{
			options.Add(new WheelOption
			{
				Label = "Tasche",
				Glyph = "¤",
				Run = () => PickpocketHud.Start(this),
				Enabled = guests.CanPickpocket(Model),
				Reason = Model.Robbed ? "Die Taschen sind schon leer." : "Der Gast passt jetzt auf.",
				Hotkey = "pickpocket",
				HotkeyLabel = "Q",
			});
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
