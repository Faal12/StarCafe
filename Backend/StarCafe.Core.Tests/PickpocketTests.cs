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

	/// <summary>Gathers time only while the guest is calm (lets go when they turn), until the pocket is open.</summary>
	private static void GatherCalmly(GuestSimulation simulation, PickpocketAttempt attempt, double until = PickpocketAttempt.MaxBank)
	{
		for (int i = 0; i < 600 && !attempt.Done && attempt.Stage == PickpocketStage.Gather; i++)
		{
			bool hold = attempt.Phase == PickpocketPhase.Calm && attempt.Bank < until;
			simulation.UpdatePickpocket(attempt, 0.05, hold);
		}
	}

	[Fact]
	public void PatientThiefGetsTheLoot()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		int creditsBefore = PlayerState.Credits;
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, witnesses: 0, watchNearby: false);
		Assert.NotNull(attempt);
		Assert.NotEmpty(attempt.Pocket);

		// Only reach in while the guest is calm, let go when they turn around: the pocket opens.
		GatherCalmly(simulation, attempt);
		Assert.Equal(PickpocketStage.Loot, attempt.Stage);
		Assert.True(attempt.Bank >= PickpocketAttempt.MinBank - 0.2);

		// Take the cheapest things while the time lasts comfortably, then leave.
		foreach (int index in Enumerable.Range(0, attempt.Pocket.Count).OrderBy(i => attempt.Pocket[i].Cost))
		{
			if (attempt.Bank - attempt.Pocket[index].Cost > 0.4)
			{
				Assert.True(simulation.TakeFromPocket(attempt, index));
			}
		}
		Assert.Contains(attempt.Pocket, s => s.Taken);
		simulation.LeavePocket(attempt);

		Assert.NotNull(attempt.Result);
		Assert.True(attempt.Result.Success);
		Assert.Equal(attempt.Pocket.Where(s => s.Taken).Sum(s => s.Credits), attempt.Result.Credits);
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
	public void LettingGoBeforeTheMarkKeepsThePocketClosed()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
		simulation.UpdatePickpocket(attempt, 0.5, holding: true);
		simulation.UpdatePickpocket(attempt, 0.05, holding: false);
		Assert.Equal(PickpocketStage.Gather, attempt.Stage);
		Assert.False(simulation.TakeFromPocket(attempt, 0)); // nothing to take yet
		Assert.True(attempt.Bank > 0); // the time gathered so far stays
	}

	[Fact]
	public void TakingTooMuchRunsOutOfTimeAndGetsYouCaught()
	{
		for (int i = 0; i < 30; i++)
		{
			(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
			PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
			// Just past the mark, then grab everything.
			GatherCalmly(simulation, attempt, until: PickpocketAttempt.MinBank + 0.1);
			if (attempt.Stage != PickpocketStage.Loot || attempt.Pocket.Sum(s => s.Cost) <= attempt.Bank + 0.1)
			{
				continue; // a poor guest with almost nothing in the pocket
			}
			for (int s = 0; s < attempt.Pocket.Count && !attempt.Done; s++)
			{
				simulation.TakeFromPocket(attempt, s);
			}
			Assert.NotNull(attempt.Result);
			Assert.False(attempt.Result.Success);
			Assert.NotNull(attempt.Result.CaughtEvent);
			Assert.True(guest.Suspicious);
			return;
		}
		Assert.Fail("No guest with a full enough pocket in 30 tries.");
	}

	[Fact]
	public void DawdlingInTheOpenPocketRunsOutOfTime()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
		GatherCalmly(simulation, attempt);
		Assert.Equal(PickpocketStage.Loot, attempt.Stage);
		Run(simulation, attempt, _ => false); // just waits with the hand in the pocket
		Assert.False(attempt.Result.Success);
	}

	[Fact]
	public void LeavingEmptyHandedChangesNothing()
	{
		(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
		int credits = PlayerState.Credits;
		PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
		GatherCalmly(simulation, attempt);
		simulation.LeavePocket(attempt);
		Assert.True(attempt.Result.Success);
		Assert.Equal(credits, PlayerState.Credits);
		Assert.False(guest.Robbed);
		Assert.True(simulation.CanPickpocket(guest));
	}

	[Fact]
	public void HiddenPocketsAreRevealedOnlyByTakingThem()
	{
		for (int i = 0; i < 40; i++)
		{
			(GuestSimulation simulation, GuestModel guest) = SeatedGuest();
			PickpocketAttempt attempt = simulation.BeginPickpocket(guest, 0, false);
			int hidden = attempt.Pocket.ToList().FindIndex(s => s.Hidden);
			if (hidden < 0)
			{
				continue;
			}
			GatherCalmly(simulation, attempt);
			Assert.True(simulation.TakeFromPocket(attempt, hidden));
			Assert.True(attempt.Pocket[hidden].Taken);
			Assert.False(simulation.TakeFromPocket(attempt, hidden)); // only once
			return;
		}
		Assert.Fail("No hidden pocket in 40 guests.");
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
