using System.Collections.Generic;
using Godot;

/// <summary>
/// The docking console in the engineering deck, next to the elevator (a service room, no guests). In the action wheel: "Konvoi einweisen" while the convoy of the Weitwanderer waits
/// (flag "konvoi_wartet", set when the eldest is taken in – event "das_licht") and "Anflug üben" any time – the mini-game
/// "Andocken" (<see cref="DockingGame"/>). Guiding the convoy in sets "konvoi_angedockt" and earns the Weitwanderer's thanks.
/// Drawn in code: a small pedestal with a screen; the lamp blinks while a ship waits.
/// </summary>
public partial class DockConsole : Node2D, IWheelSource
{
	public const string WaitingFlag = "konvoi_wartet";

	public const string DockedFlag = "konvoi_angedockt";

	[Export]
	public float Radius { get; set; } = 70f;

	private double _clock;

	private static bool ConvoyWaiting =>
		StarCafeGame.Current.World.HasFlag(WaitingFlag) && !StarCafeGame.Current.World.HasFlag(DockedFlag);

	public override void _Ready()
	{
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = Radius } });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
		AddChild(area);
		// Sort by the foot of the pedestal. Deferred, because the DepthSorter runs later and would take the lower edge of the
		// trigger area as the foot: the console would then cover the host while he stands in front of it.
		Callable.From(() => ZIndex = DeckManager.SortZ(GlobalPosition.Y)).CallDeferred();
		// The engineering deck only has emergency lighting: the screen lights its surroundings a little.
		DeckBuilder.Glow(this, new Vector2(0f, -60f), new Color(0.45f, 1f, 0.62f), 1.2f, 0.55f);
	}

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		QueueRedraw();
	}

	public override void _Draw()
	{
		// Pedestal, slanted screen with a little ship and the approach gates, a lamp on top.
		DrawRect(new Rect2(-14f, -8f, 28f, 8f), new Color(0.08f, 0.09f, 0.1f));
		DrawRect(new Rect2(-7f, -46f, 14f, 40f), new Color(0.2f, 0.22f, 0.24f));
		DrawRect(new Rect2(-7f, -46f, 3f, 40f), new Color(1f, 1f, 1f, 0.06f));
		Vector2[] head = { new Vector2(-24f, -74f), new Vector2(24f, -74f), new Vector2(20f, -44f), new Vector2(-20f, -44f) };
		DrawColoredPolygon(head, new Color(0.42f, 0.25f, 0.15f));
		Vector2[] screen = { new Vector2(-20f, -71f), new Vector2(20f, -71f), new Vector2(17f, -48f), new Vector2(-17f, -48f) };
		DrawColoredPolygon(screen, new Color(0.03f, 0.06f, 0.07f));
		Color green = new Color(0.45f, 1f, 0.62f);
		for (int i = 0; i < 3; i++)
		{
			float h = 4f + i * 3.5f;
			DrawRect(new Rect2(new Vector2(-h, -60f - h * 0.55f), new Vector2(h * 2f, h * 1.1f)), new Color(green, 0.35f), false, 1f);
		}
		bool waiting = ConvoyWaiting;
		float t = (float)_clock;
		Vector2 ship = new Vector2(Mathf.Sin(t * 0.8f) * 3f, -60f);
		DrawCircle(ship, 2f, waiting ? new Color(1f, 0.8f, 0.4f) : new Color(green, 0.7f));
		bool on = waiting ? Mathf.PosMod(t, 0.9f) < 0.45f : Mathf.PosMod(t, 3f) < 0.15f;
		DrawCircle(new Vector2(0f, -78f), 3f, new Color(0.1f, 0.1f, 0.1f));
		DrawCircle(new Vector2(0f, -78f), 2.2f, on ? (waiting ? new Color(1f, 0.7f, 0.25f) : green) : new Color(0.25f, 0.2f, 0.12f));
		if (waiting && on)
		{
			DrawCircle(new Vector2(0f, -78f), 6f, new Color(1f, 0.7f, 0.25f, 0.25f));
		}
	}

	public Node2D WheelNode => this;

	public string WheelTitle => "Andockleitstand";

	public void CollectOptions(List<WheelOption> options)
	{
		if (ConvoyWaiting)
		{
			options.Add(new WheelOption { Label = "Konvoi einweisen", Glyph = "⇥", Run = GuideConvoy });
		}
		options.Add(new WheelOption { Label = "Anflug üben", Glyph = "◎", Run = Practice });
	}

	private void GuideConvoy()
	{
		VoiceQueue.Enqueue(FlokiAdvisor.Name, "Drei Nomadenschiffe an meinen Schleusen. Bitte keine Kratzer. Ich habe gerade erst poliert. Gedanklich.");
		DockingGame.Open(DockingApproach.Convoy, stars =>
		{
			if (stars <= 0)
			{
				return;
			}
			int week = StarCafeGame.Current.Clock.Week;
			StarCafeGame.Current.World.Apply(new WorldEffectDef { Type = "flag", Id = DockedFlag }, week);
			StarCafeGame.Current.World.Apply(new WorldEffectDef { Type = "removeFlag", Id = WaitingFlag }, week);
			int thanks = stars >= 3 ? 3 : 2;
			StarCafeGame.Current.Reputation.Change(Faction.Weitwanderer, thanks, "Konvoi sauber eingewiesen", applyRivalry: false);
			InventoryHud.Toast($"Der Konvoi liegt fest. Weitwanderer +{thanks}", Holo.Accent);
			VoiceQueue.Enqueue(FlokiAdvisor.Name, stars >= 3
				? "Kein Kratzer. Kein einziger. Ich bin … beeindruckt ist ein starkes Wort. Sagen wir: nicht enttäuscht."
				: "Alle fest. Die Dellen zählen wir morgen. Oder nie. Nie klingt gut.");
		});
	}

	private void Practice()
	{
		IReadOnlyList<DockingShip> convoy = DockingApproach.Convoy;
		DockingShip ship = convoy[GamePlatform.Random.Range(0, convoy.Count - 1)];
		DockingGame.Open(new[] { ship }, stars =>
		{
			if (stars > 0)
			{
				InventoryHud.Toast(stars >= 3 ? "Übungsanflug: sauber angedockt." : "Übungsanflug: angedockt.", Holo.Accent);
			}
		});
	}
}
