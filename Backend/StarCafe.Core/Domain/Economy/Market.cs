using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Money;

/// <summary>
/// The market at the Kreuzweg: several traders of different factions sell bottles (Data/Economy/traders.json).
///
/// A bottle's price at a trader is the list price (portion price × portions) times:
///   the trader's own price for the good, the galactic market (demand ÷ supply), how empty his hold is,
///   the standing with his faction (±25 %), how good a customer the Wirt is (up to −10 %),
///   a dead key figure (+20 %), running market effects (events, news), the cold store, express.
///
/// Supply and demand of every good move every week: they drift back to normal, wobble a little,
/// the Wirt's own buying raises the demand, a conjunction makes alcohol sought after, news and decisions push them.
/// Each order also changes the relationship: loyalty with the trader, a little standing with his faction,
/// trouble with the rival faction, the wanted level for contraband.
/// </summary>
internal static class Market
{
	private const string TradersPath = "res://Data/Economy/traders.json";

	private const string EventsPath = "res://Data/Economy/market_events.json";

	/// <summary>Standing ±100 makes prices ∓25 %.</summary>
	public const double StandingWeight = 0.25;

	/// <summary>Loyalty 100 makes prices 10 % cheaper.</summary>
	public const double LoyaltyDiscount = 0.10;

	public const int MaxLoyalty = 100;

	/// <summary>One loyalty point per this many credits spent at a trader.</summary>
	public const int CreditsPerLoyalty = 8;

	/// <summary>Loyalty lost in a week without an order.</summary>
	public const int LoyaltyDecay = 3;

	/// <summary>One standing point with the trader's faction per this many credits in a week …</summary>
	public const int CreditsPerStanding = 60;

	/// <summary>… but at most this many per trader and week.</summary>
	public const int MaxStandingPerWeek = 2;

	/// <summary>An empty hold makes the trader's price up to 35 % higher.</summary>
	public const double ScarcityWeight = 0.35;

	/// <summary>A dead key figure: the successor charges more.</summary>
	public const double WeakenedSurcharge = 0.2;

	/// <summary>Every bottle the Wirt buys raises the demand for the good this much.</summary>
	public const double DemandPerBottle = 0.03;

	/// <summary>During a conjunction alcohol is much sought after.</summary>
	public const double ConjunctionDemand = 0.25;

	public const double MinIndex = 0.55;

	public const double MaxIndex = 1.9;

	/// <summary>Chance of new market news at a week change, while fewer than <see cref="MaxNews"/> run.</summary>
	public const double NewsChance = 0.45;

	public const int MaxNews = 2;

	public const int HistoryWeeks = 12;

	/// <summary>Chance a contraband delivery is seized: base + wanted level ÷ 250 (at most 50 %).</summary>
	public const double SeizeBase = 0.05;

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	private static List<TraderDef> _traders;

	private static List<MarketEventDef> _events;

	private static readonly Dictionary<string, MarketGoodSnapshot> _goods = new Dictionary<string, MarketGoodSnapshot>();

	private static readonly Dictionary<string, TraderSnapshot> _state = new Dictionary<string, TraderSnapshot>();

	private static readonly List<ActiveMarketEffect> _effects = new List<ActiveMarketEffect>();

	private static readonly Dictionary<string, int> _lastPrices = new Dictionary<string, int>();

	private static readonly List<string> _news = new List<string>();

	static Market()
	{
		Reset();
	}

	/// <summary>Market weeks since the start (counts week changes; effects end by it).</summary>
	public static int Week { get; private set; } = 1;

	public static IReadOnlyList<TraderDef> Traders => _traders ??= LoadTraders();

	public static IReadOnlyList<MarketEventDef> MarketEvents => _events ??= LoadEvents();

	public static TraderDef Trader(string id) => Traders.FirstOrDefault(t => t.Id == id);

	public static IEnumerable<TraderDef> TradersFor(string ingredientId) => Traders.Where(t => t.Sells(ingredientId));

	/// <summary>Running effects, newest first.</summary>
	public static IReadOnlyList<ActiveMarketEffect> Effects => _effects.AsEnumerable().Reverse().ToList();

	/// <summary>The news of the last week change.</summary>
	public static IReadOnlyList<string> News => _news;

	/// <summary>Weeks an effect still runs (this one included).</summary>
	public static int WeeksLeft(ActiveMarketEffect effect) => Math.Max(0, effect.EndWeek - Week);

	// ---- traders ----

