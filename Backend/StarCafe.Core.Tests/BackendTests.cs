using System;
using System.IO;
using System.Linq;
using Xunit;

/// <summary>Installs an in-memory platform that serves the real Data/*.json files, like the game does from res://.</summary>
internal static class TestWorld
{
	private static InMemoryPlatform _platform;

	public static InMemoryPlatform Platform
	{
		get
		{
			if (_platform == null)
			{
				_platform = new InMemoryPlatform(seed: 1);
				string root = FindRepositoryRoot();
				foreach (string file in Directory.GetFiles(Path.Combine(root, "Data"), "*.json", SearchOption.AllDirectories))
				{
					string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
					_platform.Store.Texts["res://" + relative] = File.ReadAllText(file);
				}
				GamePlatform.Install(_platform);
				BarLibrary.EnsureLoaded(); // tests must not depend on which test class runs first
				LauncherConfig.TtsEnabled = false; // no real speech (Piper, network) while testing; the speech tests switch it on themselves

				// Task kinds the game registers from the frontend (the real one needs scenes).
				TaskService.Register("generator", () => new StandInTask());
			}
			return _platform;
		}
	}

	private static string FindRepositoryRoot()
	{
		string dir = AppContext.BaseDirectory;
		while (dir != null && !File.Exists(Path.Combine(dir, "project.godot")))
		{
			dir = Path.GetDirectoryName(dir);
		}
		return dir ?? throw new InvalidOperationException("project.godot not found above " + AppContext.BaseDirectory);
	}
}

internal sealed class StandInTask : GameTask
{
	public override void Start()
	{
	}
}

public class DataTests
{
	public DataTests() => _ = TestWorld.Platform;

	[Fact]
	public void BarData_LoadsAndHasRecipes()
	{
		BarLibrary.EnsureLoaded();
		Assert.NotEmpty(BarLibrary.Ingredients);
		Assert.NotEmpty(BarLibrary.Recipes);
		Assert.NotEmpty(BarLibrary.Species);
		Assert.NotEmpty(BarLibrary.Orders);
	}

	[Fact]
	public void Events_LoadWithoutProblems()
	{
		Assert.NotEmpty(EventLibrary.Events);
		Assert.Empty(EventLibrary.Problems);
	}

	[Fact]
	public void Items_LoadAndKnowTheWeapons()
	{
		Assert.NotEmpty(ItemLibrary.Items);
		Assert.Contains(ItemLibrary.Items, item => item.IsWeapon);
	}
}

public class BarTests
{
	public BarTests() => _ = TestWorld.Platform;

	[Fact]
	public void MixingARecipe_FindsThatRecipe()
	{
		RecipeDef recipe = BarLibrary.Recipes.First();
		DrinkMixer mixer = new DrinkMixer { Method = recipe.Method };
		foreach (string ingredient in recipe.Ingredients)
		{
			Assert.True(mixer.Add(ingredient));
		}
		Assert.True(mixer.CanFinish);
		Assert.Equal(recipe.Id, mixer.Recipe?.Id);
	}

	[Fact]
	public void MixKey_IgnoresIngredientOrder()
	{
		Assert.Equal(RecipeDef.MixKey(new[] { "a", "b" }, "schütteln"), RecipeDef.MixKey(new[] { "b", "a" }, "schütteln"));
	}
}

public class SessionTests
{
	public SessionTests() => _ = TestWorld.Platform;

	[Fact]
	public void SaveAndLoad_RestoresTheCalendar()
	{
		GameSession.NewGame();
		GameSession.EndShift();
		int day = GameSession.Clock.Day;
		Assert.True(GameSession.HasAutosave);

		GameSession.NewGame();
		Assert.NotEqual(day, GameSession.Clock.Day);

		Assert.True(GameSession.LoadAutosave(out string problem), problem);
		Assert.Equal(day, GameSession.Clock.Day);
	}

	[Fact]
	public void LoadingGarbage_FailsWithAReason()
	{
		TestWorld.Platform.Store.Texts["user://autosave.json"] = "{ not json";
		Assert.False(GameSession.LoadAutosave(out string problem));
		Assert.False(string.IsNullOrEmpty(problem));
		GameSession.NewGame();
		GameSession.Save();
	}
}

public class SettingsTests
{
	public SettingsTests() => _ = TestWorld.Platform;

	[Fact]
	public void ChangingASetting_IsWrittenToTheSettingsFile()
	{
		bool before = GameSettings.Profanity;
		try
		{
			GameSettings.Profanity = !before;
			ISettingsDocument file = GamePlatform.Settings.Open("user://settings.cfg");
			Assert.Equal(!before, file.GetBool("game", "profanity", before));
		}
		finally
		{
			GameSettings.Profanity = before;
		}
	}

	[Fact]
	public void PromptRules_FollowTheSettings()
	{
		bool before = GameSettings.Profanity;
		try
		{
			GameSettings.Profanity = false;
			Assert.Contains(GameSettings.BuildPromptRules(), rule => rule.Contains("Kraftausdrücke"));
		}
		finally
		{
			GameSettings.Profanity = before;
		}
	}
}

public class EventTests
{
	public EventTests() => _ = TestWorld.Platform;

	[Fact]
	public void Pick_FindsAnEventInANewGame()
	{
		GameSession.NewGame();
		Assert.NotNull(EventService.Pick(ignoreCooldown: true));
	}

	[Fact]
	public void TaskService_KnowsOnlyRegisteredTasks()
	{
		Assert.False(TaskService.IsKnown("gibt-es-nicht"));
		TaskService.Register("test-task", () => new DummyTask());
		Assert.True(TaskService.IsKnown("test-task"));
	}

