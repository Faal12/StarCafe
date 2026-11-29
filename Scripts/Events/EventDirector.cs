using Godot;

/// <summary>
/// Lives in the tavern scene and only does the front-end part of events: every frame it tells the backend whether the
/// interface is busy (window open, menu, lift) and shows the event the backend hands out.
/// WHEN an event comes (budget per shift, calm-play clock, pauses) is decided by <see cref="EventScheduler"/>
/// in the backend (<c>StarCafeGame.NextEvent</c>), WHICH one by the event service.
/// Debug builds: Ctrl+Shift+E (action "debug_event") shows a random event immediately (ignores pacing and cooldowns).
/// </summary>
public partial class EventDirector : Node
{
	private EventPanel _panel;

	public override void _Ready()
	{
		_panel = GD.Load<PackedScene>("res://Scenes/Ui/EventPanel.tscn").Instantiate<EventPanel>();
		AddChild(_panel);
		StarCafeGame.Current.StartEventShift();
	}

	public override void _Process(double delta)
	{
		GameEventDef def = StarCafeGame.Current.NextEvent(delta, IsInterfaceBusy());
		if (def != null)
		{
			_panel.ShowEvent(def);
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// Not F8: in the Godot editor F8 stops the running game.
		if (OS.IsDebugBuild() && @event.IsActionPressed("debug_event") && !@event.IsEcho() && !IsInterfaceBusy())
		{
			GetViewport().SetInputAsHandled();
			GameEventDef def = StarCafeGame.Current.DebugEvent();
			if (def == null)
			{
				GD.Print("Ereignisse: kein passendes Ereignis gefunden.");
				return;
			}
			_panel.ShowEvent(def);
		}
	}

	/// <summary>What only the front end knows: windows, pause, lift. (Tasks, brawls and other decks are known to the backend.)</summary>
	private bool IsInterfaceBusy()
	{
		return EventPanel.IsOpen || DialogueController.IsOpen || BarCounterView.IsOpen || OrderPanel.IsOpen || GetTree().Paused || DeckManager.IsTraveling;
	}
}
