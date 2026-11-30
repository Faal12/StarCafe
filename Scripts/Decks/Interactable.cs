using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Generic usable object (elevator, generator, bed, toolbox, doors …). Close to it, the action wheel above the Wirt
/// offers it; the prompt text ("[E] Aufzug") becomes the wheel's title and action.
/// </summary>
public partial class Interactable : Node2D, IWheelSource
{
	[Export]
	public string Prompt { get; set; } = "[E] Benutzen";

	[Export]
	public float Radius { get; set; } = 70f;

	/// <summary>Kept for compatibility; the wheel floats above the Wirt instead.</summary>
	[Export]
	public Vector2 PromptOffset { get; set; } = new Vector2(0f, -80f);

	/// <summary>Raised when the player picks the action.</summary>
	public event Action Used;

	/// <summary>Optional check; when false, the object is not offered.</summary>
	public Func<bool> IsAvailable;

	public override void _Ready()
	{
		Area2D area = new Area2D { CollisionMask = 1, Monitorable = false };
		area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = Radius } });
		area.BodyEntered += body => { if (body.IsInGroup("Player")) { ActionWheel.Register(this); } };
		area.BodyExited += body => { if (body.IsInGroup("Player")) { ActionWheel.Unregister(this); } };
		AddChild(area);
	}

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	public void SetPrompt(string text)
	{
		Prompt = text;
	}

	/// <summary>"[E] Schlafen (Schicht beenden)" → "Schlafen (Schicht beenden)".</summary>
	private string Action => (Prompt ?? "").Replace("[E]", "").Trim();

	public Node2D WheelNode => this;

	public string WheelTitle
	{
		get
		{
			string action = Action;
			int bracket = action.IndexOf(" (", StringComparison.Ordinal);
			return bracket > 0 ? action.Substring(0, bracket) : action;
		}
	}

	public void CollectOptions(List<WheelOption> options)
	{
		if (!(IsAvailable?.Invoke() ?? true))
		{
			return;
		}
		options.Add(new WheelOption { Label = Action, Glyph = "◆", Run = () => Used?.Invoke() });
	}
}