	private sealed class DummyTask : GameTask
	{
		public override void Start()
		{
		}
	}
}

public class VoiceTests
{
	[Fact]
	public void WavDuration_MatchesTheSampleCount()
	{
		byte[] wav = WavFile.FromPcm16Mono(new byte[48000], 24000); // 24000 samples of 2 bytes = 1 s
		Assert.Equal(1.0, WavFile.DurationSeconds(wav), 3);
	}

	[Fact]
	public void SpeechCleaning_RemovesStageDirections()
	{
		Assert.Equal("Hallo Chef.", TtsService.CleanForSpeech("*seufzt* Hallo (leise) Chef."));
	}

	[Fact]
	public void EmotionTag_IsSplitOffTheReply()
	{
		string text = EmotionTag.Split("[genervt] Schon wieder du?", null, out string emotion);
		Assert.Equal("genervt", emotion);
		Assert.Equal("Schon wieder du?", text);
	}
}

public class GuestTests
{
	public GuestTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	private static GuestSimulation NewSimulation(int seats)
	{
		// No automatic arrivals: the tests bring guests in themselves.
		GuestSimulation simulation = new GuestSimulation { SeatCount = seats, FirstGuestDelay = 1e9, SpawnDelayMin = 1e9, SpawnDelayMax = 1e9 };
		simulation.StartShift();
		return simulation;
	}

	private static GuestModel SeatedAndOrdered(GuestSimulation simulation)
	{
		GuestModel guest = simulation.Spawn();
		Assert.NotNull(guest);
		simulation.Seated(guest);
		simulation.AcceptOrder(guest);
		return guest;
	}

	private static ItemStack Drink()
	{
		return new ItemStack { ItemId = "getraenk", Data = { ["recipe"] = BarLibrary.Recipes.First().Id, ["name"] = "Testdrink" } };
	}

	[Fact]
	public void Spawn_NeedsAFreeSeat_AndBindsTheOrderToTheGuest()
	{
		GuestSimulation simulation = NewSimulation(seats: 1);
		GuestModel arrived = null;
		simulation.GuestArrived += g => arrived = g;

		GuestModel guest = simulation.Spawn();

		Assert.Same(guest, arrived);
		Assert.Equal(GuestState.Arriving, guest.State);
		Assert.Equal(guest.Id, guest.Order.GuestId);
		Assert.Null(simulation.Spawn()); // the only seat is taken
	}

	[Fact]
	public void AcceptingAnOrder_ListsItAsOpen()
	{
		GuestSimulation simulation = NewSimulation(seats: 2);
		GuestModel guest = SeatedAndOrdered(simulation);

		Assert.Equal(GuestState.WaitingForDrink, guest.State);
		Assert.Contains(guest.Order, simulation.OpenOrders);
	}

	[Fact]
	public void WaitingTooLong_MakesTheGuestLeaveAnnoyed_AndIsRemembered()
	{
		GuestSimulation simulation = NewSimulation(seats: 2);
		GuestModel guest = SeatedAndOrdered(simulation);
		bool? annoyed = null;
		simulation.GuestLeft += (_, a) => annoyed = a;

		simulation.Update(GuestSimulation.DrinkPatience + 1, powerOn: true);

		Assert.True(annoyed);
		Assert.Empty(simulation.OpenOrders);
		Assert.Empty(simulation.Guests);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "warten_lassen");
	}

	[Fact]
	public void ServingWithoutADrink_ChangesNothing()
	{
		GuestSimulation simulation = NewSimulation(seats: 2);
		GuestModel guest = SeatedAndOrdered(simulation);

		ServeResult result = simulation.Serve(guest);

		Assert.False(result.Served);
		Assert.Equal(GuestState.WaitingForDrink, guest.State);
		Assert.Contains(guest.Order, simulation.OpenOrders);
	}

	[Fact]
	public void ACalmlyCarriedDrink_EarnsTheSteadyBonus_AShakenOneDoesNot()
	{
		GuestSimulation simulation = NewSimulation(seats: 2);
		GuestModel calmGuest = SeatedAndOrdered(simulation);
		Assert.True(PlayerState.Inventory.TryAdd(Drink()));
		ServeResult calm = simulation.Serve(calmGuest);
		Assert.True(calm.Served);
		Assert.Equal(calm.Rule == null ? Tray.SteadyBonus : 0, calm.SteadyBonus);

		GuestModel shakenGuest = SeatedAndOrdered(simulation);
		ItemStack shaken = Drink();
		shaken.Data[Tray.ShakenKey] = "1";
		Assert.True(PlayerState.Inventory.TryAdd(shaken));
		Assert.Equal(0, simulation.Serve(shakenGuest).SteadyBonus);
	}

	[Fact]
	public void ServingADrink_RatesItTakesItAndLetsTheGuestDrinkThenLeave()
	{
		GuestSimulation simulation = NewSimulation(seats: 2);
		GuestModel guest = SeatedAndOrdered(simulation);
		Assert.True(PlayerState.Inventory.TryAdd(Drink()));
		bool? annoyed = null;
		simulation.GuestLeft += (_, a) => annoyed = a;

		ServeResult result = simulation.Serve(guest);

		Assert.True(result.Served);
		Assert.NotNull(result.Rating);
		Assert.Equal(GuestState.Drinking, guest.State);
		Assert.Empty(simulation.OpenOrders);
		Assert.Equal(0, Tray.DrinkCount);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "serviert");

		simulation.Update(GuestSimulation.DrinkingTime + 1, powerOn: true);
		Assert.False(annoyed); // left, but not annoyed
		Assert.Empty(simulation.Guests);
	}

	[Fact]
	public void NobodyArrivesInABlackout()
	{
		GuestSimulation simulation = new GuestSimulation { SeatCount = 3, FirstGuestDelay = 0 };
		simulation.StartShift();

		simulation.Update(1, powerOn: false);
		Assert.Empty(simulation.Guests);

		simulation.StartShift();
		simulation.Update(1, powerOn: true);
		Assert.Single(simulation.Guests);
	}

	[Fact]
	public void TheFacade_ClearsTheGuestsWhenTheShiftEnds()
	{
		StarCafeGame game = StarCafeGame.Current;
		game.Guests.SeatCount = 2;
		Assert.NotNull(game.Guests.Spawn());

		game.EndShift();

		Assert.Empty(game.Guests.Guests);
		Assert.Empty(game.Guests.OpenOrders);
	}
}

