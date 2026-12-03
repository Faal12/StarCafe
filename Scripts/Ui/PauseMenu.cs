using Godot;

/// <summary>
/// Pause screen. The layout lives in Scenes/Ui/PauseMenu.tscn (edit it in the Godot editor); this script only wires it up.
/// </summary>
public partial class PauseMenu : CanvasLayer
{
	[Export] private Control _root;
	[Export] private Button _resumeButton;
	[Export] private Button _endShiftButton;
	[Export] private Button _toLauncherButton;
	[Export] private Button _quitButton;
	[Export] private Label _dateLabel;

	public override void _Ready()
	{
		GameSettings.Apply();

		_resumeButton.Pressed += Close;
		_endShiftButton.Pressed += OnEndShiftPressed;
		_toLauncherButton.Pressed += OnToLauncherPressed;
		_quitButton.Pressed += () => GetTree().Quit();
		_root.Visible = false;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!@event.IsActionPressed("ui_cancel"))
			return;

		if (_root.Visible)
		{
			Close();
			GetViewport().SetInputAsHandled();
		}
		else if (!DialogueController.IsOpen && !EventPanel.IsOpen && !BarCounterView.IsOpen && !OrderPanel.IsOpen && !InventoryHud.IsPanelOpen
			&& !CircuitGame.IsOpen && !PressureGame.IsOpen && !SealLockGame.IsOpen && !RadioGame.IsOpen && !DockingGame.IsOpen && !SupplyWindow.IsOpen && !DeckManager.MenuOpen)
		{
			Open();
			GetViewport().SetInputAsHandled();
		}
	}

	public override void _ExitTree()
	{
		// Never leave the tree paused when this node goes away.
		if (_root != null && _root.Visible)
			GetTree().Paused = false;
	}

	private void Open()
	{
		_dateLabel.Text = StarCafeGame.Current.DescribeDate();
		_root.Visible = true;
		GetTree().Paused = true;
		_resumeButton.GrabFocus();
	}

	private void Close()
	{
		_root.Visible = false;
		GetTree().Paused = false;
	}

	private void OnEndShiftPressed()
	{
		Close();
		StarCafeGame.Current.EndShift();
	}

	private void OnToLauncherPressed()
	{
		TtsService.Stop();
		GetTree().Paused = false;
		GetTree().ChangeSceneToFile(LauncherScreen.ScenePath);
	}
}
