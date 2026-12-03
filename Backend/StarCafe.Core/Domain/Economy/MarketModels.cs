using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace StarCafe.Core.Domain.Money;

/// <summary>A trader the Wirt buys bottles from (Data/Economy/traders.json). Every trader belongs to a faction.</summary>
public sealed class TraderDef
{
	public string Id { get; set; } = "";

	/// <summary>Name of the business, e.g. "Kontor Kraal &amp; Töchter".</summary>
	public string Name { get; set; } = "";

	/// <summary>Who the Wirt deals with, e.g. "Odile Kraals Prokuristin".</summary>
	public string Owner { get; set; } = "";

	/// <summary>Faction name (see <see cref="Reputation.Faction"/>): its standing changes the prices.</summary>
	public string Faction { get; set; } = "";

	/// <summary>One or two letters for the emblem.</summary>
	public string Emblem { get; set; } = "";

	public string Description { get; set; } = "";

	/// <summary>Ingredient id → price factor of this trader (0.8 = 20 % under the list price).</summary>
	public Dictionary<string, double> Goods { get; set; } = new Dictionary<string, double>();

	/// <summary>Bottles per kind the trader has in his hold at most.</summary>
	public int Capacity { get; set; } = 6;

	/// <summary>Bottles per kind that come back every week (times the supply of the market).</summary>
	public int Restock { get; set; } = 2;

	/// <summary>Below this standing with the faction the trader does not deal with the Wirt.</summary>
	public int MinStanding { get; set; } = -60;

	/// <summary>Chance to be at the Kreuzweg in a week (1 = always there).</summary>
	public double Presence { get; set; } = 1.0;

	/// <summary>Surcharge for express delivery (0.5 = +50 %); null = no express.</summary>
	public double? Express { get; set; }

	/// <summary>Contraband: each order raises the wanted level by this much, and deliveries can be seized.</summary>
	public int Wanted { get; set; }

	/// <summary>Faction name → standing change in the first week the Wirt trades here (the rival does not like it).</summary>
	public Dictionary<string, int> Rival { get; set; } = new Dictionary<string, int>();

	/// <summary>What the trader says, by standing level ("Feind" … "Verbuendet"); missing levels use "Neutral".</summary>
	public Dictionary<string, string> Greetings { get; set; } = new Dictionary<string, string>();

	[JsonIgnore]
	public Faction FactionValue { get; set; }

	[JsonIgnore]
	public bool Illegal => Wanted > 0;

	[JsonIgnore]
	public bool HasExpress => Express.HasValue;

	public bool Sells(string ingredientId) => Goods.ContainsKey(ingredientId ?? "");

	public string Greeting(ReputationLevel level)
	{
		if (Greetings.TryGetValue(level.ToString(), out string line) && !string.IsNullOrWhiteSpace(line))
		{
			return line;
		}
		return Greetings.TryGetValue("Neutral", out line) ? line : "";
	}
}

internal sealed class TraderFile
{
	public List<TraderDef> Traders { get; set; } = new List<TraderDef>();
}

/// <summary>
/// A change on the market for some weeks – from an event decision ("market" in Data/Events/events.json)
/// or from market news (Data/Economy/market_events.json). Empty target fields mean "all".
/// </summary>
public sealed class MarketEffectDef
{
	/// <summary>Trader id, e.g. "graue_markt".</summary>
	public string Trader { get; set; } = "";

	/// <summary>Faction name: all traders of this faction.</summary>
	public string Faction { get; set; } = "";

	/// <summary>Ingredient id: this good everywhere (or only at the trader/faction above).</summary>
	public string Good { get; set; } = "";

	/// <summary>Price change, 0.2 = +20 %, -0.15 = −15 %.</summary>
	public double Price { get; set; }

	/// <summary>Change of the supply of the good (−0.4 = much less on the market).</summary>
	public double Supply { get; set; }

	/// <summary>Change of the demand for the good.</summary>
	public double Demand { get; set; }

	/// <summary>The trader(s) refuse to sell to the Wirt.</summary>
	public bool Embargo { get; set; }

	/// <summary>The trader(s) are at the Kreuzweg for sure (e.g. a convoy arrives).</summary>
	public bool Present { get; set; }

	public int Weeks { get; set; } = 3;

