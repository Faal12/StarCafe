using Godot;

/// <summary>
/// Shows the date in the corner and the "Schichtende" screen when a week passes.
/// The layout lives in Scenes/Ui/GameHud.tscn; this script fills the texts.
/// </summary>
public partial class GameHud : CanvasLayer
{
	[Export] private Label _date;
	[Export] private Label _conjunction;
	[Export] private Control _shiftEndScreen;
	[Export] private Label _shiftEndTitle;
	[Export] private Label _shiftEndText;
	[Export] private Button _shiftEndContinue;

	public bool IsShowingShiftEnd => _shiftEndScreen != null && _shiftEndScreen.Visible;

	public override void _Ready()
	{
		_shiftEndContinue.Pressed += CloseShiftEnd;
		Refresh();
	}

	public override void _EnterTree()
	{
		StarCafeGame.Current.Clock.Changed += Refresh;
		StarCafeGame.Current.ShiftEnded += OnShiftEnded;
	}

	public override void _ExitTree()
	{
		StarCafeGame.Current.Clock.Changed -= Refresh;
		StarCafeGame.Current.ShiftEnded -= OnShiftEnded;

		if (IsShowingShiftEnd)
			GetTree().Paused = false;
	}

	private void Refresh()
	{
		if (_date == null)
			return;

		GameClock clock = StarCafeGame.Current.Clock;
		_date.Text = StarCafeGame.Current.DescribeDate();

		if (clock.ConjunctionShift)
		{
			_conjunction.Text = "Konjunktion: Hochbetrieb!";
			_conjunction.AddThemeColorOverride("font_color", UiKit.Warn);
		}
		else
		{
			_conjunction.Text = clock.DaysUntilConjunction == 0
				? "Konjunktion heute"
				: $"Konjunktion in {clock.DaysUntilConjunction} Tagen";
			_conjunction.AddThemeColorOverride("font_color", UiKit.Muted);
		}
	}

	private void OnShiftEnded(ShiftSummary summary)
	{
		_shiftEndTitle.Text = "Schichtende";

		string text = $"Eine Woche vergeht. Es ist jetzt Woche {summary.Week}, Tag {summary.Time.NewDay}.";
		text += summary.Time.ConjunctionStarts
			? "\n\nDie Welten rücken zusammen: Die Konjunktion beginnt, und alle Gilden ziehen durch."
			: $"\n\nBis zur nächsten Konjunktion: {summary.DaysUntilConjunction} Tage.";
		if (summary.StandingChanged)
			text += "\n\nMit der Zeit verblasst manches Ansehen, und alte Wunden heilen.";
		var ledger = StarCafeGame.Current.LastShiftLedger;
		if (ledger.Count > 0)
		{
			int income = 0, expenses = 0;
			foreach (LedgerEntry entry in ledger)
			{
				if (entry.Amount > 0)
					income += entry.Amount;
				else
					expenses -= entry.Amount;
			}
			text += $"\n\nKASSE: Einnahmen ₡{income}" + (expenses > 0 ? $", Ausgaben ₡{expenses}" : "") + $"  ·  Stand ₡{StarCafeGame.Current.Credits}";
		}

		var news = StarCafeGame.Current.LastShiftRadio;
		if (GameSettings.RadioEnabled && news.Count > 0)
		{
			text += "\n\nGALAKTISCHES RADIO";
			foreach (RadioNews item in news)
				text += "\n• " + item.Text;
		}

		text += summary.Saved ? "\n\nSpielstand gespeichert." : "\n\nAchtung: Der Spielstand konnte nicht gespeichert werden.";
		_shiftEndText.Text = text;

		_shiftEndScreen.Visible = true;
		GetTree().Paused = true;
		_shiftEndContinue.GrabFocus();
	}

	private void CloseShiftEnd()
	{
		_shiftEndScreen.Visible = false;
		GetTree().Paused = false;
		StarCafeGame.Current.BeginShift();
	}
}