	public static TraderStatus Status(string traderId)
	{
		TraderDef trader = Trader(traderId);
		if (trader == null)
		{
			return null;
		}
		ReputationState rep = ReputationService.State;
		int standing = rep.Get(trader.FactionValue);
		TraderSnapshot state = State(trader);
		List<ActiveMarketEffect> effects = _effects.Where(e => Hits(e, trader, null)).ToList();
		bool present = state.Present || effects.Any(e => e.Present);
		return new TraderStatus(
			trader,
			standing,
			rep.LevelOf(trader.FactionValue),
			state.Loyalty,
			MarketText.LoyaltyName(state.Loyalty),
			present,
			rep.IsWeakened(trader.FactionValue),
			Blocker(trader, standing, present, effects),
			StandingFactor(standing),
			LoyaltyFactor(state.Loyalty),
			effects);
	}

	public static double StandingFactor(int standing) => 1.0 - StandingWeight * Math.Clamp(standing, ReputationState.MinValue, ReputationState.MaxValue) / 100.0;

	public static double LoyaltyFactor(int loyalty) => 1.0 - LoyaltyDiscount * Math.Clamp(loyalty, 0, MaxLoyalty) / MaxLoyalty;

	private static string Blocker(TraderDef trader, int standing, bool present, List<ActiveMarketEffect> effects)
	{
		ActiveMarketEffect embargo = effects.FirstOrDefault(e => e.Embargo && string.IsNullOrWhiteSpace(e.Good));
		if (embargo != null)
		{
			return $"Embargo ({embargo.Title}) – noch {MarketText.Weeks(WeeksLeft(embargo))}.";
		}
		if (!present)
		{
			return "Nicht am Kreuzweg – vielleicht nächste Woche.";
		}
		if (standing < trader.MinStanding)
		{
			return $"Handelt nicht mit dir: Ansehen bei {FactionInfo.DisplayName(trader.FactionValue)} {standing}, nötig {trader.MinStanding}.";
		}
		return null;
	}

	// ---- prices ----

	/// <summary>List price of a bottle: portion price × portions per bottle.</summary>
	public static int ListPrice(IngredientDef ingredient) => ingredient == null ? 0 : ingredient.Price * BarStock.PortionsPerBottle;

	/// <summary>What a bottle costs at this trader right now, with every factor (null if he does not sell it).</summary>
	public static PriceQuote Quote(string traderId, string ingredientId, bool express = false)
	{
		TraderDef trader = Trader(traderId);
		IngredientDef ingredient = BarLibrary.Ingredient(ingredientId);
		if (trader == null || ingredient == null || !trader.Sells(ingredientId) || !BarStock.IsStocked(ingredient))
		{
			return null;
		}
		TraderStatus status = Status(traderId);
		TraderSnapshot state = State(trader);
		int stock = state.Stock.TryGetValue(ingredientId, out int n) ? n : 0;
		int listPrice = ListPrice(ingredient);

		List<PriceFactor> factors = new List<PriceFactor>();
		double own = trader.Goods[ingredientId];
		factors.Add(new PriceFactor(own < 1.0 ? "Günstige Quelle" : own > 1.0 ? "Aufschlag des Händlers" : "Händlerpreis", own));
		factors.Add(new PriceFactor("Marktlage (Nachfrage ÷ Angebot)", Index(ingredientId)));
		double scarcity = 1.0 + ScarcityWeight * (1.0 - Math.Clamp(stock / (double)Math.Max(1, trader.Capacity), 0.0, 1.0));
		factors.Add(new PriceFactor("Laderaum des Händlers", scarcity));
		factors.Add(new PriceFactor("Ansehen bei " + FactionInfo.DisplayName(trader.FactionValue), status.StandingFactor));
		factors.Add(new PriceFactor(status.LoyaltyName, status.LoyaltyFactor));
		if (status.Weakened)
		{
			factors.Add(new PriceFactor(FactionInfo.KeyFigure(trader.FactionValue) + " ist tot", 1.0 + WeakenedSurcharge));
		}
		foreach (ActiveMarketEffect effect in _effects.Where(e => Math.Abs(e.Price) > 0.0001 && Hits(e, trader, ingredientId)))
		{
			factors.Add(new PriceFactor(effect.Title, Math.Max(0.1, 1.0 + effect.Price)));
		}
		double cold = TavernUpgrades.Bonus(UpgradeDef.EffectSupplier);
		if (cold > 0)
		{
			factors.Add(new PriceFactor("Kühllager", 1.0 - cold));
		}
		if (express && trader.HasExpress)
		{
			factors.Add(new PriceFactor("Express", 1.0 + trader.Express.Value));
		}

		double price = listPrice;
		foreach (PriceFactor factor in factors)
		{
			price *= factor.Multiplier;
		}
		int final = Math.Max(1, (int)Math.Round(price, MidpointRounding.AwayFromZero));

		string blocker = status.Blocker;
		ActiveMarketEffect goodEmbargo = _effects.FirstOrDefault(e => e.Embargo && !string.IsNullOrWhiteSpace(e.Good) && Hits(e, trader, ingredientId));
		if (blocker == null && goodEmbargo != null)
		{
			blocker = $"Gesperrt ({goodEmbargo.Title}).";
		}
		if (blocker == null && express && !trader.HasExpress)
		{
			blocker = "Kein Express bei diesem Händler.";
		}
		if (blocker == null && stock <= 0)
		{
			blocker = "Ausverkauft – Nachschub nächste Woche.";
		}
		int last = express ? 0 : _lastPrices.TryGetValue(Key(trader.Id, ingredientId), out int l) ? l : 0;
		return new PriceQuote(trader, ingredient, final, listPrice, factors, last, stock, blocker, express && trader.HasExpress);
	}