	/// <summary>Short line for the ticker and the event summary; empty = written by the game.</summary>
	public string Text { get; set; } = "";
}

/// <summary>Market news that can happen at the start of a week (Data/Economy/market_events.json).</summary>
public sealed class MarketEventDef
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	/// <summary>The news line for the ticker.</summary>
	public string Text { get; set; } = "";

	public int Weight { get; set; } = 1;

	public int MinWeek { get; set; } = 1;

	public List<MarketEffectDef> Effects { get; set; } = new List<MarketEffectDef>();
}

internal sealed class MarketEventFile
{
	public List<MarketEventDef> Events { get; set; } = new List<MarketEventDef>();
}

/// <summary>A market effect that is running (saved with the game).</summary>
public sealed class ActiveMarketEffect
{
	/// <summary>"ereignis" (decision in the tavern) or "markt" (market news).</summary>
	public string Source { get; set; } = "markt";

	/// <summary>The news or event it came from.</summary>
	public string Title { get; set; } = "";

	public string Text { get; set; } = "";

	public string Trader { get; set; } = "";

	public string Faction { get; set; } = "";

	public string Good { get; set; } = "";

	public double Price { get; set; }

	public double Supply { get; set; }

	public double Demand { get; set; }

	public bool Embargo { get; set; }

	public bool Present { get; set; }

	/// <summary>Market week from which it no longer applies.</summary>
	public int EndWeek { get; set; }

	/// <summary>Market id of the news (to not repeat running news).</summary>
	public string NewsId { get; set; } = "";

	public bool FromEvent => Source == "ereignis";
}

/// <summary>One step of how a price comes about: "Ansehen bei der Gilde ×0.91".</summary>
public sealed record PriceFactor(string Label, double Multiplier);

/// <summary>What a bottle of one good costs at one trader right now, and why.</summary>
public sealed record PriceQuote(
	TraderDef Trader,
	IngredientDef Ingredient,
	int Price,
	int ListPrice,
	IReadOnlyList<PriceFactor> Factors,
	int LastPrice,
	int Stock,
	string Blocker,
	bool Express)
{
	public bool CanBuy => Blocker == null;

	/// <summary>Credits more (+) or less (−) than at the start of the week (0 if unknown).</summary>
	public int Change => LastPrice > 0 ? Price - LastPrice : 0;

	/// <summary>Price compared to the list price (1.0 = list price).</summary>
	public double Ratio => ListPrice > 0 ? (double)Price / ListPrice : 1.0;
}

/// <summary>A trader as the terminal shows him: standing, relationship, whether he sells.</summary>
public sealed record TraderStatus(
	TraderDef Trader,
	int Standing,
	ReputationLevel Level,
	int Loyalty,
	string LoyaltyName,
	bool Present,
	bool Weakened,
	string Blocker,
	double StandingFactor,
	double LoyaltyFactor,
	IReadOnlyList<ActiveMarketEffect> Effects)
{
	public bool Open => Blocker == null;

	public string Greeting => Trader.Greeting(Level);
}

/// <summary>Supply, demand and price history of one good on the galactic market.</summary>
public sealed record MarketGood(
	IngredientDef Ingredient,
	double Supply,
	double Demand,
	double Index,
	int ReferencePrice,
	IReadOnlyList<int> History,
	IReadOnlyList<ActiveMarketEffect> Causes)
{
	/// <summary>Reference price a week ago (or the current one if there is no history).</summary>
	public int LastReferencePrice => History.Count >= 2 ? History[^2] : ReferencePrice;
}

/// <summary>Bottles on their way to the tavern (saved with the game).</summary>
public sealed class Shipment
{
	public string Ingredient { get; set; } = "";

	public int Bottles { get; set; }

	public string Trader { get; set; } = "";
}

public sealed class MarketGoodSnapshot
{
	public double Supply { get; set; } = 1.0;

	public double Demand { get; set; } = 1.0;

	/// <summary>Bottles the Wirt bought this week (raises the demand at the end of the week).</summary>
	public int Bought { get; set; }

	/// <summary>Reference price (list price × market) of the last weeks, oldest first.</summary>
	public List<int> History { get; set; } = new List<int>();
}

public sealed class TraderSnapshot
{
	/// <summary>Bottles in the hold per ingredient id.</summary>
	public Dictionary<string, int> Stock { get; set; } = new Dictionary<string, int>();

