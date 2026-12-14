using System.Linq;
using Xunit;

public class HaggleTests
{
	public HaggleTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
		Haggle.Reload();
	}

	private static Haggle Play(params string[] tactics)
	{
		Haggle haggle = StarCafeGame.Current.StartHaggle();
		foreach (string id in tactics)
		{
			Assert.NotNull(haggle.Choose(id));
		}
		return haggle;
	}

	[Fact]
	public void TheFile_LoadsWithThreeTactics_AndAllTexts()
	{
		Assert.Empty(Haggle.Problems);
		Haggle haggle = new Haggle();
		Assert.Equal(new[] { "maengel", "freundlich", "gehen" }, haggle.Tactics.Select(t => t.Id));
		Assert.All(haggle.Tactics, t =>
		{
			Assert.False(string.IsNullOrWhiteSpace(t.Hero));
			Assert.False(string.IsNullOrWhiteSpace(t.Hint));
			Assert.Equal(3, t.Replies.Count);
			Assert.Equal(3, t.Floki.Count);
		});
		Assert.Equal(310, haggle.Price);
		Assert.Equal(20, haggle.CreditsAfter);
	}

	[Fact]
	public void BeingFriendlyFirst_MakesTheBluffWork_AndGivesTheBestPrice()
	{
		Haggle haggle = StarCafeGame.Current.StartHaggle();
		Assert.Equal(1, haggle.Annoyance);

		HaggleTurn friendly = haggle.Choose("freundlich");
		Assert.Equal(-10, friendly.Change);
		Assert.Equal(0, haggle.Annoyance);
		Assert.Equal("gierig", friendly.DealerMood);

		HaggleTurn bluff = haggle.Choose("gehen");
		Assert.True(bluff.Worked);
		Assert.Equal(-45, bluff.Change);

		HaggleTurn flaws = haggle.Choose("maengel");
		Assert.True(flaws.Done);
		Assert.True(haggle.Done);
		Assert.Equal(haggle.FloorPrice, haggle.Price);
		Assert.Equal(90, haggle.CreditsAfter);
		Assert.Equal(2, haggle.Outcome);
		Assert.Null(haggle.Choose("maengel"));
	}

	[Fact]
	public void BluffingAnAnnoyedDealer_MakesItDearer_ButNeverAboveTheFirstPrice()
	{
		Haggle haggle = Play("gehen", "gehen", "gehen");
		Assert.All(haggle.Turns, t => Assert.False(t.Worked));
		Assert.Equal(haggle.StartPrice, haggle.Price);
		Assert.Equal(20, haggle.CreditsAfter);
		Assert.Equal(0, haggle.Outcome);
		Assert.False(string.IsNullOrWhiteSpace(haggle.Turns[0].FlokiLine));
		Assert.NotEqual(haggle.Turns[0].DealerLine, haggle.Turns[1].DealerLine);
	}

	[Fact]
	public void PointingOutFlaws_WearsOff_WhenHeStopsListening()
	{
		Haggle haggle = Play("maengel", "maengel", "maengel");
		Assert.Equal(new[] { -20, -10, -10 }, haggle.Turns.Select(t => t.Change));
		Assert.Equal(270, haggle.Price);
		Assert.Equal("genervt", haggle.DealerMood);
	}

	[Fact]
	public void TheDeal_SetsTheStartCredits_AndIsRemembered()
	{
		Assert.Equal(PlayerState.StartCredits, StarCafeGame.Current.Credits);
		Haggle haggle = Play("freundlich", "gehen", "freundlich");
		StarCafeGame.Current.ApplyHaggle(haggle);
		Assert.Equal(haggle.CreditsAfter, StarCafeGame.Current.Credits);
		Assert.Contains(StarCafeGame.Current.Deeds, d => d.Kind == "vorgeschichte" && d.Text.Contains("Thessk"));

		// An unfinished haggle changes nothing.
		GameSession.NewGame();
		StarCafeGame.Current.ApplyHaggle(Play("freundlich"));
		Assert.Equal(PlayerState.StartCredits, StarCafeGame.Current.Credits);
	}

	[Fact]
	public void EveryPath_StaysBetweenTwentyAndNinetyCredits()
	{
		string[] ids = { "maengel", "freundlich", "gehen" };
		foreach (string a in ids)
		foreach (string b in ids)
		foreach (string c in ids)
		{
			Haggle haggle = Play(a, b, c);
			Assert.InRange(haggle.CreditsAfter, 20, 90);
			Assert.False(string.IsNullOrWhiteSpace(haggle.DealLine));
			Assert.False(string.IsNullOrWhiteSpace(haggle.FlokiDealLine));
		}
	}
}