	/// <summary>All offers for a good, cheapest first (also those the Wirt cannot take right now).</summary>
	public static List<PriceQuote> QuotesFor(string ingredientId, bool express = false) =>
		TradersFor(ingredientId).Select(t => Quote(t.Id, ingredientId, express)).Where(q => q != null)
			.OrderBy(q => q.CanBuy ? 0 : 1).ThenBy(q => q.Price).ToList();

	/// <summary>The cheapest offer the Wirt can take now, or null.</summary>
	public static PriceQuote Best(string ingredientId, bool express = false) =>
		QuotesFor(ingredientId, express).FirstOrDefault(q => q.CanBuy);

	// ---- supply and demand ----

	public static MarketGood Good(string ingredientId)
	{
		IngredientDef ingredient = BarLibrary.Ingredient(ingredientId);
		if (ingredient == null || !_goods.TryGetValue(ingredientId, out MarketGoodSnapshot good))
		{
			return null;
		}
		List<ActiveMarketEffect> causes = _effects.Where(e => !string.IsNullOrWhiteSpace(e.Good) && e.Good == ingredientId).ToList();
		return new MarketGood(ingredient, EffectiveSupply(ingredientId), EffectiveDemand(ingredient), Index(ingredientId),
			ReferencePrice(ingredient), good.History.ToList(), causes);
	}

	/// <summary>Price level of a good on the market: (demand ÷ supply)^0.7, between 0.55 and 1.9.</summary>
	public static double Index(string ingredientId)
	{
		IngredientDef ingredient = BarLibrary.Ingredient(ingredientId);
		if (ingredient == null || !_goods.ContainsKey(ingredientId))
		{
			return 1.0;
		}
		double ratio = EffectiveDemand(ingredient) / Math.Max(0.2, EffectiveSupply(ingredientId));
		return Math.Clamp(Math.Pow(ratio, 0.7), MinIndex, MaxIndex);
	}

	public static int ReferencePrice(IngredientDef ingredient) =>
		Math.Max(1, (int)Math.Round(ListPrice(ingredient) * Index(ingredient.Id), MidpointRounding.AwayFromZero));

	private static double EffectiveSupply(string ingredientId)
	{
		double supply = _goods.TryGetValue(ingredientId, out MarketGoodSnapshot g) ? g.Supply : 1.0;
		supply += _effects.Where(e => e.Good == ingredientId && string.IsNullOrWhiteSpace(e.Trader) && string.IsNullOrWhiteSpace(e.Faction)).Sum(e => e.Supply);
		return Math.Clamp(supply, 0.2, 2.5);
	}

	private static double EffectiveDemand(IngredientDef ingredient)
	{
		double demand = _goods.TryGetValue(ingredient.Id, out MarketGoodSnapshot g) ? g.Demand : 1.0;
		demand += _effects.Where(e => e.Good == ingredient.Id && string.IsNullOrWhiteSpace(e.Trader) && string.IsNullOrWhiteSpace(e.Faction)).Sum(e => e.Demand);
		if (ingredient.Alcohol && GameSession.Clock.ConjunctionShift)
		{
			demand += ConjunctionDemand;
		}
		return Math.Clamp(demand, 0.2, 2.5);
	}

	// ---- buying ----

