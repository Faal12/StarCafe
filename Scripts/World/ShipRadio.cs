using System.Collections.Generic;
using Godot;

/// <summary>
/// The ship's radio behind the bar. In the action wheel: "Das Licht peilen" – the mini-game "Funkpeilung" (<see cref="RadioGame"/>).
/// The first fix finds out where the signal light ("das Licht") sends from: aft, deep down, from the cargo hold behind the
/// sealed door (flag "licht_gepeilt"). Drawn in code (a small set with an antenna and a blinking lamp).
/// </summary>
public partial class ShipRadio : Node2D, IWheelSource
{
	public const string FixedFlag = "licht_gepeilt";

	[Export]
	public float Radius { get; set; } = 70f;

	private double _clock;

	public override void _Ready()
	{
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = Radius } });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
		AddChild(area);
		ZIndex = 600;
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
		// A small set standing on the counter top (seen a little from above like the counter): shadow, top face, front with
		// dial window and knob, telescopic antenna, lamp blinking in the signal's rhythm.
		Vector2 o = new Vector2(50f, -104f);
		DrawColoredPolygon(Ellipse(o + new Vector2(1f, 13f), 27f, 4f), new Color(0f, 0f, 0f, 0.35f));
		DrawColoredPolygon(new[] { o + new Vector2(-22f, -14f), o + new Vector2(22f, -14f), o + new Vector2(18f, -21f), o + new Vector2(-18f, -21f) }, new Color(0.3f, 0.33f, 0.31f));
		DrawRect(new Rect2(o + new Vector2(-22f, -14f), new Vector2(44f, 26f)), new Color(0.1f, 0.11f, 0.1f));
		DrawRect(new Rect2(o + new Vector2(-20f, -12f), new Vector2(40f, 22f)), new Color(0.22f, 0.25f, 0.23f));
		DrawRect(new Rect2(o + new Vector2(-16f, -8f), new Vector2(20f, 8f)), new Color(1f, 0.72f, 0.28f, 0.75f));
		DrawCircle(o + new Vector2(11f, 2f), 4.5f, new Color(0.12f, 0.12f, 0.12f));
		DrawLine(o + new Vector2(14f, -12f), o + new Vector2(26f, -44f), new Color(0.7f, 0.72f, 0.74f), 1.5f);
		DrawCircle(o + new Vector2(26f, -44f), 2f, new Color(0.7f, 0.72f, 0.74f));
		bool on = Mathf.PosMod((float)_clock, 1.3f) < 0.13f || Mathf.PosMod((float)_clock - 0.26f, 1.3f) < 0.39f && Mathf.PosMod((float)_clock, 1.3f) > 0.26f;
		DrawCircle(o + new Vector2(-12f, 5f), 2.5f, on ? new Color(1f, 0.4f, 0.3f) : new Color(0.35f, 0.12f, 0.1f));
	}

	private static Vector2[] Ellipse(Vector2 c, float rx, float ry)
	{
		Vector2[] points = new Vector2[20];
		for (int i = 0; i < points.Length; i++)
		{
			float a = i * Mathf.Tau / points.Length;
			points[i] = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
		}
		return points;
	}

	public Node2D WheelNode => this;

	public string WheelTitle => "Funkgerät";

	public void CollectOptions(List<WheelOption> options)
	{
		bool known = StarCafeGame.Current.World.HasFlag(FixedFlag);
		options.Add(new WheelOption { Label = known ? "Erneut peilen" : "Das Licht peilen", Glyph = "≈", Run = Start });
	}

	private void Start()
	{
		bool first = !StarCafeGame.Current.World.HasFlag(FixedFlag);
		if (first)
		{
			VoiceQueue.Enqueue(FlokiAdvisor.Name, "Das Licht peilen? Es läuft nicht über mein Netz. Also bitte. Viel Glück. Ich schaue nicht hin.");
		}
		RadioGame.Open(found =>
		{
			if (!found)
			{
				return;
			}
			bool opened = StarCafeGame.Current.World.HasFlag("frachtraum_entsiegelt");
			if (first)
			{
				StarCafeGame.Current.World.Apply(new WorldEffectDef { Type = "flag", Id = FixedFlag }, StarCafeGame.Current.Clock.Week);
			}
			InventoryHud.Toast(opened
				? "Peilung: Das Licht sendet aus dem alten Speicherkern hinter der Frachtraumtür."
				: "Peilung: Das Licht sendet von achtern, tief unten – aus dem Frachtraum hinter der versiegelten Tür.", Holo.Accent);
			if (first)
			{
				VoiceQueue.Enqueue(FlokiAdvisor.Name, opened
					? "Aus dem Kern. Aus ihrem Kern. Natürlich. Ich nehme das nicht persönlich. Doch."
					: "Es sendet aus meinem eigenen Schiff. Hinter der Tür. Ohne mich. Ich nehme das persönlich.");
			}
		});
	}
}
