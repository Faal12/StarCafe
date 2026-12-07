using System;
using System.Linq;
using Xunit;

public class EconomyTests
{
	public EconomyTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	/// <summary>The guild's trading house sells everything, with express.</summary>
	private const string Kontor = "silberkiel_kontor";

	private static IngredientDef Bottle() => BarStock.StockedIngredients.First();

	private static void SetCredits(int credits) => PlayerState.AddCredits(credits - PlayerState.Credits, "Test");

	private static int Booked(LedgerCategory category) => PlayerState.Ledger.Where(l => l.Category == category).Sum(l => l.Amount);

	private static ItemStack Mixed(RecipeDef recipe, GuestOrder order)
	{
		DrinkMixer mixer = new DrinkMixer { Method = recipe.Method };
		foreach (string ingredient in recipe.Ingredients)
		{
			mixer.Add(ingredient);
		}
		return mixer.MakeDrink(order);
	}

	[Fact]
	public void UpgradeData_Loads_WithKnownEffects()
	{
		Assert.True(TavernUpgrades.All.Count >= 5);
		Assert.All(TavernUpgrades.All, u => Assert.Contains(u.Effect, UpgradeDef.Effects));
		foreach (string effect in UpgradeDef.Effects)
		{
			Assert.Contains(TavernUpgrades.All, u => u.Effect == effect);
		}
	}

	[Fact]
	public void AGuestPays_ThePrice_PlusATipForQuality()
	{
		RecipeDef recipe = BarLibrary.Recipes.First(r => r.Price >= 10);
		GuestOrder order = new GuestOrder { Template = new OrderTemplate { Kind = "rezept", Recipe = recipe.Id, Text = "x" } };

		DrinkRating rating = DrinkMixer.Rate(order, Mixed(recipe, order));

		Assert.Equal("perfekt", rating.Band);
		Assert.Equal(recipe.Price, rating.Paid);
		Assert.Equal((int)Math.Round(recipe.Price * 0.3, MidpointRounding.AwayFromZero) + 1, rating.Tip);

		Assert.Equal(recipe.Price, Economy.PriceFor(recipe, 40));
		Assert.Equal((recipe.Price + 1) / 2, Economy.PriceFor(recipe, 39)); // bad drink: half price
		Assert.Equal(Economy.OwnCreationPrice, Economy.PriceFor(null, 80));
		Assert.Equal((int)Math.Round(recipe.Price * 0.15, MidpointRounding.AwayFromZero), Economy.TipFor(recipe, "gut"));
		Assert.Equal(0, Economy.TipFor(recipe, "mittel"));
	}

	[Fact]
	public void Serving_BooksTheSale_AndTheTip_InTheirOwnCategories()
	{
		GuestSimulation simulation = new GuestSimulation { SeatCount = 1, FirstGuestDelay = 1e9, SpawnDelayMin = 1e9, SpawnDelayMax = 1e9 };
		simulation.StartShift();
		GuestModel guest = simulation.Spawn();
		simulation.Seated(guest);
		simulation.AcceptOrder(guest);
		RecipeDef recipe = guest.Order.TargetRecipe ?? BarLibrary.Recipes.First(r => r.Ingredients.All(i => !BarLibrary.Ingredient(i).Alcohol));
		Assert.True(PlayerState.Inventory.TryAdd(Mixed(recipe, guest.Order)));
		int credits = PlayerState.Credits;

		ServeResult result = simulation.Serve(guest);

		Assert.True(result.Served);
		Assert.True(result.Rating.Paid > 0);
		Assert.Equal(credits + result.Rating.Paid + result.Rating.Tip + result.SteadyBonus, PlayerState.Credits);
		Assert.Equal(result.Rating.Paid, Booked(LedgerCategory.Verkauf));
		Assert.Equal(result.Rating.Tip + result.SteadyBonus, Booked(LedgerCategory.Trinkgeld));
		Assert.Equal(result.Rating.Paid, simulation.Stats.Sales);
	}