	/// <summary>
	/// Buys bottles at a trader. Paid at once (no credit). Normal orders come with the night delivery,
	/// express (where the trader offers it) is on the shelf right away. Changes loyalty, standing and wanted level.
	/// </summary>
	public static StockOrderResult Order(string traderId, string ingredientId, int bottles, bool express)
	{
		TraderDef trader = Trader(traderId);
		IngredientDef ingredient = BarLibrary.Ingredient(ingredientId);
		if (trader == null)
		{
			return new StockOrderResult(false, "Unbekannter Händler.", 0);
		}
		if (!BarStock.IsStocked(ingredient) || !trader.Sells(ingredientId))
		{
			return new StockOrderResult(false, $"Das führt {trader.Name} nicht.", 0);
		}
		if (bottles <= 0)
		{
			return new StockOrderResult(false, "Wie viele Flaschen?", 0);
		}
		PriceQuote quote = Quote(traderId, ingredientId, express);
		if (!quote.CanBuy)
		{
			return new StockOrderResult(false, quote.Blocker, 0);
		}
		if (bottles > quote.Stock)
		{
			return new StockOrderResult(false, $"{trader.Name} hat nur noch {quote.Stock} Flasche(n) {ingredient.Name}.", 0);
		}
		if (bottles > BarStock.FreeShelf(ingredientId))
		{
			return new StockOrderResult(false, $"Kein Platz im Regal: höchstens {BarStock.MaxBottles} Flaschen {ingredient.Name}.", 0);
		}
		int cost = quote.Price * bottles;
		string what = bottles == 1 ? "1 Flasche " + ingredient.Name : $"{bottles} Flaschen {ingredient.Name}";
		if (!PlayerState.TrySpend(cost, $"{trader.Name}: {what}" + (express ? " (Express)" : ""), LedgerCategory.Einkauf))
		{
			return new StockOrderResult(false, $"Zu wenig Credits (₡{cost} nötig). Kein Händler am Kreuzweg gibt Kredit.", 0);
		}

		TraderSnapshot state = State(trader);
		state.Stock[ingredientId] = quote.Stock - bottles;
		_goods[ingredientId].Bought += bottles;
		if (express)
		{
			BarStock.AddPortions(ingredientId, bottles * BarStock.PortionsPerBottle);
		}
		else
		{
			BarStock.Ship(ingredientId, bottles, trader.Id);
		}
		string relation = Relate(trader, state, cost);

		string message = express ? what + " – per Express schon im Regal." : what + " – kommt mit der Nachtlieferung.";
		if (relation != null)
		{
			message += " " + relation;
		}
		Economy.RaiseChanged();
		return new StockOrderResult(true, message, cost);
	}

	/// <summary>What an order does to the relationship. Returns a short note or null.</summary>
	private static string Relate(TraderDef trader, TraderSnapshot state, int cost)
	{
		ReputationState rep = ReputationService.State;
		List<string> notes = new List<string>();

		int points = (state.LoyaltyCarry + cost) / CreditsPerLoyalty;
		state.LoyaltyCarry = (state.LoyaltyCarry + cost) % CreditsPerLoyalty;
		string before = MarketText.LoyaltyName(state.Loyalty);
		state.Loyalty = Math.Min(MaxLoyalty, state.Loyalty + points);
		string after = MarketText.LoyaltyName(state.Loyalty);
		if (after != before)
		{
			notes.Add($"{trader.Owner}: Du bist jetzt {after}.");
		}

		state.SpentThisWeek += cost;
		int standing = Math.Min(MaxStandingPerWeek, state.SpentThisWeek / CreditsPerStanding) - state.StandingGivenThisWeek;
		if (standing > 0)
		{
			state.StandingGivenThisWeek += standing;
			rep.Change(trader.FactionValue, standing, "Guter Kunde bei " + trader.Name, applyRivalry: false);
			notes.Add($"{FactionInfo.DisplayName(trader.FactionValue)} +{standing}.");
		}

		if (!state.TradedThisWeek)
		{
			foreach ((string name, int delta) in trader.Rival)
			{
				if (delta != 0 && EventLibrary.TryFaction(name, out Faction rival))
				{
					rep.Change(rival, delta, "Handel mit " + trader.Name, applyRivalry: false);
					notes.Add($"{FactionInfo.DisplayName(rival)} {(delta > 0 ? "+" : "−")}{Math.Abs(delta)}.");
				}
			}
		}
		state.TradedThisWeek = true;

		if (trader.Wanted > 0)
		{
			MemoryService.ChangeWanted(trader.Wanted, "Schmuggelware bei " + trader.Name);
			notes.Add($"Fahndung +{trader.Wanted}.");
		}
		return notes.Count == 0 ? null : string.Join(" ", notes);
	}

