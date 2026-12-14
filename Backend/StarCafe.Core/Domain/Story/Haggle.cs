using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Session;

/// <summary>One way to haggle (Data/Story/handel.json → "tactics").</summary>
public sealed class HaggleTactic
{
	public string Id { get; set; }

	/// <summary>Text on the button.</summary>
	public string Label { get; set; }

	/// <summary>Tooltip: what it does, without numbers.</summary>
	public string Hint { get; set; }

	/// <summary>What the hero says.</summary>
	public string Hero { get; set; }

	/// <summary>Price change in credits (negative = cheaper).</summary>
	public int Price { get; set; }

	/// <summary>How much more annoyed the dealer gets (negative = he calms down).</summary>
	public int Annoyance { get; set; }

	/// <summary>Works less once the dealer is annoyed (at <see cref="Haggle.StopsListeningAt"/> or more): only half the discount.</summary>
	public bool Wears { get; set; }

	/// <summary>A bluff: only works while the dealer is calm (annoyance 0); otherwise the price goes up by <see cref="FailPrice"/>.</summary>
	public bool Bluff { get; set; }

	public int FailPrice { get; set; }

	/// <summary>Dealer's face afterwards: neutral, gierig, genervt.</summary>
	public string Mood { get; set; } = "neutral";

	public string FailMood { get; set; } = "gierig";

	/// <summary>Dealer's answers, one per round (the last one repeats).</summary>
	public List<string> Replies { get; set; } = new();

	public List<string> FailReplies { get; set; } = new();

	/// <summary>Floki's remarks from the crate, one per round.</summary>
	public List<string> Floki { get; set; } = new();

	public List<string> FailFloki { get; set; } = new();
}

/// <summary>What happened in one round of haggling.</summary>
public sealed record HaggleTurn(
	HaggleTactic Tactic,
	bool Worked,
	int PriceBefore,
	int PriceAfter,
	string HeroLine,
	string DealerLine,
	string DealerMood,
	string FlokiLine,
	bool Done)
{
	public int Change => PriceAfter - PriceBefore;
}

/// <summary>
/// Haggling for Floki on the black market of Thessk (prologue). A few rounds, each one tactic: point out flaws,
/// stay friendly, threaten to walk away. The price that is left decides the credits the tavern starts with.
/// Rules and texts: Data/Story/handel.json.
/// </summary>
public sealed class Haggle
{
	public const string DataPath = "res://Data/Story/handel.json";

	/// <summary>From this annoyance on, the dealer stops listening to arguments ("wears" tactics give half).</summary>
	public const int StopsListeningAt = 2;

	public const int MaxAnnoyance = 3;

	private static HaggleFile _file;

	private static List<string> _problems;

	private readonly List<HaggleTurn> _turns = new();

	public Haggle()
	{
		HaggleFile file = File;
		Budget = file.Budget;
		StartPrice = file.StartPrice;
		FloorPrice = file.FloorPrice;
		Rounds = file.Rounds;
		Price = StartPrice;
		Annoyance = Math.Clamp(file.StartAnnoyance, 0, MaxAnnoyance);
	}

	/// <summary>Money on the account before buying.</summary>
	public int Budget { get; }

	public int StartPrice { get; }

	/// <summary>The dealer never goes below this.</summary>
	public int FloorPrice { get; }

	public int Rounds { get; }

	public int Price { get; private set; }

	/// <summary>0 = calm … 3 = fed up.</summary>
	public int Annoyance { get; private set; }

	public int Round => _turns.Count;

	public bool Done => _turns.Count >= Rounds;

	public IReadOnlyList<HaggleTurn> Turns => _turns;

	public IReadOnlyList<HaggleTactic> Tactics => File.Tactics;

	/// <summary>Credits left after paying: the money the tavern starts with.</summary>
	public int CreditsAfter => Budget - Price;

	public string DealerMood { get; private set; } = "gierig";

	/// <summary>Dealer's last words when the deal is made, by how well the player did.</summary>
	public string DealLine => DealLineFor(Outcome);

	/// <summary>Floki's verdict on the deal.</summary>
	public string FlokiDealLine => FlokiDealLineFor(Outcome);

	/// <summary>Schnorr's handshake line for an outcome (2 good, 1 ok, 0 bad) – also for the AI haggling.</summary>
	public static string DealLineFor(int outcome) => outcome switch { 2 => Deal.Good, 1 => Deal.Ok, _ => Deal.Bad };

	public static string FlokiDealLineFor(int outcome) => outcome switch { 2 => Deal.FlokiGood, 1 => Deal.FlokiOk, _ => Deal.FlokiBad };

	/// <summary>2 = saved two thirds of what was possible or more, 1 = a third or more, 0 = less.</summary>
	public int Outcome
	{
		get
		{
			int saved = StartPrice - Price;
			int range = Math.Max(1, StartPrice - FloorPrice);
			return saved * 3 >= range * 2 ? 2 : saved * 3 >= range ? 1 : 0;
		}
	}

	private static DealLines Deal => File.Deal ?? new DealLines();

