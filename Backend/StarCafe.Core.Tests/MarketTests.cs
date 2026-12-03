using System;
using System.Linq;
using Xunit;

public class MarketTests
{
	private const string Kontor = "silberkiel_kontor";

	private const string GreyMarket = "graue_markt";

	private const string Fleet = "imperiale_intendantur";

	private const string Rebels = "rebellen_nachschub";

	private const string Canteen = "soeldner_kantine";

	public MarketTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
		SetCredits(10000);
	}

	private static void SetCredits(int credits) => PlayerState.AddCredits(credits - PlayerState.Credits, "Test");

	private static void SetStanding(Faction faction, int value) =>
		ReputationService.State.Change(faction, value - ReputationService.State.Get(faction), "Test", applyRivalry: false);

	private static int Price(string trader, string good) => Market.Quote(trader, good).Price;

	/// <summary>Empties a good on the shelf so orders always fit.</summary>
	private static void EmptyShelf(string good)
	{
		while (BarStock.Take(good))
		{
		}
	}

	[Fact]
	public void TradersAndNews_Load_AndEveryGoodHasSeveralSources()
	{
		Assert.True(Market.Traders.Count >= 6);
		Assert.True(Market.Traders.Select(t => t.FactionValue).Distinct().Count() >= 6);
		Assert.All(Market.Traders, t => Assert.NotEmpty(t.Goods));
		foreach (IngredientDef good in BarStock.StockedIngredients)
		{
			Assert.True(Market.TradersFor(good.Id).Count() >= 2, good.Id + " has fewer than two traders");
		}
		Assert.True(Market.MarketEvents.Count >= 10);
		Assert.Empty(EventLibrary.Problems); // the "market" of the event outcomes is valid
		Assert.Contains(EventLibrary.Events.SelectMany(e => e.Outcomes), o => o.Market.Count > 0);
	}

	[Fact]
	public void APrice_IsTheListPrice_TimesEveryFactor()
	{
		foreach (TraderDef trader in Market.Traders)
		{
			foreach (string good in trader.Goods.Keys)
			{
				PriceQuote quote = Market.Quote(trader.Id, good);
				double price = quote.ListPrice * quote.Factors.Aggregate(1.0, (p, f) => p * f.Multiplier);
				Assert.Equal(Math.Max(1, (int)Math.Round(price, MidpointRounding.AwayFromZero)), quote.Price);
			}
		}
		// Same good, different traders, different prices: the grey market undercuts the guild.
		Assert.True(Price(GreyMarket, "thessk_kaktusbrand") < Price(Kontor, "thessk_kaktusbrand"));
		Assert.NotNull(Market.Best("thessk_kaktusbrand"));
	}

	[Fact]
	public void Standing_WithTheFaction_MovesThePrice_AndCanCloseTheShop()
	{
		int neutral = Price(Kontor, "kaldor_stout");
		SetStanding(Faction.Silberkiel, 80);
		int friend = Price(Kontor, "kaldor_stout");
		SetStanding(Faction.Silberkiel, -50);
		int foe = Price(Kontor, "kaldor_stout");
		Assert.True(friend < neutral && neutral < foe, $"{friend} < {neutral} < {foe}");

		SetStanding(Faction.Silberkiel, -70); // below the guild's minimum
		Assert.False(Market.Status(Kontor).Open);
		Assert.False(Market.Order(Kontor, "kaldor_stout", 1, false).Ok);

		// The rebels only sell to friends of the cause.
		Assert.False(Market.Status(Rebels).Open);
		SetStanding(Faction.Rebellen, 25);
		Assert.True(Market.Status(Rebels).Open || !Market.Status(Rebels).Present);
	}

	[Fact]
	public void Buying_MakesYouACustomer_AndAFriendOfTheFaction()
	{
		EmptyShelf("kaldor_stout");
		int standing = ReputationService.State.Get(Faction.Soeldner);
		int before = Price(Canteen, "kaldor_stout");

		int spent = 0;
		for (int i = 0; i < 6; i++)
		{
			StockOrderResult result = Market.Order(Canteen, "kaldor_stout", 1, false);
			Assert.True(result.Ok, result.Message);
			spent += result.Cost;
		}

		TraderStatus status = Market.Status(Canteen);
		Assert.True(status.Loyalty >= spent / Market.CreditsPerLoyalty - 1);
		Assert.True(status.LoyaltyFactor < 1.0);
		Assert.Equal(standing + Math.Min(Market.MaxStandingPerWeek, spent / Market.CreditsPerStanding), ReputationService.State.Get(Faction.Soeldner));
		// Buying the hold empty makes the trader dearer (scarcity), loyalty makes him cheaper: the hold wins.
		Assert.True(Price(Canteen, "kaldor_stout") > before);
	}

	[Fact]
	public void TheRival_DislikesTrade_AndContrabandRaisesTheWantedLevel()
	{
		EmptyShelf("ysmera_perlwein");
		EmptyShelf("thessk_kaktusbrand");
		int rebels = ReputationService.State.Get(Faction.Rebellen);
		Assert.True(Market.Order(Fleet, "ysmera_perlwein", 1, false).Ok);
		Assert.True(Market.Order(Fleet, "ysmera_perlwein", 1, false).Ok);
		Assert.Equal(rebels - 1, ReputationService.State.Get(Faction.Rebellen)); // once per week, not per order

		int wanted = MemoryService.Wanted;
		Assert.True(Market.Order(GreyMarket, "thessk_kaktusbrand", 1, false).Ok);
		Assert.Equal(wanted + Market.Trader(GreyMarket).Wanted, MemoryService.Wanted);

		double low = Market.SeizeChance;
		MemoryService.ChangeWanted(60, "Test");
		Assert.True(Market.SeizeChance > low);
	}

	[Fact]
	public void AnEmptyHold_IsSoldOut_UntilTheTraderRestocks()
	{
		EmptyShelf("kaldor_stout");
		PriceQuote quote = Market.Quote(Kontor, "kaldor_stout");
		Assert.Equal(Market.Trader(Kontor).Capacity, quote.Stock);
		Assert.True(Market.Order(Kontor, "kaldor_stout", quote.Stock, false).Ok);

		PriceQuote empty = Market.Quote(Kontor, "kaldor_stout");
		Assert.Equal(0, empty.Stock);
		Assert.False(empty.CanBuy);
		Assert.Contains("Ausverkauft", empty.Blocker);
		Assert.False(Market.Order(Kontor, "kaldor_stout", 1, false).Ok);

		Economy.CloseWeek(); // the night delivery fills the shelf, the trader restocks a little
		Assert.Equal(BarStock.MaxBottles * BarStock.PortionsPerBottle, BarStock.Portions("kaldor_stout"));
		Assert.InRange(Market.Quote(Kontor, "kaldor_stout").Stock, 1, Market.Trader(Kontor).Capacity - 1);
	}

	[Fact]
	public void ScarceSupply_RaisesThePrice_UntilTheNewsAreOver()
	{
		int before = Price(Kontor, "ysmera_perlwein");
		double index = Market.Index("ysmera_perlwein");
		Market.ApplyEventEffects(new[] { new MarketEffectDef { Good = "ysmera_perlwein", Supply = -0.6, Weeks = 1 } }, "Test-Missernte");

		Assert.True(Market.Index("ysmera_perlwein") > index);
		Assert.True(Price(Kontor, "ysmera_perlwein") > before);
		Assert.Contains(Market.Good("ysmera_perlwein").Causes, c => c.Title == "Test-Missernte");

		Market.AdvanceWeek();
		Assert.DoesNotContain(Market.Effects, e => e.Title == "Test-Missernte");
	}

	[Fact]
	public void BuyingALot_RaisesTheDemand_ForNextWeek()
	{
		EmptyShelf("grautee");
		double demand = Market.Good("grautee").Demand;
		int bought = 0;
		foreach (TraderDef trader in Market.TradersFor("grautee"))
		{
			PriceQuote quote = Market.Quote(trader.Id, "grautee");
			int bottles = Math.Min(quote.Stock, BarStock.FreeShelf("grautee"));
			if (quote.CanBuy && bottles > 0)
			{
				Assert.True(Market.Order(trader.Id, "grautee", bottles, false).Ok);
				bought += bottles;
			}
		}
		Assert.Equal(BarStock.MaxBottles, bought);

		Market.AdvanceWeek();

		// Drift back to normal plus at most ±0.07 noise – and the bottles on top.
		double lowest = demand + (1.0 - demand) * 0.4 - 0.07 + bought * Market.DemandPerBottle;
		Assert.True(Market.Good("grautee").Demand >= lowest - 1e-9, $"{Market.Good("grautee").Demand} >= {lowest}");
	}

	[Fact]
	public void ADecision_InAnEvent_ChangesTheMarket()
	{
		GameEventDef tax = EventLibrary.Events.First(e => e.Id == "neue_abgabe");
		EventResolution resolution = EventService.Resolve(tax, tax.FindOutcome("verweigert"));

		Assert.Contains("Markt:", resolution.WorldLine);
		TraderStatus fleet = Market.Status(Fleet);
		Assert.False(fleet.Open);
		Assert.Contains("Embargo", fleet.Blocker);
		Assert.False(Market.Order(Fleet, "synthmilch", 1, false).Ok);

		GameEventDef room = EventLibrary.Events.First(e => e.Id == "hinterzimmer");
		int grey = Price(GreyMarket, "kupferbitter");
		EventService.Resolve(room, room.FindOutcome("vermietet"));
		Assert.True(Price(GreyMarket, "kupferbitter") < grey);
	}

	[Fact]
	public void MarketNews_ComeAndGo_WithTheWeeks()
	{
		bool sawNews = false;
		for (int week = 0; week < 30; week++)
		{
			Economy.CloseWeek();
			sawNews |= Market.Effects.Any(e => !e.FromEvent);
			Assert.All(Market.Traders.SelectMany(t => t.Goods.Keys.Select(g => Market.Quote(t.Id, g))), q => Assert.InRange(q.Stock, 0, q.Trader.Capacity));
		}
		Assert.True(sawNews);
		Assert.All(BarStock.StockedIngredients, g => Assert.InRange(Market.Index(g.Id), Market.MinIndex, Market.MaxIndex));
		Assert.All(BarStock.StockedIngredients, g => Assert.Equal(Market.HistoryWeeks, Market.Good(g.Id).History.Count));
	}

	[Fact]
	public void TheMarket_SurvivesSavingAndLoading()
	{
		EmptyShelf("sternanis");
		Assert.True(Market.Order(Kontor, "sternanis", 3, false).Ok);
		Market.ApplyEventEffects(new[] { new MarketEffectDef { Trader = GreyMarket, Price = 0.3, Weeks = 3 } }, "Test-Zuschlag");
		int loyalty = Market.Status(Kontor).Loyalty;
		int stock = Market.Quote(Kontor, "sternanis").Stock;
		int grey = Price(GreyMarket, "kupferbitter");
		Assert.True(StarCafeGame.Current.Save());

		GameSession.NewGame();
		Assert.Equal(0, Market.Status(Kontor).Loyalty);

		Assert.True(StarCafeGame.Current.Load(out string problem), problem);
		Assert.Equal(loyalty, Market.Status(Kontor).Loyalty);
		Assert.Equal(stock, Market.Quote(Kontor, "sternanis").Stock);
		Assert.Equal(grey, Price(GreyMarket, "kupferbitter"));
		Assert.Equal(3, BarStock.PendingBottles("sternanis"));
		Assert.Contains(BarStock.Shipments, s => s.Trader == Kontor);
	}

	[Fact]
	public void OlderSaves_KeepTheirOrders_AndGetAFreshMarket()
	{
		Assert.True(SaveSerializer.TryRead("{\"Version\":1,\"Day\":8,\"Economy\":{\"Stock\":{\"grautee\":3},\"Pending\":{\"grautee\":2}}}", out SaveData data, out string problem), problem);
		Assert.Null(data.Economy.Market);

		Economy.Import(data.Economy);

		Assert.Equal(2, BarStock.PendingBottles("grautee"));
		Assert.Equal(3, BarStock.Portions("grautee"));
		Assert.All(Market.Traders, t => Assert.Equal(0, Market.Status(t.Id).Loyalty));
		Assert.Contains(Market.Deliver(), line => line.Contains("Grautee"));
		Assert.Equal(3 + 2 * BarStock.PortionsPerBottle, BarStock.Portions("grautee"));
	}
}
