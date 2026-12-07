using System;
using System.Linq;
using Xunit;

public class FameTests
{
	public FameTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	private static void SetStanding(Faction faction, int value) =>
		ReputationService.State.Change(faction, value - ReputationService.State.Get(faction), "Test", applyRivalry: false);

	private static GuestSimulation NewEvening(int seats, int fame)
	{
		Fame.Set(fame);
		GuestSimulation simulation = new GuestSimulation { SeatCount = seats, FirstGuestDelay = 2 };
		simulation.StartShift();
		return simulation;
	}

	/// <summary>Runs the evening in one-second steps; guests sit down at once and leave when <paramref name="stay"/> says so.</summary>
	private static void Run(GuestSimulation simulation, double seconds, Func<GuestModel, bool> stay = null)
	{
		for (double t = 0; t < seconds; t += 1)
		{
			foreach (GuestModel guest in simulation.Guests.ToList())
			{
				simulation.Seated(guest);
				if (stay != null && !stay(guest))
				{
					simulation.Leave(guest);
				}
			}
			simulation.Update(1, powerOn: true);
		}
	}

	[Fact]
	public void Levels_StartLow_AndGrowWithFame()
	{
		Assert.Equal(Fame.StartValue, Fame.Value);
		Assert.Equal("Unbekannt", Fame.Level.Name);
		Assert.Equal(0, Fame.Levels[0].From);
		for (int i = 1; i < Fame.Levels.Count; i++)
		{
			Assert.True(Fame.Levels[i].From > Fame.Levels[i - 1].From);
			Assert.True(Fame.Levels[i].Guests > Fame.Levels[i - 1].Guests);
			Assert.True(Fame.Levels[i].AtOnce >= Fame.Levels[i - 1].AtOnce);
		}
		Assert.Equal("Geheimtipp", Fame.LevelFor(15).Name);
		Assert.Equal("Legende des Sektors", Fame.LevelFor(100).Name);
	}

	[Fact]
	public void ThePlan_HasAsManyGuestsAsTheLevel_InThreeWavesInOrder()
	{
		Fame.Set(40); // "Bekannt am Kreuzweg": 8 guests, 4 at once
		EveningPlan plan = Fame.PlanEvening(conjunction: false, seats: 10);

		Assert.Equal(8, plan.Total);
		Assert.Equal(8, plan.Arrivals.Count);
		Assert.Equal(4, plan.AtOnce);
		Assert.Equal(plan.Arrivals.OrderBy(a => a.At).Select(a => a.At), plan.Arrivals.Select(a => a.At));
		Assert.Equal(new[] { EveningWave.Frueh, EveningWave.Andrang, EveningWave.Spaet }, plan.Arrivals.Select(a => a.Wave).Distinct());
		// the rush is denser than the early guests
		double Gap(EveningWave wave)
		{
			var times = plan.Arrivals.Where(a => a.Wave == wave).Select(a => a.At).ToList();
			return times.Count < 2 ? double.NaN : (times[^1] - times[0]) / (times.Count - 1);
		}
		Assert.True(Gap(EveningWave.Andrang) < Fame.BaseGap);
	}

	[Fact]
	public void MoreGuests_InTheConjunction_FewerWhenTheTavernIsUnsafe_NeverMoreAtOnceThanSeats()
	{
		Fame.Set(40);
		int normal = Fame.PlanEvening(false, 10).Total;
		Assert.True(Fame.PlanEvening(true, 10).Total > normal);
		Assert.Equal(3, Fame.PlanEvening(false, seats: 3).AtOnce);

		ReputationService.State.ChangeGastrecht(30 - ReputationService.State.Gastrecht, "Test");
		EveningPlan unsafePlan = Fame.PlanEvening(false, 10);
		Assert.True(unsafePlan.Total < normal);
		Assert.Contains(unsafePlan.Reasons, r => r.Contains("unsicher"));
	}