public class TrayTests
{
	public TrayTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	/// <summary>
	/// Plays a walk at 60 steps per second: each leg is (velocity x, velocity y, seconds). Velocity changes are
	/// instant, as in the game. Returns everything that happened.
	/// </summary>
	private static TrayEvent Walk(Tray tray, int drinks, bool careful, params (double Vx, double Vy, double Seconds)[] legs)
	{
		TrayEvent all = TrayEvent.None;
		double vx = 0, vy = 0;
		foreach ((double Vx, double Vy, double Seconds) leg in legs)
		{
			int steps = (int)(leg.Seconds * 60);
			for (int i = 0; i < steps; i++)
			{
				double dvx = i == 0 ? leg.Vx - vx : 0, dvy = i == 0 ? leg.Vy - vy : 0;
				all |= tray.Step(dvx, dvy, drinks, careful, 1.0 / 60.0);
			}
			vx = leg.Vx;
			vy = leg.Vy;
		}
		return all;
	}

	private static (double, double, double)[] ZigZag(int turns, double speed) =>
		Enumerable.Range(0, turns).Select(i => (i % 2 == 0 ? speed : -speed, 0.0, 0.55)).ToArray();

	[Fact]
	public void EvenWalking_NeverSpills()
	{
		Tray tray = new Tray();
		for (int i = 0; i < 600; i++)
		{
			Assert.Equal(TrayEvent.None, tray.Step(0, 0, drinks: 2, careful: false, delta: 0.016));
		}
		Assert.Equal(0, tray.Tilt);
	}

	[Fact]
	public void AnOrdinaryWayToTheTable_DoesNotSpill()
	{
		// From the bar: right, stop, down, stop, left, stop – with two drinks, without Shift.
		Tray tray = new Tray();
		TrayEvent events = Walk(tray, 2, false,
			(220, 0, 1.4), (0, 0, 0.5), (0, 220, 1.2), (0, 0, 0.4), (-220, 0, 0.8), (0, 0, 1.0));
		Assert.False(events.HasFlag(TrayEvent.Spill));
		Assert.InRange(tray.Tilt, 0, 0.3); // calmed down again
	}

	[Fact]
	public void ZigZaggingInTheRhythm_Spills_CarefulWalkingDoesNot()
	{
		// Turning around every half swing builds the sloshing up.
		Assert.True(Walk(new Tray(), 2, false, ZigZag(10, 220)).HasFlag(TrayEvent.Spill));
		// Shift: slower and gentler.
		Assert.False(Walk(new Tray(), 2, true, ZigZag(10, 220 * 0.55)).HasFlag(TrayEvent.Spill));
	}

	[Fact]
	public void AShortPeakOverTheRim_IsForgiven()
	{
		Tray tray = new Tray();
		// Four hard turns in the rhythm: the liquid reaches the rim, but stopping in time saves the drink.
		TrayEvent events = Walk(tray, 1, false, ZigZag(4, 220).Append((0.0, 0.0, 2.0)).ToArray());
		Assert.True(events.HasFlag(TrayEvent.Wobble));
		Assert.True(events.HasFlag(TrayEvent.Overflowing));
		Assert.True(events.HasFlag(TrayEvent.Saved));
		Assert.False(events.HasFlag(TrayEvent.Spill));
	}

	[Fact]
	public void OnlyCalmlyCarriedDrinks_EarnTheSteadyBonus()
	{
		Assert.True(PlayerState.Inventory.TryAdd(new ItemStack { ItemId = "getraenk", Data = { ["name"] = "Ruhig" } }));
		ItemStack calm = PlayerState.Inventory.All().First(s => s.Stack.ItemId == "getraenk").Stack;
		Tray tray = new Tray();
		Walk(tray, 1, false, (220, 0, 1.0), (0, 0, 1.0));
		Assert.True(Tray.CarriedCalmly(calm));

		Walk(tray, 1, false, ZigZag(4, 220));
		Assert.False(Tray.CarriedCalmly(calm));
	}

	[Fact]
	public void Spilling_LosesTheDrink_LeavesAPuddleAndIsRemembered()
	{
		Assert.True(PlayerState.Inventory.TryAdd(new ItemStack { ItemId = "getraenk", Data = { ["name"] = "Testdrink" } }));
		Tray tray = new Tray();

		ItemStack lost = tray.SpillOne(100, 200);

		Assert.Equal("Testdrink", lost.DisplayName);
		Assert.Equal(0, Tray.DrinkCount);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "verschuettet");
		Assert.Null(tray.SpillOne(0, 0)); // nothing left to spill
	}
}

public class ConversationActionTests
{
	public ConversationActionTests()
	{
		_ = TestWorld.Platform;
		TestWorld.Platform.PlayerInTavern = true;
		TestWorld.Platform.Variables.Values["STARCAFE_OFFLINE"] = "1";
		TestWorld.Platform.Variables.Values["STARCAFE_ACTION_ROLL"] = "";
		GameSession.NewGame();
	}

