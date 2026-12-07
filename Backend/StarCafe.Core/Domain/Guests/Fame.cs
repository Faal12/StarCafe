using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Guests;

/// <summary>
/// How well known the tavern is (0–100). Fame decides how many guests come in an evening and how many stay at once;
/// the evening itself is planned when the shift starts (<see cref="PlanEvening"/>): a few early guests, the main rush,
/// the late ones – and the factions in proportion to the standing with them.
/// During the shift word of mouth is collected (<see cref="Note"/>: perfect drinks, annoyed guests, broken rules,
/// violence); it changes the fame when the week ends (<see cref="CloseWeek"/>), limited per week.
/// </summary>
internal static class Fame
{
	public const int Max = 100;

	public const int StartValue = 8;

	/// <summary>Most fame a single week can bring …</summary>
	public const int MaxGainPerWeek = 8;

	/// <summary>… and take.</summary>
	public const int MaxLossPerWeek = 10;

	/// <summary>Above this, a week without good talk costs a point: people forget.</summary>
	public const int ForgetAbove = 40;

	public const int HistoryWeeks = 12;

	/// <summary>Seconds a guest waits at a full tavern before turning back.</summary>
	public const double DoorPatience = 35.0;

	/// <summary>Seconds between two guests in a normal evening (shorter in the rush, the conjunction and with the neon sign).</summary>
	public const double BaseGap = 24.0;

	public const int PerfectDrink = 2;

	public const int GoodDrink = 1;

	public const int BadDrink = -1;

	public const int RuleBreak = -1;

	public const int AnnoyedGuest = -2;

	public const int RefusedWrong = -1;

	public const int TurnedAway = -1;

	public static readonly IReadOnlyList<FameLevel> Levels = new List<FameLevel>
	{
		new FameLevel(0, "Unbekannt", 0, 4, 2, "Kaum jemand kennt die Taverne. Ab und zu verirrt sich ein Durchreisender herein."),
		new FameLevel(1, "Geheimtipp", 15, 6, 3, "Am Kreuzweg flüstert man sich den Namen zu."),
		new FameLevel(2, "Bekannt am Kreuzweg", 35, 8, 4, "Wer am Kreuzweg andockt, hat vom Star Café gehört."),
		new FameLevel(3, "Beliebt", 60, 10, 5, "Man verabredet sich hier. Abends wird es voll."),
		new FameLevel(4, "Legende des Sektors", 85, 12, 6, "Piloten fliegen Umwege, nur um hier einen Drink zu nehmen.")
	};

	/// <summary>How often each faction walks in, before standing (the empty string: guests without faction).</summary>
	private static readonly Dictionary<string, int> FactionWeights = new Dictionary<string, int>
	{
		["Silberkiel"] = 2,
		["GraueHaende"] = 2,
		["Sternenwacht"] = 1,
		["Funkenwerkstatt"] = 2,
		["Weitwanderer"] = 2,
		["Soeldner"] = 2,
		["Imperium"] = 1,
		["Rebellen"] = 1,
		[""] = 1
	};

	private static readonly List<FameNote> _notes = new List<FameNote>();

	private static readonly List<int> _history = new List<int> { StartValue };

	public static int Value { get; private set; } = StartValue;

	public static FameLevel Level => LevelFor(Value);

	/// <summary>The next level up, null at the top.</summary>
	public static FameLevel NextLevel => Levels.FirstOrDefault(l => l.From > Value);

	/// <summary>Fame at the end of the last weeks (oldest first, the current value last).</summary>
	public static IReadOnlyList<int> History => _history;

	/// <summary>Word of mouth of this shift so far.</summary>
	public static IReadOnlyList<FameNote> Notes => _notes;

	/// <summary>Sum of this shift's word of mouth, before the weekly limit.</summary>
	public static int Pending => _notes.Sum(n => n.Delta);

	/// <summary>What the last week end did (null before the first one).</summary>
	public static FameReport LastReport { get; private set; }

	public static FameLevel LevelFor(int value) => Levels.Last(l => value >= l.From);

	/// <summary>Collects word of mouth: notes with the same key add up ("3× Perfekter Drink +6").</summary>
	public static void Note(string key, string text, int delta)
	{
		if (delta == 0)
		{
			return;
		}
		FameNote note = _notes.FirstOrDefault(n => n.Key == key);
		if (note == null)
		{
			note = new FameNote { Key = key, Text = text };
			_notes.Add(note);
		}
		note.Delta += delta;
		note.Count++;
	}

	/// <summary>How much more (or less) often guests of this faction come, from the standing with it.</summary>
	public static double FactionFactor(string faction)
	{
		if (!EventLibrary.TryFaction(faction, out Faction value))
		{
			return 1.0;
		}
		return ReputationService.State.LevelOf(value) switch
		{
			ReputationLevel.Feind => 0.15,
			ReputationLevel.Misstrauisch => 0.5,
			ReputationLevel.Wohlwollend => 1.6,
			ReputationLevel.Verbuendet => 2.2,
			_ => 1.0
		};
	}