	[Fact]
	public void Factions_ComeMoreOften_TheBetterTheStanding()
	{
		SetStanding(Faction.Imperium, -80);
		SetStanding(Faction.Rebellen, 80);
		Assert.True(Fame.FactionFactor("Imperium") < 0.5);
		Assert.True(Fame.FactionFactor("Rebellen") > 1.5);
		Assert.Equal(1.0, Fame.FactionFactor(""));

		int imperium = 0, rebels = 0;
		for (int i = 0; i < 4000; i++)
		{
			string faction = Fame.PickFaction();
			imperium += faction == "Imperium" ? 1 : 0;
			rebels += faction == "Rebellen" ? 1 : 0;
		}
		Assert.True(rebels > imperium * 4, $"Rebellen {rebels}, Imperium {imperium}");
	}

	[Fact]
	public void TheEvening_BringsExactlyThePlannedGuests_ThenIsOver()
	{
		GuestSimulation simulation = NewEvening(seats: 8, fame: 0); // "Unbekannt": 4 guests
		bool ended = false;
		simulation.EveningEnded += () => ended = true;
		int arrived = 0;
		simulation.GuestArrived += _ => arrived++;

		// everybody stays 3 seconds, so nobody has to wait at the door
		var since = new System.Collections.Generic.Dictionary<GuestModel, int>();
		Run(simulation, 600, g => (since[g] = since.TryGetValue(g, out int s) ? s + 1 : 1) < 3);

		Assert.Equal(simulation.Evening.Total, arrived);
		Assert.True(simulation.EveningOver);
		Assert.True(ended);
		Assert.Equal("Feierabend", simulation.Status.Phase);
		Assert.Equal(0, simulation.Status.StillToCome);
	}

	[Fact]
	public void NeverMoreGuestsAtOnceThanTheLevelAllows_TheOthersWaitAtTheDoor_AndTurnBack()
	{
		GuestSimulation simulation = NewEvening(seats: 10, fame: 40); // 4 at once, 8 guests
		int most = 0;
		simulation.GuestArrived += _ => most = Math.Max(most, simulation.Guests.Count);

		// nobody ever leaves: everyone sits over a drink all night
		Run(simulation, 600, g =>
		{
			g.State = GuestState.Drinking;
			g.DrinkingLeft = 1e9;
			return true;
		});

		Assert.Equal(simulation.GuestLimit, most);
		Assert.Equal(4, simulation.Guests.Count);
		Assert.Equal(simulation.Evening.Total - 4, simulation.Stats.TurnedAway);
		Assert.Contains(Fame.Notes, n => n.Key == "tuer" && n.Count == simulation.Stats.TurnedAway);
	}

	[Fact]
	public void TheEvening_StandsStill_InABlackout()
	{
		GuestSimulation simulation = NewEvening(seats: 8, fame: 40);
		simulation.Update(500, powerOn: false);
		Assert.Empty(simulation.Guests);
		Assert.Equal(0, simulation.Status.Arrived);

		simulation.Update(3, powerOn: true);
		Assert.Single(simulation.Guests);
	}

	[Fact]
	public void WordOfMouth_AddsUp_AndChangesTheFameAtTheWeekEnd_Limited()
	{
		Fame.Set(20);
		for (int i = 0; i < 3; i++)
		{
			Fame.Note("perfekt", "Perfekter Drink", Fame.PerfectDrink);
		}
		Fame.Note("verärgert", "Gast verärgert gegangen", Fame.AnnoyedGuest);
		Assert.Equal("3× Perfekter Drink +6", Fame.Notes.Single(n => n.Key == "perfekt").Line);
		Assert.Equal(4, Fame.Pending);

		FameReport report = Fame.CloseWeek();
		Assert.Equal(20, report.Before);
		Assert.Equal(24, report.After);
		Assert.Empty(Fame.Notes);

		for (int i = 0; i < 20; i++)
		{
			Fame.Note("perfekt", "Perfekter Drink", Fame.PerfectDrink);
		}
		Assert.Equal(24 + Fame.MaxGainPerWeek, Fame.CloseWeek().After);
	}