	private static GameEventDef Event(Func<GameEventDef, bool> where = null) =>
		EventLibrary.Events.First(e => where == null || where(e));

	private static void Roll(string result) => TestWorld.Platform.Variables.Values["STARCAFE_ACTION_ROLL"] = result;

	[Fact]
	public void AllEventsKnowStrengthWitsAndPockets()
	{
		Assert.All(EventLibrary.Events, e =>
		{
			Assert.InRange(e.Speaker.Strength, 1, 3);
			Assert.InRange(e.Speaker.Wits, 1, 3);
			Assert.NotNull(e.Speaker.Pockets);
		});
		Assert.Empty(EventLibrary.Problems);
	}

	[Fact]
	public void Steal_Hit_PaysCreditsAndWorksOnlyOnce()
	{
		Roll("hit");
		EventConversation talk = new EventConversation(Event(e => !e.Speaker.Remote));
		int before = GameSession.Clock.Day; // untouched by stealing
		int credits = PlayerState.Credits;

		ActionReport first = ConversationActions.Steal(talk);

		Assert.True(first.Success);
		Assert.True(PlayerState.Credits >= credits);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "diebstahl" && d.Tags.Contains("unbemerkt"));
		Assert.False(ConversationActions.CanUse(talk, ConversationAction.Bestehlen, out string reason));
		Assert.False(string.IsNullOrEmpty(reason));
		Assert.Equal(before, GameSession.Clock.Day);
	}

	[Fact]
	public void Steal_Caught_EndsWithTheGeneralOutcomeOrStartsABrawl()
	{
		Roll("miss");
		GameEventDef def = Event(e => !e.Speaker.Remote && e.Speaker.Strength == 1 && e.FindActionOutcome(ConversationActions.Bestehlen, ConversationActions.Fehlschlag) == null);
		EventConversation talk = new EventConversation(def);

		ActionReport report = ConversationActions.Steal(talk);

		Assert.False(report.Success);
		Assert.False(report.StartsBrawl); // weak speakers do not fight
		Assert.Equal("_bestehlen_erwischt", report.Outcome.Id);
		Assert.True(report.Outcome.Gastrecht < 0);
		Assert.Contains(PlayerState.Deeds, d => d.Kind == "diebstahl" && d.Tags.Contains("erwischt"));
	}

	[Fact]
	public void RemoteSpeakers_CannotBeStolenFromOrAttacked()
	{
		GameEventDef remote = EventLibrary.Events.FirstOrDefault(e => e.Speaker.Remote);
		if (remote == null)
		{
			return; // no remote speaker in the data: nothing to check
		}
		EventConversation talk = new EventConversation(remote);
		Assert.False(ConversationActions.CanUse(talk, ConversationAction.Bestehlen, out _));
		Assert.False(ConversationActions.CanUse(talk, ConversationAction.Angreifen, out _));
		Assert.True(ConversationActions.CanUse(talk, ConversationAction.Taeuschen, out _));
	}

	[Fact]
	public void AttackingIsOnlyPossibleInTheTavern()
	{
		TestWorld.Platform.PlayerInTavern = false;
		EventConversation talk = new EventConversation(Event(e => !e.Speaker.Remote));
		Assert.False(ConversationActions.CanUse(talk, ConversationAction.Angreifen, out string reason));
		Assert.Contains("Schankraum", reason);
	}

	[Fact]
	public async System.Threading.Tasks.Task FailedLie_CostsARound_AndTwoFailuresEscalate()
	{
		Roll("miss");
		GameEventDef def = Event(e => !e.Speaker.Remote && e.Speaker.Strength >= 2 && e.FindActionOutcome(ConversationActions.Taeuschen, ConversationActions.Fehlschlag) == null);
		EventConversation talk = new EventConversation(def);
		int left = talk.TurnsLeft;

		ActionReport first = await ConversationActions.DeceiveAsync(talk, "Ich bin vom Imperium.");
		Assert.False(first.Success);
		Assert.Equal(1, talk.Penalty);
		Assert.Equal(1, talk.FailedLies);
		Assert.True(talk.TurnsLeft < left);
		Assert.False(first.StartsBrawl);

		bool brawlRequested = false;
		Action<GameEventDef, bool> seen = (_, byPlayer) => brawlRequested = !byPlayer;
		StarCafeGame.BrawlRequested += seen;
		try
		{
			ActionReport second = await ConversationActions.DeceiveAsync(talk, "Wirklich, ich schwöre es.");
			Assert.True(second.StartsBrawl);
			Assert.True(brawlRequested);
			Assert.True(StarCafeGame.Current.IsBrawlActive);
		}
		finally
		{
			StarCafeGame.BrawlRequested -= seen;
			StarCafeGame.Current.BrawlCancelled();
		}
	}

	[Fact]
	public void Attack_QueuesABrawl_AndFinishingItRecordsItAndGivesTheOutcome()
	{
		GameEventDef def = Event(e => !e.Speaker.Remote);
		EventConversation talk = new EventConversation(def);
		GameEventDef requested = null;
		bool? byPlayer = null;
		Action<GameEventDef, bool> seen = (d, p) => { requested = d; byPlayer = p; };
		StarCafeGame.BrawlRequested += seen;
		var changes = new System.Collections.Generic.List<bool>();
		Action<bool, string> changed = (running, _) => changes.Add(running);
		StarCafeGame.Current.BrawlChanged += changed;
		try
		{
			ActionReport report = ConversationActions.Attack(talk);

			Assert.True(report.StartsBrawl);
			Assert.True(talk.IsFinished);
			Assert.Same(def, requested);
			Assert.True(byPlayer);
			Assert.True(StarCafeGame.Current.IsBrawlActive);

			StarCafeGame.Current.BrawlStarted(def);
			BrawlEnd end = StarCafeGame.Current.FinishBrawl(def, ConversationActions.Sieg, startedByPlayer: true, witnesses: 2);

			Assert.NotNull(end.Outcome);
			Assert.NotNull(end.Resolution);
			Assert.False(StarCafeGame.Current.IsBrawlActive);
			Assert.Equal(new[] { true, false }, changes);
			Assert.Contains(PlayerState.Deeds, d => d.Kind == "schlaegerei" && d.Witnessed && d.Tags.Contains("sieg"));
		}
		finally
		{
			StarCafeGame.BrawlRequested -= seen;
			StarCafeGame.Current.BrawlChanged -= changed;
			StarCafeGame.Current.BrawlCancelled();
		}
	}

	[Theory]
	[InlineData("angreifen_sieg")]
	[InlineData("angreifen_flucht")]
	[InlineData("angreifen_niederlage")]
	[InlineData("bestehlen_erwischt")]
	[InlineData("eskaliert")]
	public void GeneralOutcomes_HurtTheGastrecht(string key)
	{
		EventOutcomeDef outcome = ConversationActions.GeneralOutcome(Event(), key);
		Assert.True(outcome.Gastrecht < 0);
		Assert.False(string.IsNullOrWhiteSpace(outcome.Result));
	}
}

