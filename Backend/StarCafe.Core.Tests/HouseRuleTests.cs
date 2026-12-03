using System;
using System.Linq;
using Xunit;

public class HouseRuleTests
{
	public HouseRuleTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	private static void SetWeek(int week)
	{
		GameSession.Clock.Restore(GameClock.FirstDay + (week - 1) * GameClock.DaysPerWeek, false);
	}

	private static GuestModel Guest(bool onDuty, string orderRecipe = null, string faction = "Sternenwacht")
	{
		GuestOrder order = new GuestOrder
		{
			Template = orderRecipe != null
				? new OrderTemplate { Kind = "rezept", Recipe = orderRecipe, Text = "x" }
				: new OrderTemplate { Kind = "ueberraschung", Text = "x" },
		};
		GuestModel guest = new GuestModel { DisplayName = "Testwache", Species = BarLibrary.Species[0], Faction = faction, Order = order, OnDuty = onDuty };
		order.OnDuty = onDuty;
		order.GuestId = guest.Id;
		return guest;
	}

	private static ItemStack Drink(bool alcohol, string recipe = "", string ingredients = "synthmilch")
	{
		return new ItemStack
		{
			ItemId = "getraenk",
			Data = { ["name"] = "Test", ["recipe"] = recipe, ["alkohol"] = alcohol ? "1" : "0", ["zutaten"] = ingredients, ["waerme"] = "3", ["suesse"] = "3", ["staerke"] = "2" },
		};
	}

	private static string AlcoholicRecipe() => BarLibrary.Recipes.First(r => r.Ingredients.Any(i => BarLibrary.Ingredient(i).Alcohol)).Id;

	private static GuestSimulation NewSimulation()
	{
		GuestSimulation simulation = new GuestSimulation { SeatCount = 2, FirstGuestDelay = 1e9, SpawnDelayMin = 1e9, SpawnDelayMax = 1e9 };
		simulation.StartShift();
		return simulation;
	}

	/// <summary>A seated guest with an accepted order and the wanted duty flag (guests are random, so spawn until one fits).</summary>
	private static GuestModel SpawnDutyGuest(GuestSimulation simulation, bool onDuty)
	{
		for (int i = 0; i < 400; i++)
		{
			GuestModel guest = simulation.Spawn();
			Assert.NotNull(guest);
			if (guest.OnDuty == onDuty)
			{
				simulation.Seated(guest);
				simulation.AcceptOrder(guest);
				return guest;
			}
			simulation.Leave(guest);
		}
		throw new InvalidOperationException("no guest with the wanted duty flag");
	}

	[Fact]
	public void WeekOne_HasNoRules_AndTheListGrows()
	{
		Assert.Empty(HouseRules.Active(1));
		Assert.Single(HouseRules.Active(2));
		Assert.Equal(3, HouseRules.Active(4).Count);
		Assert.Null(HouseRules.Violation(1, Guest(onDuty: true), Drink(alcohol: true)));
	}

	[Fact]
	public void OnDutyGuests_GetNoAlcohol_FromWeekTwo()
	{
		Assert.Equal(HouseRules.DutyAlcohol, HouseRules.Violation(2, Guest(onDuty: true), Drink(alcohol: true))?.Id);
		Assert.Null(HouseRules.Violation(2, Guest(onDuty: true), Drink(alcohol: false)));
		Assert.Null(HouseRules.Violation(2, Guest(onDuty: false), Drink(alcohol: true)));
	}

	[Fact]
	public void Slime_IsOnlyForGuestsWhoOrderedTheRecipeWithSlime()
	{
		RecipeDef slimeRecipe = BarLibrary.Recipes.FirstOrDefault(r => r.Ingredients.Contains("alienschleim"));
		Assert.NotNull(slimeRecipe);
		ItemStack slimeDrink = Drink(alcohol: false, recipe: slimeRecipe.Id, ingredients: "alienschleim,synthmilch");

		Assert.Equal(HouseRules.Slime, HouseRules.Violation(3, Guest(onDuty: false), slimeDrink)?.Id);
		Assert.Null(HouseRules.Violation(3, Guest(onDuty: false, orderRecipe: slimeRecipe.Id), slimeDrink));
	}

	[Fact]
	public void OnDutyGuests_NeedANamedRecipe_FromWeekFour()
	{
		Assert.Null(HouseRules.Violation(3, Guest(onDuty: true), Drink(false)));
		Assert.Equal(HouseRules.DutyKnownOnly, HouseRules.Violation(4, Guest(onDuty: true), Drink(false))?.Id);
		Assert.Null(HouseRules.Violation(4, Guest(onDuty: true), Drink(false, recipe: BarLibrary.Recipes.First().Id)));
	}

