using System.Linq;
using Xunit;

/// <summary>Phase 5: pickpocketing guests and the "Erwischt!" conversation.</summary>
public class PickpocketTests
{
	public PickpocketTests()
	{
		_ = TestWorld.Platform;
		GameSession.NewGame();
	}

	private static (GuestSimulation Simulation, GuestModel Guest) SeatedGuest()
	{
		GuestSimulation simulation = new GuestSimulation { SeatCount = 3, FirstGuestDelay = 1e9, SpawnDelayMin = 1e9, SpawnDelayMax = 1e9 };
		simulation.StartShift();
		GuestModel guest = simulation.Spawn();
		Assert.NotNull(guest);
		simulation.Seated(guest);
		return (simulation, guest);
	}

	/// <summary>Runs the attempt: holds the key only while <paramref name="hold"/> says so, at most 30 s game time.</summary>
	private static void Run(GuestSimulation simulation, PickpocketAttempt attempt, System.Func<PickpocketAttempt, bool> hold)
	{
		for (int i = 0; i < 600 && !attempt.Done; i++)
		{
			simulation.UpdatePickpocket(attempt, 0.05, hold(attempt));
		}
	}

	[Fact]
	public void PatientThiefGetsTheLoot()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		int creditsBefore = PlayerState.Credits;
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, witnesses: 0, watchNearby: false);
		Assert.NotNull(attempt);

		// Only reach in while the guest is calm, let go when they turn around.
		Run(simulation, attempt, a => a.Phase == PickpocketPhase.Calm);

		Assert.NotNull(attempt.Result);
		Assert.True(attempt.Result.Success);
		Assert.Equal(creditsBefore + attempt.Result.Credits, PlayerState.Credits);
		Assert.True(guest.Robbed);
		Assert.False(simulation.CanPickpocket(guest)); // once per guest
		Deed deed = PlayerState.Deeds.Last();
		Assert.Equal("diebstahl", deed.Kind);
		Assert.Contains("taschendiebstahl", deed.Tags);
		Assert.Contains("unbemerkt", deed.Tags);
		Assert.False(deed.Witnessed);
	}

	[Fact]
	public void GreedyThiefIsCaughtAndWanted()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		int wantedBefore = MemoryService.Wanted;
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, witnesses: 2, watchNearby: true);

		// Never lets go: sooner or later the guest looks right at the hand.
		Run(simulation, attempt, _ => true);

		Assert.NotNull(attempt.Result);
		Assert.False(attempt.Result.Success);
		Assert.Equal(wantedBefore + 15, MemoryService.Wanted);
		Assert.True(guest.Suspicious);
		GameEventDef caught = attempt.Result.CaughtEvent;
		Assert.NotNull(caught);
		Assert.Equal("erwischt", caught.Id);
		Assert.False(caught.Template);
		Assert.Equal(guest.DisplayName, caught.Speaker.Name);
		Assert.DoesNotContain("{gast}", caught.Title + caught.Text + caught.Opening + string.Join("", caught.Outcomes.Select(o => o.Label + o.Result)));
		Deed deed = PlayerState.Deeds.Last();
		Assert.Contains("erwischt", deed.Tags);
		Assert.True(deed.Witnessed);
	}

	[Fact]
	public void NeverLettingGoIsAlwaysCaughtEvenWithoutWitnesses()
	{
		// Balance: the grip takes longer than the longest calm phase, so greed always meets a glance.
		for (int i = 0; i < 40; i++)
		{
			(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
			PickpocketAttempt attempt = simulation.BeginPickpocket(guest, witnesses: 0, watchNearby: false);
			Run(simulation, attempt, _ => true);
			Assert.False(attempt.Result.Success, $"Versuch {i}: gierig, aber nicht erwischt");
		}
	}

	[Fact]
	public void CaughtGuestLeavesUnlessTalkedOut()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
		Run(simulation, attempt, _ => true);
		simulation.OnEventResolved(attempt.Result.CaughtEvent, "rausgeredet");
		Assert.Contains(guest, simulation.Guests);
		Assert.False(simulation.CanPickpocket(guest)); // stays, but keeps a hand on the pocket

		GuestModel second = simulation.Spawn();
		simulation.Seated(second);
		PickpocketAttempt again = simulation.BeginPickpocket(second, 0, false);
		Run(simulation, again, _ => true);
		simulation.OnEventResolved(again.Result.CaughtEvent, "angezeigt");
		Assert.DoesNotContain(second, simulation.Guests);
	}

	[Fact]
	public void LettingGoCoolsTheGuestDown()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
		simulation.UpdatePickpocket(attempt, 0.5, holding: true);
		double suspicion = attempt.Suspicion;
		Assert.True(suspicion > 0);
		simulation.UpdatePickpocket(attempt, 0.5, holding: false);
		Assert.True(attempt.Suspicion < suspicion);
		simulation.AbortPickpocket(attempt);
		Assert.True(attempt.Done);
		Assert.Null(attempt.Result);
		Assert.True(simulation.CanPickpocket(guest)); // an aborted try costs nothing
	}

	[Fact]
	public void CaughtTemplateIsNeverPickedAtRandom()
	{
		GameEventDef template = EventLibrary.Events.Single(e => e.Id == "erwischt");
		Assert.True(template.Template);
		Assert.False(EventService.IsEligible(template, ignoreCooldown: true));
		for (int i = 0; i < 200; i++)
		{
			Assert.NotEqual("erwischt", EventService.Pick(ignoreCooldown: true)?.Id);
		}
	}
}