	[Fact]
	public void AWellKnownTavern_IsForgotten_WithoutNewTalk_AndLevelChangesAreReported()
	{
		Fame.Set(Fame.Levels[3].From); // just "Beliebt"
		FameReport report = Fame.CloseWeek();
		Assert.Equal(Fame.Levels[3].From - 1, report.After);
		Assert.True(report.LevelDown);

		Fame.Set(Fame.Levels[1].From - 1);
		Fame.Note("perfekt", "Perfekter Drink", Fame.PerfectDrink);
		Assert.True(Fame.CloseWeek().LevelUp);

		// a terrible week never costs more than the limit, forgetting included
		Fame.Set(70);
		for (int i = 0; i < 10; i++)
		{
			Fame.Note("verärgert", "Gast verärgert gegangen", Fame.AnnoyedGuest);
		}
		report = Fame.CloseWeek();
		Assert.Equal(70 - Fame.MaxLossPerWeek, report.After);
		Assert.Contains(report.Lines, l => l.StartsWith("Schlimmer wird der Ruf"));
	}

	[Fact]
	public void ServingAndAnnoyingGuests_IsTalkedAbout()
	{
		GuestSimulation simulation = new GuestSimulation { SeatCount = 2, FirstGuestDelay = 1e9 };
		simulation.StartShift();
		GuestModel guest = simulation.Spawn();
		simulation.Seated(guest);
		simulation.AcceptOrder(guest);
		simulation.Update(GuestSimulation.DrinkPatience + 1, powerOn: true);

		Assert.Equal(Fame.AnnoyedGuest, Fame.Notes.Single(n => n.Key == "verärgert").Delta);
	}

	[Fact]
	public void ViolenceInTheTavern_HurtsTheFame_AnExplicitFameWins()
	{
		GameEventDef def = EventLibrary.Events.First();
		EventOutcomeDef brawl = new EventOutcomeDef { Id = "test_brawl", Gastrecht = -10 };
		EventResolution resolution = EventService.Resolve(def, brawl);
		Assert.Contains("Bekanntheit", resolution.EffectsLine);
		Assert.Equal(-5, Fame.Pending);

		EventOutcomeDef famous = new EventOutcomeDef { Id = "test_famous", Gastrecht = -4, Fame = 3 };
		EventService.Resolve(def, famous);
		Assert.Equal(-2, Fame.Pending);
	}

	[Fact]
	public void SomeEvents_SetTheFameExplicitly_AndAreValid()
	{
		Assert.Empty(EventLibrary.Problems);
		Assert.Contains(EventLibrary.Events.SelectMany(e => e.Outcomes), o => o.Fame > 0);
		Assert.Contains(EventLibrary.Events.SelectMany(e => e.Outcomes), o => o.Fame < 0);
	}

	[Fact]
	public void Fame_IsSavedAndLoaded_OldSavesStartFresh()
	{
		Fame.Set(50);
		Fame.CloseWeek();
		FameSnapshot snapshot = Fame.Export();

		Fame.Reset();
		Fame.Import(snapshot);
		Assert.Equal(snapshot.Value, Fame.Value);
		Assert.Equal(snapshot.History, Fame.History);

		Fame.Import(null);
		Assert.Equal(Fame.StartValue, Fame.Value);
	}

	[Fact]
	public void TheShiftEnd_ClosesTheFameWeek()
	{
		Fame.Note("perfekt", "Perfekter Drink", Fame.PerfectDrink);
		StarCafeGame.Current.EndShift();
		Assert.NotNull(StarCafeGame.Current.LastFameReport);
		Assert.Equal(Fame.StartValue + Fame.PerfectDrink, StarCafeGame.Current.Fame);
	}
}
