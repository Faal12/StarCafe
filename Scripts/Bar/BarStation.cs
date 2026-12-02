using System.Collections.Generic;
using Godot;

/// <summary>The place behind the counter where drinks are mixed. Stand close: "Mixen" in the action wheel.</summary>
public partial class BarStation : Node2D, IWheelSource
{
	[Export]
	public float Radius { get; set; } = 75f;

	public override void _Ready()
	{
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = Radius } });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
		AddChild(area);
		// A soft holo glow on the counter so the station is easy to find (placeholder).
		Panel glow = new Panel { Position = new Vector2(-34f, -34f), Size = new Vector2(68f, 14f), MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat style = new StyleBoxFlat { BgColor = new Color(0.3f, 0.9f, 1f, 0.25f), ShadowColor = new Color(0.3f, 0.9f, 1f, 0.35f), ShadowSize = 8 };
		style.SetCornerRadiusAll(6);
		glow.AddThemeStyleboxOverride("panel", style);
		AddChild(glow);
	}

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	public Node2D WheelNode => this;

	public string WheelTitle => "Bar";

	public void CollectOptions(List<WheelOption> options)
	{
		options.Add(new WheelOption { Label = "Mixen", Glyph = "≋", Run = BarCounterView.Open });
	}
}
