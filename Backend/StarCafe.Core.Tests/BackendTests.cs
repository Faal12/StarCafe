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
