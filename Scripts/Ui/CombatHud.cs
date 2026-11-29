using Godot;

/// <summary>
/// Health and energy bars (bottom right, Stardew-like but holo), red damage vignette, and the
/// task tracker (top left, under the date): title, steps with checkmarks, timer.
/// The layout lives in Scenes/Ui/CombatHud.tscn; this script only fills it.
/// </summary>
public partial class CombatHud : CanvasLayer
{
	private static CombatHud _instance;

	[Export] private Control _bars;

	[Export] private Panel _healthFill;

	[Export] private Panel _energyFill;

	[Export] private Label _healthText;

	[Export] private ColorRect _vignette;

	[Export] private PanelContainer _taskBox;

	[Export] private Label _taskTitle;

	[Export] private VBoxContainer _taskSteps;

	[Export] private Label _taskTimer;

	[Export] private PanelContainer _brawlBanner;

	[Export] private Label _brawlLabel;

	private const float BarHeight = 130f;

	public static void FlashDamage()
	{
		if (_instance == null)
		{
			return;
		}
		_instance._vignette.Color = new Color(0.9f, 0.1f, 0.05f, 0.35f);
		_instance._vignette.CreateTween().TweenProperty(_instance._vignette, "color:a", 0f, 0.45);
	}

	public override void _Ready()
	{
		_instance = this;
		StarCafeGame.Current.BrawlChanged += OnBrawlChanged;
	}

	/// <summary>"SCHLÄGEREI" banner at the top while a tavern brawl runs.</summary>
	private void OnBrawlChanged(bool running, string opponent)
	{
		_brawlBanner.Visible = running;
		_brawlLabel.Text = "SCHLÄGEREI  ·  " + (opponent ?? "").ToUpperInvariant();
	}

	public override void _ExitTree()
	{
		StarCafeGame.Current.BrawlChanged -= OnBrawlChanged;
		if (_instance == this)
		{
			_instance = null;
		}
	}

	public override void _Process(double delta)
	{
		if (!Engine.IsEditorHint())
		{
			StarCafeGame.Current.UpdateTask(GetTree().Paused ? 0 : delta);
		}
		PlayerCombat combat = PlayerCombat.Instance;
		bool covered = DialogueController.IsOpen || EventPanel.IsOpen || BarCounterView.IsOpen || OrderPanel.IsOpen;
		if (combat != null)
		{
			bool show = !covered && (DeckManager.Current == DeckManager.Technikdeck || StarCafeGame.Current.IsBrawlActive || combat.Health < PlayerCombat.MaxHealth || combat.Energy < PlayerCombat.MaxEnergy - 1f || StarCafeGame.Current.IsTaskActive);
			_bars.Visible = show;
			SetFill(_healthFill, combat.Health / PlayerCombat.MaxHealth);
			SetFill(_energyFill, combat.Energy / PlayerCombat.MaxEnergy);
			_healthText.Text = Mathf.CeilToInt(combat.Health).ToString();
		}
		GameTask task = StarCafeGame.Current.ActiveTask;
		_taskBox.Visible = task != null && !covered;
		if (task != null)
		{
			_taskTitle.Text = task.Title.ToUpperInvariant();
			UiKit.ClearChildren(_taskSteps);
			foreach (TaskStep step in task.Steps)
			{
				Label line = Holo.Text_((step.Done ? "✓ " : "○ ") + step.Text, 13, step.Done ? Holo.TextDim : Holo.Text);
				_taskSteps.AddChild(line);
			}
			if (task.TimeLimit > 0)
			{
				double left = task.TimeLimit - task.Elapsed;
				_taskTimer.Text = left > 0 ? $"Zeit: {(int)left / 60}:{(int)left % 60:00}" : "Zu spät – die Gäste werden unruhig!";
				_taskTimer.AddThemeColorOverride("font_color", left > 30 ? Holo.Accent : (left > 0 ? Holo.Strong : new Color(1f, 0.45f, 0.4f)));
			}
			else
			{
				_taskTimer.Text = "";
			}
		}
	}

	private static void SetFill(Panel fill, float ratio)
	{
		ratio = Mathf.Clamp(ratio, 0f, 1f);
		fill.Size = new Vector2(10f, (BarHeight - 4f) * ratio);
		fill.Position = new Vector2(2f, 2f + (BarHeight - 4f) * (1f - ratio));
	}
}