	/// <summary>The night delivery. Contraband can be seized by the Sternenwacht. Returns lines for the week report.</summary>
	public static List<string> Deliver()
	{
		List<string> lines = new List<string>();
		foreach (Shipment shipment in BarStock.TakeShipments())
		{
			IngredientDef ingredient = BarLibrary.Ingredient(shipment.Ingredient);
			TraderDef trader = Trader(shipment.Trader);
			string what = $"{shipment.Bottles}× {ingredient?.Name ?? shipment.Ingredient}";
			if (trader != null && trader.Illegal && GamePlatform.Random.NextDouble() < SeizeChance)
			{
				MemoryService.ChangeWanted(2, "Schmuggelware in der Nachtlieferung");
				lines.Add($"Beschlagnahmt: {what} von {trader.Name} – die Sternenwacht hat die Kisten abgefangen.");
				GameNotices.Raise($"Die Sternenwacht hat deine Lieferung von {trader.Name} beschlagnahmt.");
				continue;
			}
			BarStock.AddPortions(shipment.Ingredient, shipment.Bottles * BarStock.PortionsPerBottle);
			lines.Add(trader == null ? what : $"{what} · {trader.Name}");
		}
		return lines;
	}

	/// <summary>Chance that a contraband delivery is seized right now.</summary>
	public static double SeizeChance => Math.Min(0.5, SeizeBase + MemoryService.Wanted / 250.0);

	// ---- the week changes ----

	/// <summary>
	/// A new market week: prices of the old week are kept for the arrows, supply and demand move,
	/// effects end, maybe new market news, traders restock and come or go. Returns the news for the report.
	/// </summary>
	public static List<string> AdvanceWeek()
	{
		RememberPrices();
		Dictionary<string, int> before = _goods.Keys.ToDictionary(id => id, id => ReferencePrice(BarLibrary.Ingredient(id)));

		Week++;
		IRandom random = GamePlatform.Random;
		foreach ((string id, MarketGoodSnapshot good) in _goods)
		{
			Drift(good, random.NextDouble, good.Bought);
			good.Bought = 0;
		}
		_effects.RemoveAll(e => e.EndWeek <= Week);

		_news.Clear();
		int running = _effects.Where(e => !e.FromEvent).Select(e => e.NewsId).Distinct().Count();
		if (running < MaxNews && random.NextDouble() < NewsChance)
		{
			MarketEventDef news = PickNews(random);
			if (news != null)
			{
				Start(news.Effects, news.Title, "markt", news.Id);
				_news.Add($"{news.Title}: {news.Text}");
			}
		}

		foreach (TraderDef trader in Traders)
		{
			TraderSnapshot state = State(trader);
			state.Present = trader.Presence >= 1.0 || random.NextDouble() < trader.Presence;
			bool weakened = ReputationService.State.IsWeakened(trader.FactionValue);
			foreach (string id in trader.Goods.Keys)
			{
				if (!_goods.ContainsKey(id))
				{
					continue;
				}
				double supply = EffectiveSupply(id) + _effects.Where(e => e.Supply != 0 && Hits(e, trader, id) && (!string.IsNullOrWhiteSpace(e.Trader) || !string.IsNullOrWhiteSpace(e.Faction))).Sum(e => e.Supply);
				int restock = (int)Math.Round(trader.Restock * Math.Clamp(supply, 0.0, 2.0) * (weakened ? 0.5 : 1.0), MidpointRounding.AwayFromZero);
				int have = state.Stock.TryGetValue(id, out int n) ? n : 0;
				state.Stock[id] = Math.Clamp(have + restock, 0, trader.Capacity);
			}
			if (!state.TradedThisWeek)
			{
				state.Loyalty = Math.Max(0, state.Loyalty - LoyaltyDecay);
			}
			state.TradedThisWeek = false;
			state.SpentThisWeek = 0;
			state.StandingGivenThisWeek = 0;
		}

		foreach ((string id, MarketGoodSnapshot good) in _goods)
		{
			int now = ReferencePrice(BarLibrary.Ingredient(id));
			good.History.Add(now);
			if (good.History.Count > HistoryWeeks)
			{
				good.History.RemoveAt(0);
			}
			int old = before[id];
			if (old > 0 && Math.Abs(now - old) / (double)old >= 0.15)
			{
				_news.Add($"{BarLibrary.Ingredient(id).Name} {MarketText.Percent((now - old) / (double)old)} (jetzt ₡{now} je Flasche)");
			}
		}
		Economy.RaiseChanged();
		return _news.ToList();
	}

	/// <summary>Supply and demand of one good drift back to normal and wobble; the Wirt's buying raises the demand.</summary>
	private static void Drift(MarketGoodSnapshot good, Func<double> next, int bought)
	{
		good.Supply += (1.0 - good.Supply) * 0.3 + (next() - 0.5) * 0.16;
		good.Demand += (1.0 - good.Demand) * 0.4 + (next() - 0.5) * 0.14 + bought * DemandPerBottle;
		good.Supply = Math.Clamp(good.Supply, 0.4, 1.8);
		good.Demand = Math.Clamp(good.Demand, 0.4, 2.0);
	}