	[Fact]
	public void Mixing_UsesPortions_AndAnEmptyBottleStopsTheMix()
	{
		IngredientDef bottle = Bottle();
		Assert.Equal(BarStock.StartBottles * BarStock.PortionsPerBottle, BarStock.Portions(bottle.Id));
		Assert.Equal(int.MaxValue, BarService.Available(BarLibrary.Ingredient("eiswasser"), null)); // free: never runs out

		while (BarStock.Take(bottle.Id))
		{
		}
		DrinkMixer mixer = new DrinkMixer();
		Assert.Equal(0, BarService.Available(bottle, mixer));
		Assert.False(BarService.TryAdd(mixer, bottle.Id, out string reason));
		Assert.Contains("leer", reason);

		SetCredits(500);
		Assert.True(Market.Order(Kontor, bottle.Id, 1, express: true).Ok);
		Assert.Equal(BarStock.PortionsPerBottle, BarService.Available(bottle, mixer));
		Assert.True(BarService.TryAdd(mixer, bottle.Id, out _));
		Assert.Equal(BarStock.PortionsPerBottle - 1, BarService.Available(bottle, mixer));

		mixer.Method = BarLibrary.Methods.First().Id;
		Assert.True(BarService.Finish(mixer, null).Ok);
		Assert.Equal(BarStock.PortionsPerBottle - 1, BarStock.Portions(bottle.Id));
	}

	[Fact]
	public void NormalOrders_ComeWithTheNightDelivery_ExpressRightAway()
	{
		IngredientDef bottle = Bottle();
		SetCredits(500);
		int portions = BarStock.Portions(bottle.Id);

		int quoted = Market.Quote(Kontor, bottle.Id).Price;
		StockOrderResult normal = Market.Order(Kontor, bottle.Id, 1, express: false);
		Assert.True(normal.Ok);
		Assert.Equal(quoted, normal.Cost);
		Assert.Equal(portions, BarStock.Portions(bottle.Id));
		Assert.Equal(1, BarStock.PendingBottles(bottle.Id));

		PriceQuote expressQuote = Market.Quote(Kontor, bottle.Id, express: true);
		Assert.Contains(expressQuote.Factors, f => f.Label == "Express" && Math.Abs(f.Multiplier - 1.5) < 1e-9);
		StockOrderResult express = Market.Order(Kontor, bottle.Id, 1, express: true);
		Assert.True(express.Ok);
		Assert.Equal(expressQuote.Price, express.Cost);
		Assert.Equal(portions + BarStock.PortionsPerBottle, BarStock.Portions(bottle.Id));
		Assert.Equal(-(normal.Cost + express.Cost), Booked(LedgerCategory.Einkauf));

		WeekReport report = Economy.CloseWeek();
		Assert.Equal(portions + 2 * BarStock.PortionsPerBottle, BarStock.Portions(bottle.Id));
		Assert.Equal(0, BarStock.PendingBottles(bottle.Id));
		Assert.Contains(report.Deliveries, d => d.Contains(bottle.Name));
		Assert.Equal(-(normal.Cost + express.Cost), report.Total(LedgerCategory.Einkauf));
	}

	[Fact]
	public void Orders_NeedMoney_AndShelfSpace()
	{
		IngredientDef bottle = Bottle();
		SetCredits(0);
		StockOrderResult broke = Market.Order(Kontor, bottle.Id, 1, express: false);
		Assert.False(broke.Ok);
		Assert.Equal(0, PlayerState.Credits);
		Assert.Equal(0, BarStock.PendingBottles(bottle.Id));

		SetCredits(10000);
		int free = BarStock.FreeShelf(bottle.Id);
		Assert.Equal(BarStock.MaxBottles - BarStock.StartBottles, free);
		Assert.False(Market.Order(Kontor, bottle.Id, free + 1, express: false).Ok);
		Assert.True(Market.Order(Kontor, bottle.Id, free, express: false).Ok);
		Assert.Equal(0, BarStock.FreeShelf(bottle.Id));
		Assert.False(Market.Order(Kontor, "eiswasser", 1, express: false).Ok); // free things are not sold
	}

	[Fact]
	public void TheWeek_CostsTheDockingFee_AndEnergy()
	{
		Assert.Equal(PlayerState.StartCredits, PlayerState.Credits);
		WeekReport report = Economy.CloseWeek();

		Assert.Equal(-(Economy.DockingFee + Economy.EnergyCost), report.Total(LedgerCategory.Fixkosten));
		Assert.Equal(PlayerState.StartCredits - Economy.DockingFee - Economy.EnergyCost, report.Balance);
		Assert.Equal(0, report.DebtWeeks);
		Assert.Empty(PlayerState.Ledger); // the cash book starts anew
		Assert.Contains(report.Groups(), g => g.Category == LedgerCategory.Fixkosten);
	}