public class MemoryTests
{
	public MemoryTests()
	{
		_ = TestWorld.Platform;
		TestWorld.Platform.PlayerInTavern = true;
		GameSession.NewGame();
	}

	[Fact]
	public void ANewGameStartsUnwanted()
	{
		Assert.Equal(0, StarCafeGame.Current.Wanted);
		Assert.Equal("unauffällig", StarCafeGame.WantedStage(0));
		Assert.Empty(StarCafeGame.Current.Rumors);
	}

	[Fact]
	public void Wanted_RisesWithDeeds_AndStageNamesFollow()
	{
		MemoryService.ChangeWanted(35, "Test");
		Assert.Equal(35, StarCafeGame.Current.Wanted);
		Assert.Equal("unter Beobachtung", StarCafeGame.WantedStage(StarCafeGame.Current.Wanted));
		MemoryService.ChangeWanted(500, "Test");
		Assert.Equal(MemoryService.MaxWanted, StarCafeGame.Current.Wanted);
		MemoryService.ChangeWanted(-500, "Test");
		Assert.Equal(0, StarCafeGame.Current.Wanted);
	}

	[Fact]
	public void CrossingAThreshold_TellsThePlayer()
	{
		string notice = null;
		Action<string> seen = text => notice = text;
		StarCafeGame.Notice += seen;
		try
		{
			MemoryService.ChangeWanted(MemoryService.Patrols, "Test");
		}
		finally
		{
			StarCafeGame.Notice -= seen;
		}
		Assert.Contains("Fahndung", notice);
	}

	[Fact]
	public void AShiftEnd_LetsTheWantedLevelFade()
	{
		MemoryService.ChangeWanted(40, "Test");
		StarCafeGame.Current.EndShift();
		Assert.Equal(40 - MemoryService.WeeklyDecay, StarCafeGame.Current.Wanted);
		// The change over the shift counts the deeds (+40) and the decay (-8).
		Assert.Equal(40 - MemoryService.WeeklyDecay, StarCafeGame.Current.LastShiftWantedChange);
	}

	[Fact]
	public void AWitnessedDeed_IsKnownToTheVictimsFaction()
	{
		PlayerState.Record("diebstahl", "Test", new[] { "fraktion:Soeldner", "unbemerkt" }, witnessed: true);
		GameEventDef def = EventLibrary.Events.First(e => e.Speaker.Faction == "Soeldner");
		string text = MemoryService.DescribeForSpeaker(def.Speaker);
		Assert.False(string.IsNullOrWhiteSpace(text));
	}

	[Fact]
	public void MemoryAndWantedLevel_SurviveSavingAndLoading()
	{
		MemoryService.ChangeWanted(22, "Test");
		PlayerState.Record("diebstahl", "Test", new[] { "fraktion:Soeldner" }, witnessed: true);
		Assert.True(StarCafeGame.Current.Save());

		GameSession.NewGame();
		Assert.Equal(0, StarCafeGame.Current.Wanted);

		Assert.True(StarCafeGame.Current.Load(out string problem), problem);
		Assert.Equal(22, StarCafeGame.Current.Wanted);
	}

	[Fact]
	public void AHiddenOutcome_IsLockedUntilTheItemIsInTheInventory()
	{
		GameEventDef def = EventLibrary.Events.FirstOrDefault(e => e.Outcomes.Any(o => o.Requires != null && o.Requires.Items.Count > 0 && o.Requires.Flags.Count == 0 && o.Requires.Deeds.Count == 0 && o.Requires.MinWanted == 0));
		Assert.NotNull(def);
		EventOutcomeDef hidden = def.Outcomes.First(o => o.Requires != null && o.Requires.Items.Count > 0 && o.Requires.Flags.Count == 0 && o.Requires.Deeds.Count == 0 && o.Requires.MinWanted == 0);

		Assert.Contains(hidden, def.LockedOutcomes);
		Assert.DoesNotContain(hidden, def.TalkOutcomes);

		Assert.True(PlayerState.Inventory.TryAdd(new ItemStack { ItemId = hidden.Requires.Items[0] }));

		Assert.Contains(hidden, def.TalkOutcomes);
		Assert.DoesNotContain(hidden, def.LockedOutcomes);
	}

