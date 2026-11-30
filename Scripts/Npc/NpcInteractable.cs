using System.Collections.Generic;
using Godot;

/// <summary>Talk to an NPC (Floki) through the action wheel: "Sprechen".</summary>
public partial class NpcInteractable : Area2D, IWheelSource
{
	[Export] public NpcPersona Persona;
	[Export] private Label _promptLabel;
	[Export] private DialogueController _dialogueController;

	public override void _Ready()
	{
		BodyEntered += OnBodyEntered;
		BodyExited += OnBodyExited;

		// The old "[E] Sprechen" label is replaced by the action wheel.
		if (_promptLabel != null)
			_promptLabel.Visible = false;
	}

	public override void _ExitTree()
	{
		ActionWheel.Unregister(this);
	}

	private void OnBodyEntered(Node2D body)
	{
		if (body.IsInGroup("Player"))
			ActionWheel.Register(this);
	}

	private void OnBodyExited(Node2D body)
	{
		if (body.IsInGroup("Player"))
			ActionWheel.Unregister(this);
	}

	public Node2D WheelNode => this;

	public string WheelTitle => Persona?.DisplayName ?? "Floki";

	public void CollectOptions(List<WheelOption> options)
	{
		options.Add(new WheelOption { Label = "Sprechen", Glyph = "»", Run = Talk });
	}

	private void Talk()
	{
		if (DialogueController.IsOpen)
			return;
		// The dialogue UI is its own scene; it is found by group instead of a path into the tavern.
		_dialogueController ??= GetTree().GetFirstNodeInGroup("DialogueUI") as DialogueController;
		_dialogueController?.OpenDialogue(Persona);
	}
}
