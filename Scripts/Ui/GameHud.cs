using Godot;

/// <summary>
/// Shows the date in the corner and the "Schichtende" screen when a week passes.
/// The layout lives in Scenes/Ui/GameHud.tscn; this script fills the texts.
/// </summary>
public partial class GameHud : CanvasLayer
{
	[Export] private Label _date;
	[Export] private Label _conjunction;
	[Export] private Label _wanted;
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
		StarCafeGame.Current.WantedChanged += OnWantedChanged;
	}

	public override void _ExitTree()
	{
		StarCafeGame.Current.Clock.Changed -= Refresh;
		StarCafeGame.Current.ShiftEnded -= OnShiftEnded;
		StarCafeGame.Current.WantedChanged -= OnWantedChanged;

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
		RefreshWanted();
	}

	private void OnWantedChanged(int old, int now, string reason) => RefreshWanted();

	/// <summary>"Fahndung ▮▮▮▯▯▯▯▯▯▯ 35 · unter Beobachtung" – only shown while the wanted level is above 0.</summary>
	private void RefreshWanted()
	{
		int level = StarCafeGame.Current.Wanted;
		_wanted.Visible = level > 0;
		if (level <= 0)
			return;
		int filled = Mathf.Clamp(Mathf.CeilToInt(level / 10f), 1, 10);
		_wanted.Text = "Fahndung " + new string('▮', filled) + new string('▯', 10 - filled) + $" {level} · {StarCafeGame.WantedStage(level)}";
		Color color = level >= StarCafeGame.WantedSearch ? UiKit.Bad : (level >= StarCafeGame.WantedPatrols ? UiKit.Warn : new Color(0.55f, 0.7f, 1f));
		_wanted.AddThemeColorOverride("font_color", color);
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

		var rumors = StarCafeGame.Current.LastShiftRumors;
		if (rumors.Count > 0)
		{
			text += "\n\nGERÜCHTE";
			foreach (string rumor in rumors)
				text += "\n• " + rumor;
		}
		int wantedChange = StarCafeGame.Current.LastShiftWantedChange;
		if (StarCafeGame.Current.Wanted > 0 || wantedChange != 0)
		{
			string change = wantedChange == 0 ? "" : (wantedChange > 0 ? $" (+{wantedChange})" : $" (−{-wantedChange})");
			text += $"\n\nFAHNDUNG: {StarCafeGame.Current.Wanted}{change} · {StarCafeGame.WantedStage(StarCafeGame.Current.Wanted)}";
		}

		text += BarSummary();

		text += summary.Saved ? "\n\nSpielstand gespeichert." : "\n\nAchtung: Der Spielstand konnte nicht gespeichert werden.";
		_shiftEndText.Text = text;

		_shiftEndScreen.Visible = true;
		GetTree().Paused = true;
		_shiftEndContinue.GrabFocus();
	}

	/// <summary>"BAR" block of the shift-end screen: what was served, rule breaks, refusals (empty if nothing happened at the bar).</summary>
	private static string BarSummary()
	{
		BarShiftStats bar = StarCafeGame.Current.BarStats;
		if (!bar.Any)
			return "";

		string text = "\n\nBAR: " + bar.Served + " serviert" + (bar.Perfect > 0 ? $" ({bar.Perfect} perfekt)" : "") + $" · Trinkgeld ₡{bar.Tips}";
		if (bar.Left > 0)
			text += $"\n• {bar.Left} Gast/Gäste verärgert gegangen";
		if (bar.RefusedRight > 0)
			text += $"\n• {bar.RefusedRight}× zu Recht abgewiesen (Hausordnung)";
		if (bar.RefusedWrong > 0)
			text += $"\n• {bar.RefusedWrong}× ohne Grund abgewiesen";
		if (bar.RuleBreaks > 0)
			text += $"\n• {bar.RuleBreaks} Verstoß/Verstöße gegen die Hausordnung" + (bar.Fines > 0 ? $" – Bußgeld ₡{bar.Fines}" : "");
		return text;
	}

	private void CloseShiftEnd()
	{
		_shiftEndScreen.Visible = false;
		GetTree().Paused = false;
		StarCafeGame.Current.BeginShift();
	}
}