	[Fact]
	public void EventsWithAWantedRange_AreOnlyPickedInRange()
	{
		GameEventDef search = EventLibrary.Events.FirstOrDefault(e => e.MinWanted >= MemoryService.Search);
		if (search == null)
		{
			return;
		}
		Assert.DoesNotContain(Enumerable.Range(0, 200).Select(_ => EventService.Pick(ignoreCooldown: true)), e => e?.Id == search.Id);
		MemoryService.ChangeWanted(search.MinWanted, "Test");
		Assert.Contains(Enumerable.Range(0, 400).Select(_ => EventService.Pick(ignoreCooldown: true)), e => e?.Id == search.Id);
	}
}

public class BarServiceTests
{
	public BarServiceTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	private static RecipeDef Unknown() => BarLibrary.Recipes.First(r => !PlayerState.KnowsRecipe(r.Id) && r.Ingredients.All(i => string.IsNullOrEmpty(BarLibrary.Ingredient(i).RequiresItem)));

	[Fact]
	public void TryAdd_RefusesAFifthIngredient()
	{
		DrinkMixer mixer = new DrinkMixer();
		string id = BarLibrary.Ingredients.First(i => string.IsNullOrEmpty(i.RequiresItem)).Id;
		for (int i = 0; i < DrinkMixer.MaxIngredients; i++)
		{
			Assert.True(BarService.TryAdd(mixer, id, out _));
		}
		Assert.False(BarService.TryAdd(mixer, id, out string reason));
		Assert.Contains("voll", reason);
	}

	[Fact]
	public void StockIngredients_NeedTheItemInTheInventory()
	{
		IngredientDef stock = BarLibrary.Ingredients.FirstOrDefault(i => !string.IsNullOrEmpty(i.RequiresItem));
		Assert.NotNull(stock);
		DrinkMixer mixer = new DrinkMixer();
		Assert.Equal(0, BarService.Available(stock, mixer));
		Assert.False(BarService.TryAdd(mixer, stock.Id, out string reason));
		Assert.Contains("leer", reason);

		PlayerState.Inventory.TryAdd(new ItemStack { ItemId = stock.RequiresItem, Count = 2 });
		Assert.Equal(2, BarService.Available(stock, mixer));
		Assert.True(BarService.TryAdd(mixer, stock.Id, out _));
		Assert.Equal(1, BarService.Available(stock, mixer));
	}

	[Fact]
	public void Finish_NeedsAMethod_ThenPutsTheDrinkOnTheTray()
	{
		RecipeDef recipe = Unknown();
		DrinkMixer mixer = new DrinkMixer();
		foreach (string ingredient in recipe.Ingredients)
		{
			Assert.True(BarService.TryAdd(mixer, ingredient, out _));
		}
		Assert.False(BarService.Finish(mixer, null).Ok); // no method yet
		Assert.Equal(0, Tray.DrinkCount);

		mixer.Method = recipe.Method;
		PlayerState.AddCredits(500, "Test");
		int credits = PlayerState.Credits;
		string bottle = recipe.Ingredients.FirstOrDefault(i => BarStock.IsStocked(BarLibrary.Ingredient(i)));
		int portions = BarStock.Portions(bottle);
		MixResult result = BarService.Finish(mixer, null);

		Assert.True(result.Ok);
		Assert.Equal(recipe.Id, result.NewRecipe?.Id); // learned on the first exact mix
		Assert.True(PlayerState.KnowsRecipe(recipe.Id));
		Assert.Equal(1, Tray.DrinkCount);
		Assert.True(mixer.IsEmpty);
		Assert.Equal(credits, PlayerState.Credits); // the bottles were paid at the supplier
		if (bottle != null)
		{
			Assert.Equal(portions - recipe.Ingredients.Count(i => i == bottle), BarStock.Portions(bottle));
		}
	}

	[Fact]
	public void ADrinkMadeForAnOrder_IsRecognisedOnTheTray()
	{
		GuestOrder order = new GuestOrder { GuestId = "g1", GuestName = "Testgast", Template = BarLibrary.Orders.First() };
		Assert.False(BarService.HasDrinkFor(order));

		RecipeDef recipe = BarLibrary.Recipes.First(r => r.Ingredients.All(i => string.IsNullOrEmpty(BarLibrary.Ingredient(i).RequiresItem)));
		DrinkMixer mixer = new DrinkMixer { Method = recipe.Method };
		foreach (string ingredient in recipe.Ingredients)
		{
			mixer.Add(ingredient);
		}
		PlayerState.AddCredits(500, "Test");
		Assert.True(BarService.Finish(mixer, order).Ok);

		Assert.True(BarService.HasDrinkFor(order));
	}
}

public class EventSchedulerTests
{
	public EventSchedulerTests() => _ = TestWorld.Platform;

	/// <summary>Plays <paramref name="seconds"/> of calm play in 0.1 s steps and returns the times at which events came.</summary>
	private static System.Collections.Generic.List<double> Play(EventScheduler scheduler, double seconds, Func<double, bool> busyAt = null)
	{
		var times = new System.Collections.Generic.List<double>();
		for (double t = 0; t < seconds; t += 0.1)
		{
			if (scheduler.Update(0.1, busyAt != null && busyAt(t)))
			{
				times.Add(t);
			}
		}
		return times;
	}

