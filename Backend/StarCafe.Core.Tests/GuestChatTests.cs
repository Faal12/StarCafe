using System.Linq;
using System.Threading.Tasks;
using Xunit;

/// <summary>Phase 5: small talk with guests (offline mode – keywords decide).</summary>
public class GuestChatTests
{
	public GuestChatTests()
	{
		_ = TestWorld.Platform;
		TestWorld.Platform.Variables.Values["STARCAFE_OFFLINE"] = "1";
		GameSession.NewGame();
	}

	/// <summary>A seated guest of a real faction whose order has a hint to ask about.</summary>
	private static (GuestSimulation Simulation, GuestModel Guest) SeatedGuest()
	{
		for (int i = 0; i < 400; i++)
		{
			GuestSimulation simulation = new GuestSimulation { SeatCount = 3, FirstGuestDelay = 1e9, SpawnDelayMin = 1e9, SpawnDelayMax = 1e9 };
			simulation.StartShift();
			GuestModel guest = simulation.Spawn();
			if (EventLibrary.TryFaction(guest.Faction, out _) && !string.IsNullOrWhiteSpace(guest.Order.Template.Hint))
			{
				simulation.Seated(guest);
				return (simulation, guest);
			}
		}
		throw new System.InvalidOperationException("kein passender Gast");
	}

	[Fact]
	public async Task FriendlyChatCalmsTheGuestAndPleasesTheFaction()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		EventLibrary.TryFaction(guest.Faction, out Faction faction);
		int standing = ReputationService.State.Get(faction);
		guest.Patience = guest.PatienceMax * 0.5;
		GuestChat chat = simulation.StartChat(guest);
		Assert.NotNull(chat);
		Assert.False(string.IsNullOrWhiteSpace(chat.Opening));

		GuestChatReply reply = await chat.SayAsync("Schön, dass du da bist! Prost!");
		Assert.Equal(1, reply.Mood);
		await chat.SayAsync("Gibt es Neuigkeiten?");
		GuestChatSummary summary = chat.Finish();

		Assert.True(summary.Mood > 0);
		Assert.True(guest.Patience > guest.PatienceMax * 0.5);
		Assert.Equal(standing + 1, ReputationService.State.Get(faction));
		Assert.Equal("geplaudert", PlayerState.Deeds.Last().Kind);
		Assert.Contains("gespraech:gut", PlayerState.Deeds.Last().Tags);
		Assert.False(simulation.CanChat(guest)); // once per guest
		Assert.Null(simulation.StartChat(guest));
	}

	[Fact]
	public async Task RudeChatCostsPatienceAndStanding()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		EventLibrary.TryFaction(guest.Faction, out Faction faction);
		int standing = ReputationService.State.Get(faction);
		double patience = guest.Patience;
		GuestChat chat = simulation.StartChat(guest);

		GuestChatReply reply = await chat.SayAsync("Beeil dich und verschwinde, du nervst.");
		Assert.Equal(-1, reply.Mood);
		chat.Finish();

		Assert.True(guest.Patience < patience);
		Assert.Equal(standing - 1, ReputationService.State.Get(faction));
	}

	[Fact]
	public async Task AskingAboutTheOrderRevealsTheHint()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		Assert.False(guest.Order.HintRevealed);
		GuestChat chat = simulation.StartChat(guest);

		GuestChatReply reply = await chat.SayAsync("Was möchtest du eigentlich trinken?");

		Assert.True(reply.RevealedHint);
		Assert.True(guest.Order.HintRevealed);
		Assert.Contains(guest.Order.Template.Hint, reply.Line);
	}

	[Fact]
	public async Task ChatEndsAfterThreeLines()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		GuestChat chat = simulation.StartChat(guest);
		for (int i = 0; i < GuestChat.MaxTurns; i++)
		{
			Assert.False(chat.IsOver);
			await chat.SayAsync("Hm.");
		}
		Assert.True(chat.IsOver);
		Assert.Equal("", (await chat.SayAsync("Noch was?")).Line);
		string first = chat.Finish().Text;
		Assert.False(string.IsNullOrEmpty(first));
		Assert.Equal("", chat.Finish().Text); // effects only once
	}
}