	[Fact]
	public void Debts_CostInterest_AndFromTheThirdWeekGastrecht()
	{
		SetCredits(-60);
		int gastrecht = ReputationService.State.Gastrecht;
		Assert.False(PlayerState.TrySpend(1, "Test")); // nothing on credit

		WeekReport first = Economy.CloseWeek();
		// -60 - 40 fixed = -100, then 10 % interest.
		Assert.Equal(-10, first.Total(LedgerCategory.Strafen));
		Assert.Equal(-110, PlayerState.Credits);
		Assert.Equal(1, Economy.DebtWeeks);
		Assert.Equal(gastrecht, ReputationService.State.Gastrecht);

		Economy.CloseWeek();
		Assert.Equal(2, Economy.DebtWeeks);
		Assert.Equal(gastrecht, ReputationService.State.Gastrecht);

		Economy.CloseWeek();
		Assert.Equal(3, Economy.DebtWeeks);
		Assert.Equal(gastrecht - Economy.DebtGastrechtLoss, ReputationService.State.Gastrecht);

		SetCredits(1000);
		Economy.CloseWeek();
		Assert.Equal(0, Economy.DebtWeeks);
	}

	[Fact]
	public void Upgrades_CostMoney_AndChangeTheRules()
	{
		Assert.False(TavernUpgrades.TryBuy("barhocker", out string message)); // 50 credits are not enough
		Assert.Contains("Credits", message);

		SetCredits(5000);
		GuestSimulation simulation = new GuestSimulation();
		int limit = simulation.GuestLimit;
		IngredientDef bottle = Bottle();
		int bottlePrice = Market.Quote(Kontor, bottle.Id).Price;

		Assert.Equal(1.0, GuestSimulation.RushFactor);
		Assert.Equal(1.0, GuestSimulation.PatienceBonus);
		Assert.Equal(10, Economy.WithTipBonus(10));

		foreach (UpgradeDef upgrade in TavernUpgrades.All)
		{
			Assert.True(TavernUpgrades.TryBuy(upgrade.Id, out message), message);
		}

		Assert.Equal(limit + 1, simulation.GuestLimit);
		Assert.True(GuestSimulation.RushFactor < 1.0);
		Assert.True(GuestSimulation.PatienceBonus > 1.0);
		Assert.True(Economy.WithTipBonus(10) > 10);
		Assert.True(Market.Quote(Kontor, bottle.Id).Price < bottlePrice); // cold store
		Assert.Equal(Economy.DockingFee + Economy.EnergyCost + TavernUpgrades.All.Sum(u => u.Upkeep), Economy.WeeklyCosts);
		Assert.Equal(-TavernUpgrades.All.Sum(u => u.Price), Booked(LedgerCategory.Ausbau));

		Assert.False(TavernUpgrades.TryBuy("barhocker", out message));
		Assert.Contains("Schon", message);
	}

	[Fact]
	public void Economy_SurvivesSavingAndLoading()
	{
		IngredientDef bottle = Bottle();
		SetCredits(1000);
		Assert.True(Market.Order(Kontor, bottle.Id, 2, express: false).Ok);
		Assert.True(TavernUpgrades.TryBuy("deko", out _));
		BarStock.Take(bottle.Id);
		SetCredits(-25); // debts are kept too
		int portions = BarStock.Portions(bottle.Id);
		Assert.True(StarCafeGame.Current.Save());

		GameSession.NewGame();
		Assert.False(TavernUpgrades.Owns("deko"));

		Assert.True(StarCafeGame.Current.Load(out string problem), problem);
		Assert.Equal(portions, BarStock.Portions(bottle.Id));
		Assert.Equal(2, BarStock.PendingBottles(bottle.Id));
		Assert.True(TavernUpgrades.Owns("deko"));
		Assert.Equal(-25, PlayerState.Credits);
	}

	[Fact]
	public void OlderSaves_WithoutEconomy_StartWithTheStartBottles()
	{
		Assert.True(SaveSerializer.TryRead("{\"Version\":1,\"Day\":8}", out SaveData data, out string problem), problem);
		Assert.Null(data.Economy);
		BarStock.Take(Bottle().Id);

		Economy.Import(data.Economy);

		Assert.Equal(BarStock.StartBottles * BarStock.PortionsPerBottle, BarStock.Portions(Bottle().Id));
		Assert.Empty(TavernUpgrades.Owned);
	}
}