	/// <summary>A faction for the next guest, weighted by how often it comes and the standing with it.</summary>
	public static string PickFaction()
	{
		List<(string Faction, double Weight)> pool = FactionWeights.Select(p => (p.Key, p.Value * FactionFactor(p.Key))).ToList();
		double roll = GamePlatform.Random.NextDouble() * pool.Sum(p => p.Weight);
		foreach ((string faction, double weight) in pool)
		{
			roll -= weight;
			if (roll <= 0)
			{
				return faction;
			}
		}
		return pool[^1].Faction;
	}

	/// <summary>
	/// Plans tonight: the number of guests from the fame level (more in the conjunction and with the neon sign,
	/// fewer when the tavern is thought unsafe), at most so many at once (more with bar stools, never more than
	/// <paramref name="seats"/>), and their arrival in three waves.
	/// </summary>
	public static EveningPlan PlanEvening(bool conjunction, int seats, double firstDelay = 4.0)
	{
		FameLevel level = Level;
		List<string> reasons = new List<string>();
		int total = level.Guests;
		if (conjunction)
		{
			int extra = (int)Math.Round(level.Guests * 0.5);
			total += extra;
			reasons.Add($"Konjunktion +{extra}");
		}
		double rush = TavernUpgrades.Bonus(UpgradeDef.EffectRush);
		if (rush > 0)
		{
			int extra = Math.Max(1, (int)Math.Round(level.Guests * rush));
			total += extra;
			reasons.Add($"Leuchtreklame +{extra}");
		}
		int gastrecht = ReputationService.State.Gastrecht;
		if (gastrecht < 40)
		{
			int fewer = gastrecht < 20 ? 3 : 2;
			total -= fewer;
			reasons.Add($"Taverne gilt als unsicher –{fewer}");
		}
		total = Math.Max(2, total);

		int atOnce = level.AtOnce + (conjunction ? 1 : 0) + TavernUpgrades.ExtraGuests;
		if (seats > 0)
		{
			atOnce = Math.Min(atOnce, seats);
		}
		atOnce = Math.Max(1, atOnce);

		// three waves: a quarter early, half in the rush, a quarter late
		int early = Math.Max(1, (int)Math.Round(total * 0.25));
		int late = total >= 3 ? Math.Max(1, (int)Math.Round(total * 0.25)) : 0;
		int main = Math.Max(0, total - early - late);
		double gap = BaseGap * (conjunction ? 0.75 : 1.0) * GuestSimulation.RushFactor;
		List<PlannedArrival> arrivals = new List<PlannedArrival>();
		double t = firstDelay;
		void Add(EveningWave wave, int count, double spacing)
		{
			for (int i = 0; i < count; i++)
			{
				arrivals.Add(new PlannedArrival(Math.Round(t, 1), PickFaction(), wave));
				t += spacing * (0.75 + 0.5 * GamePlatform.Random.NextDouble());
			}
		}
		Add(EveningWave.Frueh, early, gap);
		t += gap * 0.5;
		Add(EveningWave.Andrang, main, gap * 0.55);
		t += gap * 0.8;
		Add(EveningWave.Spaet, late, gap * 1.3);
		return new EveningPlan(level, total, atOnce, arrivals, reasons);
	}

	/// <summary>
	/// The week ends: this shift's word of mouth changes the fame (at most <see cref="MaxGainPerWeek"/> up,
	/// <see cref="MaxLossPerWeek"/> down); without good talk a well-known tavern loses a point.
	/// </summary>
	public static FameReport CloseWeek()
	{
		int before = Value;
		int raw = Pending;
		int change = Math.Clamp(raw, -MaxLossPerWeek, MaxGainPerWeek);
		List<string> lines = FameText.Lines(_notes).ToList();
		if (raw > change)
		{
			lines.Add($"Mehr spricht sich in einer Woche nicht herum: höchstens {FameText.Signed(change)}");
		}
		else if (raw < change)
		{
			lines.Add($"Schlimmer wird der Ruf in einer Woche nicht: höchstens {FameText.Signed(change)}");
		}
		if (change <= 0 && change > -MaxLossPerWeek && Value > ForgetAbove)
		{
			change -= 1;
			lines.Add("Ohne neues Gerede vergisst man schnell –1");
		}
		Value = Math.Clamp(Value + change, 0, Max);
		_history.Add(Value);
		while (_history.Count > HistoryWeeks)
		{
			_history.RemoveAt(0);
		}
		LastReport = new FameReport(before, Value, LevelFor(before), Level, lines);
		_notes.Clear();
		return LastReport;
	}

	/// <summary>Sets the fame directly (events, tests).</summary>
	public static void Set(int value)
	{
		Value = Math.Clamp(value, 0, Max);
	}

	public static void Reset()
	{
		Value = StartValue;
		_history.Clear();
		_history.Add(StartValue);
		_notes.Clear();
		LastReport = null;
	}

	public static FameSnapshot Export() => new FameSnapshot { Value = Value, History = _history.ToList() };

	/// <summary>Restores the fame; an older save without it starts fresh.</summary>
	public static void Import(FameSnapshot snapshot)
	{
		Reset();
		if (snapshot == null)
		{
			return;
		}
		Value = Math.Clamp(snapshot.Value, 0, Max);
		_history.Clear();
		_history.AddRange(snapshot.History.Count > 0 ? snapshot.History.TakeLast(HistoryWeeks) : new[] { Value });
	}
}
