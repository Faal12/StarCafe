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

	/// <summary>The shift-end text grows (week book, radio, rumours): it scrolls when it is taller than this.</summary>
	private const float ShiftEndMaxHeight = 440f;

	private ScrollContainer _shiftEndScroll;

	public override void _Ready()
	{
		_shiftEndContinue.Pressed += CloseShiftEnd;
		// Put the text into a scroll box (the layout in GameHud.tscn has none).
		Node box = _shiftEndText.GetParent();
		int index = _shiftEndText.GetIndex();
		_shiftEndScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		box.RemoveChild(_shiftEndText);
		_shiftEndScroll.AddChild(_shiftEndText);
		_shiftEndText.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		box.AddChild(_shiftEndScroll);
		box.MoveChild(_shiftEndScroll, index);
		Refresh();
	}

	/// <summary>As tall as the text, but not taller than the screen allows.</summary>
	private void FitShiftEndText()
	{
		float height = _shiftEndText.GetCombinedMinimumSize().Y;
		_shiftEndScroll.CustomMinimumSize = new Vector2(0f, Mathf.Min(height, ShiftEndMaxHeight));
		_shiftEndScroll.ScrollVertical = 0;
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
		text += WeekBook(StarCafeGame.Current.LastWeekReport);
		text += MarketBook(StarCafeGame.Current.LastWeekReport);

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
		_shiftEndScroll.CustomMinimumSize = new Vector2(0f, ShiftEndMaxHeight);
		Callable.From(FitShiftEndText).CallDeferred();

		_shiftEndScreen.Visible = true;
		GetTree().Paused = true;
		_shiftEndContinue.GrabFocus();
	}

	/// <summary>Money as "+₡12" / "–₡40" (a dash: the minus sign is not in the UI font and would make the line taller).</summary>
	public static string Money(int amount, bool sign = true) =>
		amount < 0 ? $"–₡{-amount}" : (sign && amount > 0 ? $"+₡{amount}" : $"₡{amount}");

	/// <summary>German name of a cash-book group.</summary>
	public static string CategoryName(LedgerCategory category) => category switch
	{
		LedgerCategory.Verkauf => "Verkauf",
		LedgerCategory.Trinkgeld => "Trinkgeld",
		LedgerCategory.Einkauf => "Einkauf auf dem Markt",
		LedgerCategory.Fixkosten => "Liegegebühr, Energie, Unterhalt",
		LedgerCategory.Ausbau => "Ausbau der Taverne",
		LedgerCategory.Strafen => "Bußgelder und Zinsen",
		_ => "Sonstiges"
	};

	/// <summary>"WOCHENBUCH" block: the cash book grouped, the result, the night delivery and a debt warning.</summary>
	private static string WeekBook(WeekReport report)
	{
		if (report == null || report.Lines.Count == 0)
			return "";

		string text = "\n\nWOCHENBUCH";
		foreach ((LedgerCategory category, int amount) in report.Groups())
		{
			if (amount != 0)
				text += $"\n• {CategoryName(category)}: {Money(amount)}";
		}
		text += $"\nErgebnis der Woche {Money(report.Result)}  ·  Kasse {Money(report.Balance, sign: false)}";
		if (report.Deliveries.Count > 0)
		{
			text += "\nNachtlieferung:";
			foreach (string delivery in report.Deliveries)
				text += "\n  • " + delivery;
		}
		if (report.DebtWeeks > 0)
		{
			int left = StarCafeGame.DebtWeeksBeforeConsequences - report.DebtWeeks;
			text += left > 0
				? $"\n⚠ Die Kasse ist im Minus (Woche {report.DebtWeeks}). Zinsen fällig" + (left == 1 ? " – nächste Woche kostet es Gastrecht." : ".")
				: $"\n⚠ Seit {report.DebtWeeks} Wochen Schulden: die Hafenverwaltung kürzt das Gastrecht.";
		}
		return text;
	}

	/// <summary>"MARKT" block: market news of the new week and big price changes (empty in a quiet week).</summary>
	private static string MarketBook(WeekReport report)
	{
		if (report == null || report.Market.Count == 0)
			return "";

		string text = "\n\nMARKT AM KREUZWEG";
		foreach (string line in report.Market)
			text += "\n• " + line;
		return text + "\nDetails am Lieferterminal (Markt & Händler).";
	}

	/// <summary>"BAR" block of the shift-end screen: what was served, rule breaks, refusals (empty if nothing happened at the bar).</summary>
	private static string BarSummary()
	{
		BarShiftStats bar = StarCafeGame.Current.BarStats;
		if (!bar.Any)
			return "";

		string text = "\n\nBAR: " + bar.Served + " serviert" + (bar.Perfect > 0 ? $" ({bar.Perfect} perfekt)" : "") + $" · Umsatz ₡{bar.Sales} · Trinkgeld ₡{bar.Tips}";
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