	/// <summary>Relationship with the Wirt as a customer, 0–100.</summary>
	public int Loyalty { get; set; }

	/// <summary>Credits spent that did not make a whole loyalty point yet.</summary>
	public int LoyaltyCarry { get; set; }

	public bool Present { get; set; } = true;

	public int SpentThisWeek { get; set; }

	public int StandingGivenThisWeek { get; set; }

	public bool TradedThisWeek { get; set; }
}

/// <summary>The market as saved: goods, traders, running effects, prices at the start of the week.</summary>
public sealed class MarketSnapshot
{
	public int Week { get; set; } = 1;

	public Dictionary<string, MarketGoodSnapshot> Goods { get; set; } = new Dictionary<string, MarketGoodSnapshot>();

	public Dictionary<string, TraderSnapshot> Traders { get; set; } = new Dictionary<string, TraderSnapshot>();

	public List<ActiveMarketEffect> Effects { get; set; } = new List<ActiveMarketEffect>();

	/// <summary>"trader|good" → price at the start of the week (for the arrows).</summary>
	public Dictionary<string, int> LastPrices { get; set; } = new Dictionary<string, int>();

	/// <summary>The news lines of the last week change (ticker).</summary>
	public List<string> News { get; set; } = new List<string>();
}

public static class MarketText
{
	/// <summary>"Neukunde", "Kunde", "Stammkunde", "Geschäftsfreund".</summary>
	public static string LoyaltyName(int loyalty) =>
		loyalty >= 75 ? "Geschäftsfreund" :
		loyalty >= 40 ? "Stammkunde" :
		loyalty >= 10 ? "Kunde" :
		"Neukunde";

	/// <summary>"+20 %", "−15 %".</summary>
	public static string Percent(double fraction)
	{
		int percent = (int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero);
		return percent >= 0 ? "+" + percent + " %" : "−" + Math.Abs(percent) + " %";
	}

	public static string Weeks(int weeks) => weeks == 1 ? "1 Woche" : weeks + " Wochen";

	/// <summary>Who an effect is about: "Der Graue Markt", "Silberkiel-Gilde", "Kaldor-Stout" or "alle Händler".</summary>
	public static string Target(string trader, string faction, string good)
	{
		List<string> parts = new List<string>();
		if (!string.IsNullOrWhiteSpace(trader))
		{
			parts.Add(Market.Trader(trader)?.Name ?? trader);
		}
		else if (!string.IsNullOrWhiteSpace(faction))
		{
			parts.Add(EventLibrary.TryFaction(faction, out Faction f) ? FactionInfo.DisplayName(f) : faction);
		}
		if (!string.IsNullOrWhiteSpace(good))
		{
			parts.Add(BarLibrary.Ingredient(good)?.Name ?? good);
		}
		return parts.Count == 0 ? "alle Händler" : string.Join(": ", parts);
	}

	/// <summary>A line written by the game when the data gives no text: "Der Graue Markt: Preise +20 % (3 Wochen)".</summary>
	public static string Describe(MarketEffectDef effect)
	{
		string target = Target(effect.Trader, effect.Faction, effect.Good);
		List<string> what = new List<string>();
		if (effect.Embargo)
		{
			what.Add("verkauft dir nichts");
		}
		if (Math.Abs(effect.Price) >= 0.005)
		{
			what.Add("Preise " + Percent(effect.Price));
		}
		if (effect.Supply <= -0.05)
		{
			what.Add("Ware knapp");
		}
		else if (effect.Supply >= 0.05)
		{
			what.Add("viel Ware");
		}
		if (effect.Demand >= 0.05)
		{
			what.Add("gefragt");
		}
		else if (effect.Demand <= -0.05)
		{
			what.Add("kaum gefragt");
		}
		if (effect.Present)
		{
			what.Add("im Hafen");
		}
		return target + ": " + (what.Count == 0 ? "keine Wirkung" : string.Join(", ", what)) + " (" + Weeks(Math.Max(1, effect.Weeks)) + ")";
	}

	public static IEnumerable<string> Lines(IEnumerable<MarketEffectDef> effects) =>
		effects.Select(e => string.IsNullOrWhiteSpace(e.Text) ? Describe(e) : e.Text + " (" + Weeks(Math.Max(1, e.Weeks)) + ")");
}
