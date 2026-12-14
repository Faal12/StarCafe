using System.Linq;
using Xunit;

public class PrologueTests
{
	public PrologueTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	[Fact]
	public void TheScript_LoadsWithoutProblems_AndAsksTheNameOnce()
	{
		Prologue.Reload();
		Assert.Empty(Prologue.Problems);
		Assert.Single(Prologue.Steps, s => s.Type == PrologueStepKind.AskName);

		int ask = Prologue.Steps.ToList().FindIndex(s => s.Type == PrologueStepKind.AskName);
		Assert.All(Prologue.Steps.Take(ask), s => Assert.False(s.UsesName));
		Assert.Contains(Prologue.Steps.Skip(ask), s => s.UsesName);
	}

	[Fact]
	public void TheScript_ShowsThePlanet_TheScroll_TheLetter_AndToldScenes()
	{
		var scenes = Prologue.Steps.Where(s => s.Type == PrologueStepKind.Scene).Select(s => s.Scene).ToList();
		Assert.Equal("planet", scenes[0]);
		Assert.True(scenes.IndexOf("rolle_zu") < scenes.IndexOf("rolle_auf"));
		Assert.True(scenes.IndexOf("rolle_auf") < scenes.IndexOf("brief"));
		Assert.True(scenes.IndexOf("brief") < scenes.IndexOf("siegel"));
		Assert.All(scenes, scene => Assert.Contains(scene, Prologue.Scenes));

		Assert.Contains(Prologue.Steps, s => s.Type == PrologueStepKind.Letter && s.Text.Contains("KUPFERLERCHE"));
		Assert.Contains(Prologue.Steps, s => s.Type == PrologueStepKind.Card && s.Title.Contains("Entscheidung"));
		// Thessk is a scene of its own now: the dealer, Floki's voice, the haggling, the gifts.
		Assert.True(scenes.IndexOf("thessk") < scenes.IndexOf("zubehoer"));
		Assert.True(scenes.IndexOf("zubehoer") < scenes.IndexOf("schiff"));
		Assert.Single(Prologue.Steps, s => s.Type == PrologueStepKind.Haggle);
		Assert.Contains(Prologue.Steps, s => s.Speaker == "Floki" && s.Mood == "kiste");
		Assert.Contains(Prologue.Steps, s => s.Speaker == "Floki" && s.Mood == "headset");
		// Every spoken step has someone who speaks it.
		Assert.All(Prologue.Steps.Where(s => s.Type is PrologueStepKind.Line or PrologueStepKind.Letter or PrologueStepKind.Card),
			s => Assert.False(string.IsNullOrWhiteSpace(s.Speaker)));
	}

	[Fact]
	public void TheLetter_NamesTheHero()
	{
		PrologueStep greeting = Prologue.Steps.First(s => s.Type == PrologueStepKind.Letter);
		Assert.Equal("Sehr geehrter Herr Renat,", greeting.TextWith("Renat"));
		Assert.Equal("Sehr geehrter Herr Chef,", greeting.TextWith(""));
	}

	[Theory]
	[InlineData("renat", true, "Renat")]
	[InlineData("  anna   lena  ", true, "Anna Lena")]
	[InlineData("Jean-Luc", true, "Jean-Luc")]
	[InlineData("O'Brien", true, "O'Brien")]
	[InlineData("Jürgen", true, "Jürgen")]
	[InlineData("", false, null)]
	[InlineData("A", false, null)]
	[InlineData("R2D2", false, null)]
	[InlineData("-Max", false, null)]
	[InlineData("Ein viel zu langer Name hier", false, null)]
	public void Names_AreCleanedAndChecked(string input, bool ok, string expected)
	{
		Assert.Equal(ok, HeroName.TryNormalize(input, out string name, out string problem));
		if (ok)
		{
			Assert.Equal(expected, name);
			Assert.Null(problem);
		}
		else
		{
			Assert.False(string.IsNullOrEmpty(problem));
		}
	}

	[Fact]
	public void TheName_IsSavedAndLoaded_AndANewGameForgetsIt()
	{
		Assert.False(StarCafeGame.Current.SetPlayerName("", out _));
		Assert.Equal("Chef", StarCafeGame.Current.PlayerNameOrFallback);

		Assert.True(StarCafeGame.Current.SetPlayerName("renat", out _));
		Assert.Equal("Renat", StarCafeGame.Current.PlayerName);
		Assert.True(GameSession.Save());
		Assert.StartsWith("Renat · Woche 1", GameSession.DescribeAutosave());

		GameSession.NewGame();
		Assert.Equal("", StarCafeGame.Current.PlayerName);
		Assert.True(GameSession.LoadAutosave(out _));
		Assert.Equal("Renat", StarCafeGame.Current.PlayerName);
	}

	[Fact]
	public void OldSaves_WithoutAName_StillLoad()
	{
		const string json = "{ \"Version\": 1, \"Day\": 1 }";
		Assert.True(SaveSerializer.TryRead(json, out SaveData read, out _));
		Assert.Null(read.PlayerName);
		HeroName.Import(read.PlayerName);
		Assert.False(HeroName.HasName);
	}
}
