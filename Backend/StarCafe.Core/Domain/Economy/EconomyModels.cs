using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Money;

/// <summary>Where money in the cash book came from or went to (groups of the week report).</summary>
public enum LedgerCategory
{
	/// <summary>Guests paying for their drinks.</summary>
	Verkauf,

	/// <summary>Tips and the calm-hand bonus.</summary>
	Trinkgeld,

	/// <summary>Bottles bought from the traders.</summary>
	Einkauf,

	/// <summary>Docking fee, energy, upkeep of the upgrades.</summary>
	Fixkosten,

	/// <summary>Buying upgrades for the tavern.</summary>
	Ausbau,

	/// <summary>Fines and interest on debts.</summary>
	Strafen,

	/// <summary>Everything else (pockets, events, salvage fee …).</summary>
	Sonstiges
}

/// <summary>An upgrade for the tavern (Data/Economy/upgrades.json).</summary>
public sealed class UpgradeDef
{
	/// <summary>Effects the rules know. Value: number of guests, or a fraction (0.2 = 20 %).</summary>
	public const string EffectGuests = "gaeste";

	public const string EffectPatience = "geduld";

	public const string EffectRush = "andrang";

	public const string EffectSupplier = "einkauf";

	public const string EffectTips = "trinkgeld";

	public static readonly string[] Effects = { EffectGuests, EffectPatience, EffectRush, EffectSupplier, EffectTips };

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Description { get; set; } = "";

	/// <summary>What it costs once.</summary>
	public int Price { get; set; }

	/// <summary>What it costs every week (power, maintenance).</summary>
	public int Upkeep { get; set; }

	public string Effect { get; set; } = "";

	public double Value { get; set; }

	/// <summary>Optional: another upgrade that must be bought first.</summary>
	public string Requires { get; set; }
}

internal sealed class UpgradeFile
{
	public List<UpgradeDef> Upgrades { get; set; } = new List<UpgradeDef>();
}

/// <summary>Result of ordering bottles at the supplier terminal.</summary>
public sealed record StockOrderResult(bool Ok, string Message, int Cost);

/// <summary>Stock, deliveries, upgrades and debts – what the economy keeps between sessions.</summary>
public sealed class EconomySnapshot
{
	/// <summary>Portions on the shelf per ingredient id.</summary>
	public Dictionary<string, int> Stock { get; set; } = new Dictionary<string, int>();

	/// <summary>Old saves only (one supplier): bottles ordered per ingredient id. Now: <see cref="Shipments"/>.</summary>
	public Dictionary<string, int> Pending { get; set; } = new Dictionary<string, int>();

	/// <summary>Bottles ordered for the night delivery, per trader.</summary>
	public List<Shipment> Shipments { get; set; } = new List<Shipment>();

	/// <summary>Traders, supply and demand, running market effects (null in saves from before the market).</summary>
	public MarketSnapshot Market { get; set; }

	public List<string> Upgrades { get; set; } = new List<string>();

	/// <summary>Weeks in a row the shift ended with negative credits.</summary>
	public int DebtWeeks { get; set; }
}

/// <summary>The week report of the shift-end screen: the cash book grouped by category.</summary>
public sealed class WeekReport
{
	public static readonly WeekReport Empty = new WeekReport(new List<LedgerEntry>(), 0, 0, new List<string>());

	public WeekReport(IReadOnlyList<LedgerEntry> lines, int balance, int debtWeeks, IReadOnlyList<string> deliveries, IReadOnlyList<string> market = null)
	{
		Lines = lines;
		Balance = balance;
		DebtWeeks = debtWeeks;
		Deliveries = deliveries;
		Market = market ?? new List<string>();
	}

	/// <summary>Market news of the new week: news, big price changes.</summary>
	public IReadOnlyList<string> Market { get; }

	public IReadOnlyList<LedgerEntry> Lines { get; }

	/// <summary>Credits after all costs of the week.</summary>
	public int Balance { get; }

	/// <summary>Weeks in a row in debt (0 = no debts).</summary>
	public int DebtWeeks { get; }

	/// <summary>What the traders brought overnight ("3× Kaldor-Stout · Kontor …"), or what was seized.</summary>
	public IReadOnlyList<string> Deliveries { get; }

	public int Income => Lines.Where(l => l.Amount > 0).Sum(l => l.Amount);

	public int Expenses => -Lines.Where(l => l.Amount < 0).Sum(l => l.Amount);

	public int Result => Income - Expenses;

	public int Total(LedgerCategory category) => Lines.Where(l => l.Category == category).Sum(l => l.Amount);

	/// <summary>Categories that had any money this week, in the order of <see cref="LedgerCategory"/>.</summary>
	public IEnumerable<(LedgerCategory Category, int Amount)> Groups() =>
		Lines.GroupBy(l => l.Category).OrderBy(g => g.Key).Select(g => (g.Key, g.Sum(l => l.Amount)));
}