	[Fact]
	public void TheFirstEvent_NeverComesBeforeTheFirstDelay()
	{
		for (int run = 0; run < 20; run++)
		{
			EventScheduler scheduler = new EventScheduler();
			scheduler.StartShift(2);
			var times = Play(scheduler, 600);
			Assert.NotEmpty(times);
			Assert.InRange(times[0], scheduler.Pacing.FirstDelayMin - 0.2, scheduler.Pacing.FirstDelayMax + 0.2);
		}
	}

	[Fact]
	public void AShift_BringsExactlyItsBudget_WithMinimumSpacing()
	{
		EventScheduler scheduler = new EventScheduler();
		scheduler.StartShift(3);

		var times = Play(scheduler, 3000);

		Assert.Equal(3, times.Count);
		Assert.Equal(0, scheduler.Remaining);
		for (int i = 1; i < times.Count; i++)
		{
			Assert.True(times[i] - times[i - 1] >= scheduler.Pacing.BetweenMin - 0.2, $"events {i - 1} and {i} are only {times[i] - times[i - 1]:F1} s apart");
		}
	}

	[Fact]
	public void WhileThePlayerIsBusy_TheClockStandsStill()
	{
		EventScheduler scheduler = new EventScheduler();
		scheduler.StartShift(1);

		var times = Play(scheduler, 1000, busyAt: t => t < 500); // busy for the first 500 s

		Assert.Single(times);
		// 500 s busy do not count: the event comes after the pause (15 s) and the first delay, not at once.
		Assert.True(times[0] >= 500 + scheduler.Pacing.GraceAfterBusy + scheduler.Pacing.FirstDelayMin - 1, $"event came at {times[0]:F1} s");
	}

	[Fact]
	public void NoEventIsWaitingWhenThePlayerBecomesFree()
	{
		EventScheduler scheduler = new EventScheduler();
		scheduler.StartShift(2);
		Play(scheduler, 70); // clock nearly run down … (first delay 60-90 s)
		// … now a long conversation:
		Assert.Empty(Play(scheduler, 300, busyAt: _ => true));
		// Freed again: first the pause, then the rest of the countdown – never at once.
		var times = Play(scheduler, 200);
		Assert.NotEmpty(times);
		Assert.True(times[0] >= scheduler.Pacing.GraceAfterBusy - 0.2);
	}

	[Fact]
	public void TheFacade_HandsOutNoEvent_DuringATask_OrBelowDeck()
	{
		StarCafeGame game = StarCafeGame.Current;
		GameSession.NewGame();
		game.EventSchedule.StartShift(2);
		game.EventSchedule.Pacing.FirstDelayMin = 0;
		game.EventSchedule.Pacing.FirstDelayMax = 0;
		game.EventSchedule.Pacing.GraceAfterBusy = 0;
		game.EventSchedule.StartShift(2);

		TestWorld.Platform.PlayerInTavern = false;
		Assert.Null(game.NextEvent(1, uiBusy: false));
		TestWorld.Platform.PlayerInTavern = true;
		Assert.Null(game.NextEvent(1, uiBusy: true));
		GameEventDef def = game.NextEvent(1, uiBusy: false);
		Assert.NotNull(def);

		// restore the normal pacing for other tests
		game.EventSchedule.Pacing.FirstDelayMin = 60;
		game.EventSchedule.Pacing.FirstDelayMax = 90;
		game.EventSchedule.Pacing.GraceAfterBusy = 15;
	}

	[Fact]
	public void NoEventsSwitch_StopsEverything()
	{
		StarCafeGame game = StarCafeGame.Current;
		game.EventSchedule.Pacing.FirstDelayMin = 0;
		game.EventSchedule.Pacing.FirstDelayMax = 0;
		game.EventSchedule.Pacing.GraceAfterBusy = 0;
		game.EventSchedule.StartShift(2);
		TestWorld.Platform.Variables.Values["STARCAFE_NO_EVENTS"] = "1";
		try
		{
			Assert.Null(game.NextEvent(1, uiBusy: false));
		}
		finally
		{
			TestWorld.Platform.Variables.Values["STARCAFE_NO_EVENTS"] = "";
			game.EventSchedule.Pacing.FirstDelayMin = 60;
			game.EventSchedule.Pacing.FirstDelayMax = 90;
			game.EventSchedule.Pacing.GraceAfterBusy = 15;
		}
	}
}

public class SpeechFallbackTests : IDisposable
{
	private sealed class FakeProvider : ITtsProvider
	{
		private readonly Func<TtsException> _fail;

		public FakeProvider(TtsProviderKind kind, Func<TtsException> fail)
		{
			Kind = kind;
			_fail = fail;
		}

		public int Calls { get; private set; }

		public TtsProviderKind Kind { get; }

		public string Name => "Fake " + Kind;

		public bool IsReady(out string problem)
		{
			problem = null;
			return true;
		}

		public System.Collections.Generic.IReadOnlyList<TtsVoice> GetVoices() => new TtsVoice[0];

		public string CacheKey(TtsRequest request) => Guid.NewGuid().ToString(); // never cached

		public System.Threading.Tasks.Task<byte[]> SynthesizeAsync(TtsRequest request)
		{
			Calls++;
			if (_fail != null)
			{
				throw _fail();
			}
			return System.Threading.Tasks.Task.FromResult(WavFile.FromPcm16Mono(new byte[4800], 24000));
		}
	}

	private static readonly ITtsProvider RealPiper = TtsService.ProviderFor(TtsProviderKind.Piper);

	private static readonly ITtsProvider RealGemini = TtsService.ProviderFor(TtsProviderKind.Gemini);

	private readonly bool _enabledBefore;

	private readonly TtsProviderKind _providerBefore;

	private readonly int _volumeBefore;