	[Fact]
	public void MustRefuse_OnlyForAnAlcoholicNamedRecipeOfAnOnDutyGuest()
	{
		string alcoholic = AlcoholicRecipe();
		Assert.True(HouseRules.MustRefuse(2, Guest(onDuty: true, orderRecipe: alcoholic)));
		Assert.False(HouseRules.MustRefuse(1, Guest(onDuty: true, orderRecipe: alcoholic))); // no rule yet
		Assert.False(HouseRules.MustRefuse(2, Guest(onDuty: false, orderRecipe: alcoholic)));
		Assert.False(HouseRules.MustRefuse(2, Guest(onDuty: true))); // "surprise me" can be served without alcohol
	}

	[Fact]
	public void DutyChance_IsOnlyForGuardsAndOfficials()
	{
		Assert.True(HouseRules.DutyChance("Sternenwacht") > 0);
		Assert.True(HouseRules.DutyChance("Imperium") > 0);
		Assert.Equal(0, HouseRules.DutyChance("Soeldner"));
		Assert.Equal(0, HouseRules.DutyChance(""));
	}

	[Fact]
	public void ServingAForbiddenDrink_GivesAWarning_NoTip_AndAFineOnTheThirdWarning()
	{
		SetWeek(2);
		GuestSimulation simulation = NewSimulation();
		for (int round = 1; round <= 3; round++)
		{
			GuestModel guest = SpawnDutyGuest(simulation, onDuty: true);
			Assert.True(PlayerState.Inventory.TryAdd(Drink(alcohol: true, recipe: BarLibrary.Recipes.First().Id)));
			int credits = PlayerState.Credits;

			ServeResult result = simulation.Serve(guest);

			Assert.True(result.Served);
			Assert.Equal(HouseRules.DutyAlcohol, result.Rule?.Id);
			Assert.Equal(0, result.Rating.Tip);
			Assert.Equal(0, result.Rating.Paid); // a forbidden drink is not paid for
			Assert.Equal(round, result.Warnings);
			Assert.Equal(round == 3 ? BarShiftStats.FineAmount : 0, result.Fine);
			Assert.Equal(credits - result.Fine, PlayerState.Credits);
			simulation.Leave(guest);
		}
		Assert.Equal(3, simulation.Stats.RuleBreaks);
		Assert.Equal(BarShiftStats.FineAmount, simulation.Stats.Fines);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "regelverstoss" && d.Tags.Contains("im_dienst"));
	}

	[Fact]
	public void RefusingForNoReason_InsultsTheGuest()
	{
		SetWeek(2);
		GuestSimulation simulation = NewSimulation();
		int before = ReputationService.State.Gastrecht;
		GuestModel plain = SpawnDutyGuest(simulation, onDuty: false);

		RefuseResult wrong = simulation.Refuse(plain);

		Assert.False(wrong.Justified);
		Assert.Equal(1, simulation.Stats.RefusedWrong);
		Assert.Equal(GuestState.Leaving, plain.State);
		Assert.True(ReputationService.State.Gastrecht < before);
	}

	[Fact]
	public void RefusingARuleBreakingOrder_IsRespected()
	{
		SetWeek(2);
		GuestSimulation simulation = NewSimulation();
		GuestModel target = null;
		for (int i = 0; i < 3000 && target == null; i++)
		{
			GuestModel candidate = simulation.Spawn();
			Assert.NotNull(candidate);
			simulation.Seated(candidate);
			simulation.AcceptOrder(candidate);
			if (HouseRules.MustRefuse(2, candidate))
			{
				target = candidate;
			}
			else
			{
				simulation.Leave(candidate);
			}
		}
		Assert.NotNull(target);
		Assert.True(EventLibrary.TryFaction(target.Faction, out Faction faction));
		int before = ReputationService.State.Get(faction);

		RefuseResult right = simulation.Refuse(target);

		Assert.True(right.Justified);
		Assert.Equal(1, simulation.Stats.RefusedRight);
		Assert.True(ReputationService.State.Get(faction) > before); // Gastrecht is already at its maximum at the start
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "verweigert" && d.Tags.Contains("verweigert:zu_recht"));
	}

	[Fact]
	public void Patience_ShrinksWithTheWeeks_ButNotBelowSixtyPercent()
	{
		Assert.Equal(1.0, GuestSimulation.PatienceFactor(1));
		Assert.True(GuestSimulation.PatienceFactor(5) < GuestSimulation.PatienceFactor(2));
		Assert.Equal(0.6, GuestSimulation.PatienceFactor(40), 3);
	}
}