	private static MarketEventDef PickNews(IRandom random)
	{
		HashSet<string> running = _effects.Select(e => e.NewsId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
		List<MarketEventDef> pool = MarketEvents.Where(e => e.MinWeek <= Week && !running.Contains(e.Id) && e.Weight > 0).ToList();
		if (pool.Count == 0)
		{
			return null;
		}
		int roll = random.Range(1, pool.Sum(e => e.Weight));
		foreach (MarketEventDef e in pool)
		{
			roll -= e.Weight;
			if (roll <= 0)
			{
				return e;
			}
		}
		return pool[^1];
	}

	// ---- effects ----

	/// <summary>Effects of a decision in the tavern ("market" of an event outcome). Returns lines for the summary.</summary>
	public static List<string> ApplyEventEffects(IReadOnlyList<MarketEffectDef> effects, string title)
	{
		if (effects == null || effects.Count == 0)
		{
			return new List<string>();
		}
		Start(effects, title, "ereignis", "");
		Economy.RaiseChanged();
		return MarketText.Lines(effects).Select(l => "Markt: " + l).ToList();
	}

	private static void Start(IEnumerable<MarketEffectDef> effects, string title, string source, string newsId)
	{
		foreach (MarketEffectDef def in effects)
		{
			_effects.Add(new ActiveMarketEffect
			{
				Source = source,
				Title = title,
				Text = string.IsNullOrWhiteSpace(def.Text) ? MarketText.Describe(def) : def.Text,
				Trader = def.Trader ?? "",
				Faction = def.Faction ?? "",
				Good = def.Good ?? "",
				Price = def.Price,
				Supply = def.Supply,
				Demand = def.Demand,
				Embargo = def.Embargo,
				Present = def.Present,
				EndWeek = Week + Math.Max(1, def.Weeks),
				NewsId = newsId
			});
		}
	}

	/// <summary>Does the effect apply to this trader (and good, if given)?</summary>
	private static bool Hits(ActiveMarketEffect effect, TraderDef trader, string good)
	{
		if (!string.IsNullOrWhiteSpace(effect.Trader) && effect.Trader != trader.Id)
		{
			return false;
		}
		if (!string.IsNullOrWhiteSpace(effect.Faction) && (!EventLibrary.TryFaction(effect.Faction, out Faction f) || f != trader.FactionValue))
		{
			return false;
		}
		if (good == null)
		{
			// trader-wide question: only effects without a good, or goods he sells
			return string.IsNullOrWhiteSpace(effect.Good) || trader.Sells(effect.Good);
		}
		return string.IsNullOrWhiteSpace(effect.Good) || effect.Good == good;
	}

	/// <summary>Problem with an effect in the data, or null (used by the event check too).</summary>
	public static string Validate(MarketEffectDef effect)
	{
		if (effect == null)
		{
			return "leerer Eintrag";
		}
		if (!string.IsNullOrWhiteSpace(effect.Trader) && Trader(effect.Trader) == null)
		{
			return $"Händler \"{effect.Trader}\" unbekannt";
		}
		if (!string.IsNullOrWhiteSpace(effect.Faction) && !EventLibrary.TryFaction(effect.Faction, out _))
		{
			return $"Fraktion \"{effect.Faction}\" unbekannt";
		}
		if (!string.IsNullOrWhiteSpace(effect.Good) && !BarStock.IsStocked(BarLibrary.Ingredient(effect.Good)))
		{
			return $"Ware \"{effect.Good}\" unbekannt oder nicht käuflich";
		}
		if (effect.Weeks <= 0)
		{
			return "\"weeks\" muss mindestens 1 sein";
		}
		if (effect.Price <= -0.9)
		{
			return "\"price\" darf nicht unter -0.9 liegen";
		}
		return null;
	}

	// ---- state ----

	private static TraderSnapshot State(TraderDef trader)
	{
		if (!_state.TryGetValue(trader.Id, out TraderSnapshot state))
		{
			state = NewTrader(trader);
			_state[trader.Id] = state;
		}
		return state;
	}

	private static TraderSnapshot NewTrader(TraderDef trader)
	{
		TraderSnapshot state = new TraderSnapshot { Present = true };
		foreach (string id in trader.Goods.Keys)
		{
			state.Stock[id] = trader.Capacity;
		}
		return state;
	}

	private static string Key(string trader, string good) => trader + "|" + good;

	private static void RememberPrices()
	{
		_lastPrices.Clear();
		foreach (TraderDef trader in Traders)
		{
			foreach (string id in trader.Goods.Keys)
			{
				PriceQuote quote = Quote(trader.Id, id);
				if (quote != null)
				{
					_lastPrices[Key(trader.Id, id)] = quote.Price;
				}
			}
		}
	}

	/// <summary>A new game: every trader full, the market with a made-up past (always the same) so the charts are not empty.</summary>
	public static void Reset()
	{
		Week = 1;
		_goods.Clear();
		_state.Clear();
		_effects.Clear();
		_lastPrices.Clear();
		_news.Clear();
		Random past = new Random(1847);
		foreach (IngredientDef ingredient in BarStock.StockedIngredients)
		{
			MarketGoodSnapshot good = new MarketGoodSnapshot();
			_goods[ingredient.Id] = good;
			for (int i = 0; i < HistoryWeeks; i++)
			{
				Drift(good, past.NextDouble, 0);
				good.History.Add(Math.Max(1, (int)Math.Round(ListPrice(ingredient) * Math.Clamp(Math.Pow(good.Demand / good.Supply, 0.7), MinIndex, MaxIndex), MidpointRounding.AwayFromZero)));
			}
		}
		foreach (TraderDef trader in Traders)
		{
			_state[trader.Id] = NewTrader(trader);
		}
		// The last point of the made-up past is today's price.
		foreach ((string id, MarketGoodSnapshot good) in _goods)
		{
			good.History[^1] = ReferencePrice(BarLibrary.Ingredient(id));
		}
		RememberPricesFromHistory();
	}

	/// <summary>Arrows at the start: compare with the reference price of the week before.</summary>
	private static void RememberPricesFromHistory()
	{
		_lastPrices.Clear();
		foreach (TraderDef trader in Traders)
		{
			foreach (string id in trader.Goods.Keys)
			{
				PriceQuote quote = Quote(trader.Id, id);
				MarketGood good = Good(id);
				if (quote == null || good == null || good.ReferencePrice <= 0)
				{
					continue;
				}
				_lastPrices[Key(trader.Id, id)] = Math.Max(1, (int)Math.Round(quote.Price * good.LastReferencePrice / (double)good.ReferencePrice, MidpointRounding.AwayFromZero));
			}
		}
	}

	public static MarketSnapshot Export() => new MarketSnapshot
	{
		Week = Week,
		Goods = _goods.ToDictionary(p => p.Key, p => new MarketGoodSnapshot { Supply = p.Value.Supply, Demand = p.Value.Demand, Bought = p.Value.Bought, History = p.Value.History.ToList() }),
		Traders = _state.ToDictionary(p => p.Key, p => new TraderSnapshot
		{
			Stock = new Dictionary<string, int>(p.Value.Stock),
			Loyalty = p.Value.Loyalty,
			LoyaltyCarry = p.Value.LoyaltyCarry,
			Present = p.Value.Present,
			SpentThisWeek = p.Value.SpentThisWeek,
			StandingGivenThisWeek = p.Value.StandingGivenThisWeek,
			TradedThisWeek = p.Value.TradedThisWeek
		}),
		Effects = _effects.ToList(),
		LastPrices = new Dictionary<string, int>(_lastPrices),
		News = _news.ToList()
	};

	/// <summary>Null (saves from before the market): a fresh market. Unknown traders and goods are dropped, new ones start full.</summary>
	public static void Import(MarketSnapshot snapshot)
	{
		Reset();
		if (snapshot == null)
		{
			return;
		}
		Week = Math.Max(1, snapshot.Week);
		foreach ((string id, MarketGoodSnapshot good) in snapshot.Goods ?? new Dictionary<string, MarketGoodSnapshot>())
		{
			if (_goods.ContainsKey(id) && good != null)
			{
				_goods[id] = new MarketGoodSnapshot
				{
					Supply = Math.Clamp(good.Supply, 0.2, 2.5),
					Demand = Math.Clamp(good.Demand, 0.2, 2.5),
					Bought = Math.Max(0, good.Bought),
					History = (good.History ?? new List<int>()).Where(p => p > 0).TakeLast(HistoryWeeks).ToList()
				};
				if (_goods[id].History.Count == 0)
				{
					_goods[id].History.Add(ReferencePrice(BarLibrary.Ingredient(id)));
				}
			}
		}
		foreach (TraderDef trader in Traders)
		{
			if (snapshot.Traders == null || !snapshot.Traders.TryGetValue(trader.Id, out TraderSnapshot saved) || saved == null)
			{
				continue;
			}
			TraderSnapshot state = NewTrader(trader);
			foreach (string id in trader.Goods.Keys)
			{
				if (saved.Stock != null && saved.Stock.TryGetValue(id, out int n))
				{
					state.Stock[id] = Math.Clamp(n, 0, trader.Capacity);
				}
			}
			state.Loyalty = Math.Clamp(saved.Loyalty, 0, MaxLoyalty);
			state.LoyaltyCarry = Math.Max(0, saved.LoyaltyCarry);
			state.Present = saved.Present;
			state.SpentThisWeek = Math.Max(0, saved.SpentThisWeek);
			state.StandingGivenThisWeek = Math.Max(0, saved.StandingGivenThisWeek);
			state.TradedThisWeek = saved.TradedThisWeek;
			_state[trader.Id] = state;
		}
		_effects.Clear();
		_effects.AddRange((snapshot.Effects ?? new List<ActiveMarketEffect>()).Where(e => e != null && e.EndWeek > Week));
		_lastPrices.Clear();
		foreach ((string key, int price) in snapshot.LastPrices ?? new Dictionary<string, int>())
		{
			_lastPrices[key] = price;
		}
		_news.Clear();
		_news.AddRange(snapshot.News ?? new List<string>());
	}

	// ---- data ----

	private static List<TraderDef> LoadTraders()
	{
		List<TraderDef> list = Read<TraderFile>(TradersPath)?.Traders ?? new List<TraderDef>();
		HashSet<string> ids = new HashSet<string>();
		foreach (TraderDef trader in list.ToList())
		{
			if (trader == null || string.IsNullOrWhiteSpace(trader.Id) || !ids.Add(trader.Id))
			{
				GamePlatform.Log.Warn($"Markt: Händler ohne oder mit doppelter Id \"{trader?.Id}\" – übersprungen.");
				list.Remove(trader);
				continue;
			}
			if (!EventLibrary.TryFaction(trader.Faction, out Faction faction))
			{
				GamePlatform.Log.Warn($"Markt: Händler \"{trader.Id}\" hat unbekannte Fraktion \"{trader.Faction}\" – übersprungen.");
				list.Remove(trader);
				continue;
			}
			trader.FactionValue = faction;
			trader.Goods ??= new Dictionary<string, double>();
			foreach ((string id, double factor) in trader.Goods.ToList())
			{
				if (!BarStock.IsStocked(BarLibrary.Ingredient(id)) || factor <= 0)
				{
					GamePlatform.Log.Warn($"Markt: Händler \"{trader.Id}\": Ware \"{id}\" unbekannt, nicht käuflich oder Preis ≤ 0 – entfernt.");
					trader.Goods.Remove(id);
				}
			}
			trader.Capacity = Math.Max(1, trader.Capacity);
			trader.Restock = Math.Max(0, trader.Restock);
			trader.Presence = Math.Clamp(trader.Presence, 0.0, 1.0);
			trader.Rival ??= new Dictionary<string, int>();
			trader.Greetings ??= new Dictionary<string, string>();
			if (string.IsNullOrWhiteSpace(trader.Emblem))
			{
				trader.Emblem = trader.Name.Length >= 2 ? trader.Name.Substring(0, 2) : trader.Name;
			}
		}
		return list;
	}

	private static List<MarketEventDef> LoadEvents()
	{
		List<MarketEventDef> list = Read<MarketEventFile>(EventsPath)?.Events ?? new List<MarketEventDef>();
		HashSet<string> ids = new HashSet<string>();
		foreach (MarketEventDef news in list.ToList())
		{
			string problem = news == null || string.IsNullOrWhiteSpace(news.Id) || !ids.Add(news.Id) ? "keine oder doppelte Id"
				: (news.Effects ?? new List<MarketEffectDef>()).Select(Validate).FirstOrDefault(p => p != null);
			if (problem != null || news.Effects == null || news.Effects.Count == 0)
			{
				GamePlatform.Log.Warn($"Markt: Meldung \"{news?.Id}\": {problem ?? "keine Wirkungen"} – übersprungen.");
				list.Remove(news);
			}
		}
		return list;
	}

	private static T Read<T>(string path) where T : class
	{
		string text = GamePlatform.Files.ReadText(path);
		if (text == null)
		{
			GamePlatform.Log.Warn("Markt: Datei fehlt: " + path);
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<T>(text, Options);
		}
		catch (JsonException ex)
		{
			GamePlatform.Log.Warn($"Markt: JSON-Fehler in {path}: {ex.Message}");
			return null;
		}
	}
}