	public SpeechFallbackTests()
	{
		_ = TestWorld.Platform;
		_enabledBefore = LauncherConfig.TtsEnabled;
		_providerBefore = LauncherConfig.TtsProvider;
		_volumeBefore = LauncherConfig.TtsVolume;
		TtsService.SuspensionTime = TimeSpan.FromMinutes(10);
		LauncherConfig.TtsEnabled = true;
		LauncherConfig.TtsProvider = TtsProviderKind.Gemini;
		TtsService.ResetProviderProblems(); // the setters above reset it, make that explicit
	}

	/// <summary>The launcher settings are static: put them back so other tests do not start speaking over the network.</summary>
	public void Dispose()
	{
		LauncherConfig.TtsEnabled = _enabledBefore;
		LauncherConfig.TtsProvider = _providerBefore;
		LauncherConfig.TtsVolume = _volumeBefore;
		TtsService.ResetProviderProblems();
	}

	private static void RestoreProviders()
	{
		TtsService.SetProvider(TtsProviderKind.Piper, RealPiper);
		TtsService.SetProvider(TtsProviderKind.Gemini, RealGemini);
		TtsService.ResetProviderProblems();
		TtsService.ClearCache(); // the fake clips were written to the temp folder
	}

	[Fact]
	public async System.Threading.Tasks.Task ANoCreditError_IsNotRepeatedOnEveryLine_AndTheNextVoiceTakesOver()
	{
		FakeProvider gemini = new FakeProvider(TtsProviderKind.Gemini, () => new TtsException("Gemini-Stimme: HTTP 402") { Permanent = true });
		FakeProvider piper = new FakeProvider(TtsProviderKind.Piper, null);
		TtsService.SetProvider(TtsProviderKind.Gemini, gemini);
		TtsService.SetProvider(TtsProviderKind.Piper, piper);
		int notices = 0;
		Action<string> seen = _ => notices++;
		StarCafeGame.Notice += seen;
		try
		{
			TtsClip first = await TtsService.PrepareAsync("Floki", "Erste Zeile.");
			TtsClip second = await TtsService.PrepareAsync("Floki", "Zweite Zeile.");
			TtsClip third = await TtsService.PrepareAsync("Floki", "Dritte Zeile.");

			Assert.Equal(1, gemini.Calls); // asked once, then left alone
			Assert.True(TtsService.IsSuspended(TtsProviderKind.Gemini));
			Assert.Equal(3, piper.Calls);
			Assert.All(new[] { first, second, third }, clip => Assert.NotNull(clip?.Wav));
			Assert.Equal(1, notices); // the player is told once
		}
		finally
		{
			StarCafeGame.Notice -= seen;
			RestoreProviders();
		}
	}

	[Fact]
	public async System.Threading.Tasks.Task ATemporaryError_IsRetriedOnTheNextLine()
	{
		FakeProvider gemini = new FakeProvider(TtsProviderKind.Gemini, () => new TtsException("Gemini-Stimme: Zeitüberschreitung"));
		TtsService.SetProvider(TtsProviderKind.Gemini, gemini);
		TtsService.SetProvider(TtsProviderKind.Piper, new FakeProvider(TtsProviderKind.Piper, null));
		try
		{
			await TtsService.PrepareAsync("Floki", "Erste Zeile.");
			await TtsService.PrepareAsync("Floki", "Zweite Zeile.");

			Assert.Equal(2, gemini.Calls);
			Assert.False(TtsService.IsSuspended(TtsProviderKind.Gemini));
		}
		finally
		{
			RestoreProviders();
		}
	}

	[Fact]
	public async System.Threading.Tasks.Task OnlyKeyProviderOrModelChanges_ForgetTheProblem()
	{
		TtsService.SetProvider(TtsProviderKind.Gemini, new FakeProvider(TtsProviderKind.Gemini, () => new TtsException("HTTP 401") { Permanent = true }));
		TtsService.SetProvider(TtsProviderKind.Piper, new FakeProvider(TtsProviderKind.Piper, null));
		try
		{
			await TtsService.PrepareAsync("Floki", "Zeile.");
			Assert.True(TtsService.IsSuspended(TtsProviderKind.Gemini));

			LauncherConfig.TtsVolume = LauncherConfig.TtsVolume == 50 ? 51 : 50; // volume does not matter for a broken key
			Assert.True(TtsService.IsSuspended(TtsProviderKind.Gemini));

			LauncherConfig.StoredApiKey = LauncherConfig.StoredApiKey + "x"; // a new key might work
			LauncherConfig.TtsProvider = LauncherConfig.TtsProvider;
			TtsService.ResetProviderProblems();
			Assert.False(TtsService.IsSuspended(TtsProviderKind.Gemini));
		}
		finally
		{
			RestoreProviders();
		}
	}

	[Fact]
	public void HttpReasons_AreNamedForThePlayer()
	{
		Assert.Equal("Guthaben aufgebraucht", TtsException.ReasonForHttp(402));
		Assert.NotNull(TtsException.ReasonForHttp(401));
		Assert.Null(TtsException.ReasonForHttp(500));
	}
}

public class EventBudgetTests
{
	[Fact]
	public void ABudgetEvent_IsGivenBack_WhenNothingCanBePicked()
	{
		EventScheduler scheduler = new EventScheduler();
		scheduler.StartShift(2);
		scheduler.Pacing.FirstDelayMin = scheduler.Pacing.FirstDelayMax = 0;
		scheduler.StartShift(2);
		Assert.True(scheduler.Update(1, busy: false));
		Assert.Equal(1, scheduler.Remaining);

		scheduler.GiveBack();

		Assert.Equal(2, scheduler.Remaining);
		Assert.Equal(30, scheduler.Countdown);
	}
}