	/// <summary>Problems of the data file (empty when fine). The game still runs with built-in numbers.</summary>
	public static IReadOnlyList<string> Problems
	{
		get
		{
			_ = File;
			return _problems;
		}
	}

	public HaggleTactic Tactic(string id) => Tactics.FirstOrDefault(t => t.Id == id);

	/// <summary>One round. Returns null if the haggling is over or the tactic is unknown.</summary>
	public HaggleTurn Choose(string tacticId)
	{
		HaggleTactic tactic = Tactic(tacticId);
		if (tactic == null || Done)
		{
			return null;
		}
		int round = _turns.Count;
		int before = Price;
		bool worked = !tactic.Bluff || Annoyance <= 0;
		int change;
		if (!worked)
		{
			change = Math.Abs(tactic.FailPrice);
			Annoyance = Math.Clamp(Annoyance + 1, 0, MaxAnnoyance);
		}
		else
		{
			change = tactic.Price;
			if (tactic.Wears && Annoyance >= StopsListeningAt)
			{
				change /= 2;
			}
			Annoyance = Math.Clamp(Annoyance + tactic.Annoyance, 0, MaxAnnoyance);
		}
		// Never below the floor, never above the first price: he would rather keep the junk.
		Price = Math.Clamp(Price + change, FloorPrice, StartPrice);
		DealerMood = worked ? tactic.Mood : tactic.FailMood;

		HaggleTurn turn = new HaggleTurn(
			tactic,
			worked,
			before,
			Price,
			tactic.Hero,
			Pick(worked ? tactic.Replies : tactic.FailReplies, round),
			DealerMood,
			Pick(worked ? tactic.Floki : tactic.FailFloki, round),
			_turns.Count + 1 >= Rounds);
		_turns.Add(turn);
		return turn;
	}

	private static string Pick(List<string> lines, int round) =>
		lines == null || lines.Count == 0 ? "" : lines[Math.Min(round, lines.Count - 1)];

	/// <summary>Loads the file again (tests).</summary>
	public static void Reload()
	{
		_file = null;
		_ = File;
	}

	private static HaggleFile File
	{
		get
		{
			if (_file != null)
			{
				return _file;
			}
			_problems = new List<string>();
			_file = Load(_problems);
			foreach (string problem in _problems)
			{
				GamePlatform.Log.Warn("Handel: " + problem);
			}
			return _file;
		}
	}

	private static HaggleFile Load(List<string> problems)
	{
		string text = GamePlatform.Files.ReadText(DataPath);
		HaggleFile file = null;
		if (text == null)
		{
			problems.Add("Datei fehlt: " + DataPath);
		}
		else
		{
			try
			{
				file = JsonSerializer.Deserialize<HaggleFile>(text, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true,
					ReadCommentHandling = JsonCommentHandling.Skip,
					AllowTrailingCommas = true
				});
			}
			catch (JsonException ex)
			{
				problems.Add($"JSON-Fehler in {DataPath}: {ex.Message}");
			}
		}
		file ??= new HaggleFile();
		file.Tactics = (file.Tactics ?? new List<HaggleTactic>())
			.Where(t =>
			{
				if (t == null || string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Label))
				{
					problems.Add("Taktik ohne id oder label – übersprungen.");
					return false;
				}
				return true;
			})
			.GroupBy(t => t.Id).Select(g => g.First())
			.ToList();
		if (file.Tactics.Count == 0)
		{
			problems.Add("Keine Taktiken: Der Handel hat nur die eingebaute Taktik.");
			file.Tactics.Add(new HaggleTactic { Id = "freundlich", Label = "Freundlich bleiben", Hero = "Machen wir einen fairen Preis.", Price = -10, Annoyance = -1 });
		}
		if (file.Rounds < 1)
		{
			file.Rounds = 3;
		}
		if (file.FloorPrice > file.StartPrice || file.StartPrice > file.Budget)
		{
			problems.Add("Preise passen nicht (floorPrice ≤ startPrice ≤ budget) – eingebaute Zahlen werden benutzt.");
			file.Budget = 330;
			file.StartPrice = 310;
			file.FloorPrice = 240;
		}
		return file;
	}

	private sealed class HaggleFile
	{
		public int Budget { get; set; } = 330;
		public int StartPrice { get; set; } = 310;
		public int FloorPrice { get; set; } = 240;
		public int Rounds { get; set; } = 3;
		public int StartAnnoyance { get; set; } = 1;
		public List<HaggleTactic> Tactics { get; set; } = new();
		public DealLines Deal { get; set; } = new();
	}

	private sealed class DealLines
	{
		public string Good { get; set; } = "Sie ruinieren mich! Abgemacht.";
		public string Ok { get; set; } = "Na schön. Abgemacht.";
		public string Bad { get; set; } = "Ein Vergnügen, mit Ihnen Geschäfte zu machen!";
		public string FlokiGood { get; set; } = "Nicht schlecht.";
		public string FlokiOk { get; set; } = "Geht so.";
		public string FlokiBad { get; set; } = "Zu teuer bezahlt.";
	}
}
