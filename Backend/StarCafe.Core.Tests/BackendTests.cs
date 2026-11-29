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

	[Fact]
	public void EvenWalking_NeverSpills()
	{
		Tray tray = new Tray();
		for (int i = 0; i < 600; i++)
		{
			Assert.False(tray.Step(0, drinks: 2, careful: false, delta: 0.016));
		}
		Assert.Equal(0, tray.Tilt);
	}

	[Fact]
	public void ZigZagging_SpillsAndCarefulWalkingIsGentler()
	{
		Tray rough = new Tray();
		Tray careful = new Tray();
		int roughSteps = 0;
		int carefulSteps = 0;
		while (!rough.Step(400, 1, false, 0.016) && roughSteps < 10000)
		{
			roughSteps++;
		}
		while (!careful.Step(400, 1, true, 0.016) && carefulSteps < 10000)
		{
			carefulSteps++;
		}
		Assert.InRange(roughSteps, 1, 9999);
		Assert.True(careful.Tilt < rough.Tilt || carefulSteps > roughSteps);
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
