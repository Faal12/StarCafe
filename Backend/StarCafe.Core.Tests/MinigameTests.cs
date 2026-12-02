using System;
using System.Collections.Generic;
using System.Linq;
using StarCafe.Core.Domain.Minigames;
using Xunit;

/// <summary>Rules of the generator mini-games: circuit board and pressure valve.</summary>
public class MinigameTests
{
	// ───────────── Schaltkreis ─────────────

	/// <summary>Turns every tile of the laid path into place (what a perfect player does).</summary>
	private static void SolveAlongPath(CircuitPuzzle puzzle)
	{
		foreach (Cell cell in puzzle.SolutionPath)
		{
			for (int i = 0; i < 4 && puzzle.Mask(cell.X, cell.Y) != puzzle.SolutionMask(cell.X, cell.Y); i++)
			{
				puzzle.Rotate(cell.X, cell.Y, clockwise: true);
			}
		}
	}

	[Fact]
	public void EveryBoardStartsUnsolvedAndIsSolvable()
	{
		for (int seed = 1; seed <= 200; seed++)
		{
			CircuitPuzzle puzzle = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(seed));
			Assert.False(puzzle.Solved);
			Assert.True(puzzle.Par >= 3);
			Assert.Equal(0, puzzle.Moves);
			SolveAlongPath(puzzle);
			Assert.True(puzzle.Solved, $"seed {seed}");
		}
	}

	[Fact]
	public void DamagedTilesAreOffThePathAndCannotTurn()
	{
		for (int seed = 1; seed <= 50; seed++)
		{
			CircuitPuzzle puzzle = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(seed));
			HashSet<Cell> path = puzzle.SolutionPath.ToHashSet();
			List<Cell> damaged = new List<Cell>();
			for (int x = 0; x < puzzle.Cols; x++)
			{
				for (int y = 0; y < puzzle.Rows; y++)
				{
					if (puzzle.IsDamaged(x, y))
					{
						damaged.Add(new Cell(x, y));
					}
				}
			}
			Assert.Equal(3, damaged.Count);
			foreach (Cell cell in damaged)
			{
				Assert.DoesNotContain(cell, path);
				int before = puzzle.Mask(cell.X, cell.Y);
				Assert.False(puzzle.Rotate(cell.X, cell.Y, true).Rotated);
				Assert.Equal(before, puzzle.Mask(cell.X, cell.Y));
			}
		}
	}

	[Fact]
	public void FourTurnsBringATileBack()
	{
		CircuitPuzzle puzzle = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(7));
		Cell cell = puzzle.SolutionPath[1];
		int before = puzzle.Mask(cell.X, cell.Y);
		for (int i = 0; i < 4; i++)
		{
			puzzle.Rotate(cell.X, cell.Y, clockwise: true);
		}
		Assert.Equal(before, puzzle.Mask(cell.X, cell.Y));
		puzzle.Rotate(cell.X, cell.Y, clockwise: true);
		puzzle.Rotate(cell.X, cell.Y, clockwise: false);
		Assert.Equal(before, puzzle.Mask(cell.X, cell.Y));
		Assert.Equal(6, puzzle.Moves);
	}

	[Fact]
	public void CurrentIntoADamagedTileSparks()
	{
		// Input → straight piece → damaged tile. Turning the straight piece away and back re-ignites the sparks.
		int[,] masks = { { CircuitPuzzle.W | CircuitPuzzle.E }, { CircuitPuzzle.W | CircuitPuzzle.E } };
		bool[,] damaged = { { false }, { true } };
		CircuitPuzzle puzzle = CircuitPuzzle.FromLayout(masks, damaged, 0, 0);
		Assert.Contains(new Cell(1, 0), puzzle.Sparking);
		Assert.True(puzzle.IsPowered(0, 0));

		CircuitMove away = puzzle.Rotate(0, 0, clockwise: true);
		Assert.Equal(0, away.NewSparks);
		Assert.Empty(puzzle.Sparking);
		Assert.False(puzzle.IsPowered(0, 0));

		CircuitMove back = puzzle.Rotate(0, 0, clockwise: false);
		Assert.Equal(1, back.NewSparks);
		Assert.Equal(1, puzzle.SparksHit);
		Assert.False(puzzle.Solved);
	}

	[Fact]
	public void PowerDepthFollowsTheCurrent()
	{
		int w = CircuitPuzzle.W, e = CircuitPuzzle.E;
		int[,] masks = { { w | e }, { w | e }, { w | e } };
		CircuitPuzzle puzzle = CircuitPuzzle.FromLayout(masks, new bool[3, 1], 0, 0);
		Assert.True(puzzle.Solved);
		Assert.Equal(0, puzzle.PowerDepth(0, 0));
		Assert.Equal(1, puzzle.PowerDepth(1, 0));
		Assert.Equal(2, puzzle.PowerDepth(2, 0));
	}

	[Fact]
	public void HintPointsAtAWrongTileAndCostsTime()
	{
		CircuitPuzzle puzzle = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(11));
		Cell? hint = puzzle.Hint();
		Assert.NotNull(hint);
		Assert.NotEqual(puzzle.SolutionMask(hint.Value.X, hint.Value.Y), puzzle.Mask(hint.Value.X, hint.Value.Y));
		Assert.Equal(CircuitPuzzle.TimeLimit - CircuitPuzzle.HintCost, puzzle.TimeLeft, 3);
		Assert.Equal(1, puzzle.HintsUsed);
	}

	[Fact]
	public void StarsRewardFewClicksWithoutHints()
	{
		CircuitPuzzle perfect = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(3));
		SolveAlongPath(perfect);
		Assert.Equal(3, perfect.Stars);

		CircuitPuzzle hinted = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(3));
		hinted.Hint();
		SolveAlongPath(hinted);
		Assert.True(hinted.Stars <= 2);
	}

	[Fact]
	public void TheClockRunsOutAndStopsTheBoard()
	{
		CircuitPuzzle puzzle = CircuitPuzzle.Generate(new InMemoryPlatform.SystemRandom(5));
		Assert.False(puzzle.Tick(30));
		Assert.True(puzzle.Tick(31));
		Assert.True(puzzle.TimedOut);
		Cell cell = puzzle.SolutionPath[0];
		Assert.False(puzzle.Rotate(cell.X, cell.Y, true).Rotated);
	}

	// ───────────── Siegel-Schloss ─────────────

	/// <summary>A perfect player: outermost ring first, always the shorter way.</summary>
	private static void SolveSeal(SealLock seal)
	{
		for (int guard = 0; guard < 100 && !seal.Solved; guard++)
		{
			int ring = seal.NextRing();
			int turn = seal.ShortestTurn(ring);
			seal.Turn(ring, clockwise: turn > 0);
		}
	}

	[Fact]
	public void EverySealStartsLockedAndOpensInParMoves()
	{
		for (int seed = 1; seed <= 200; seed++)
		{
			SealLock seal = SealLock.Generate(new InMemoryPlatform.SystemRandom(seed));
			Assert.False(seal.Solved);
			Assert.True(seal.Par >= 4, $"seed {seed}");
			SolveSeal(seal);
			Assert.True(seal.Solved, $"seed {seed}");
			Assert.Equal(seal.Par, seal.Moves);
			Assert.Equal(3, seal.Stars);
		}
	}

	[Fact]
	public void RingsAreGearedTogether()
	{
		SealLock seal = SealLock.FromPositions(0, 0, 0, 3);
		SealLockMove move = seal.Turn(0, clockwise: true);
		Assert.True(move.Turned);
		Assert.Equal(1, move.CoupledRing);
		Assert.Equal(1, seal.Position(0));
		Assert.Equal(SealLock.Steps - 1, seal.Position(1)); // the other way
		Assert.Equal(0, seal.Position(2));                  // only the next ring moves

		SealLockMove inner = seal.Turn(3, clockwise: true);
		Assert.Equal(-1, inner.CoupledRing);                // the innermost ring turns alone
		Assert.Equal(4, seal.Position(3));
	}

	[Fact]
	public void AFullTurnBringsARingBackAndTheLockKnowsWhenItIsOpen()
	{
		SealLock seal = SealLock.FromPositions(0, 0, 1);
		for (int i = 0; i < SealLock.Steps; i++)
		{
			seal.Turn(1, clockwise: true);
			seal.Turn(1, clockwise: false);
		}
		Assert.Equal(1, seal.Position(2));
		Assert.Equal(2, seal.NextRing());
		SealLockMove last = seal.Turn(2, clockwise: false);
		Assert.True(last.RingAligned);
		Assert.True(last.Solved);
		Assert.False(seal.Turn(0, true).Turned); // an open lock stays open
	}

	[Fact]
	public void WanderingAroundCostsStars()
	{
		SealLock seal = SealLock.FromPositions(2, 0, 0, 0);
		for (int i = 0; i < 6; i++)
		{
			seal.Turn(3, clockwise: true);
		}
		SolveSeal(seal);
		Assert.True(seal.Solved);
		Assert.True(seal.Stars < 3);
	}

	// ───────────── Funkpeilung ─────────────

	/// <summary>A sensible operator: tune by ear (towards a clearer signal), then turn the antenna, then hold.</summary>
	private static void OperateRadio(RadioFix radio, double seconds = 120)
	{
		const double dt = 1.0 / 30.0;
		double tuneStep = 0.25, turnStep = 6.0;
		for (double t = 0; t < seconds && !radio.Fixed; t += dt)
		{
			if (radio.Clarity < 0.9)
			{
				// Sweep the band until something comes through, then climb towards the clearer side.
				double before = radio.Clarity;
				radio.Tune(tuneStep);
				if (radio.Clarity < before && before > 0.05)
				{
					tuneStep = -tuneStep * 0.6;
				}
				if (radio.Frequency >= RadioFix.MaxFrequency || radio.Frequency <= RadioFix.MinFrequency)
				{
					tuneStep = -tuneStep;
				}
				if (Math.Abs(tuneStep) < 0.02)
				{
					tuneStep = 0.05 * Math.Sign(tuneStep);
				}
			}
			else if (radio.Beam < 0.97)
			{
				double before = radio.Beam;
				radio.Rotate(turnStep);
				if (radio.Beam < before && before > 0.3)
				{
					turnStep = -turnStep * 0.6;
				}
				if (Math.Abs(turnStep) < 0.5)
				{
					turnStep = 0.5 * Math.Sign(turnStep);
				}
			}
			radio.Update(dt, holding: radio.Strength >= RadioFix.LockThreshold);
		}
	}

	[Fact]
	public void TheSignalIsStrongestOnItsFrequencyAndBearing()
	{
		RadioFix radio = new RadioFix(new InMemoryPlatform.SystemRandom(4), targetBearing: 200);
		Assert.True(radio.Strength < 0.3); // starts off the signal
		radio.Tune(radio.TargetFrequency - radio.Frequency);
		Assert.True(radio.Clarity > 0.99);
		radio.Rotate(200 - radio.Bearing);
		Assert.True(radio.Strength > 0.99);
		radio.Rotate(90);
		Assert.True(radio.Strength < 0.5);
		Assert.Null(radio.Station);
	}

	[Fact]
	public void TheSignalNeverSitsOnABroadcaster()
	{
		for (int seed = 1; seed <= 100; seed++)
		{
			RadioFix radio = new RadioFix(new InMemoryPlatform.SystemRandom(seed));
			foreach (RadioStation station in RadioFix.Stations)
			{
				Assert.True(Math.Abs(station.Frequency - radio.TargetFrequency) > 1.5, $"seed {seed}");
			}
			Assert.InRange(radio.TargetFrequency, RadioFix.MinFrequency, RadioFix.MaxFrequency);
		}
	}

	[Fact]
	public void HoldingOnlyCountsWithAStrongSignal()
	{
		RadioFix radio = new RadioFix(new InMemoryPlatform.SystemRandom(8), targetBearing: 90);
		for (int i = 0; i < 120; i++)
		{
			Assert.False(radio.Update(1.0 / 30.0, holding: true)); // still noise
		}
		Assert.Equal(0, radio.Lock);
		radio.Tune(radio.TargetFrequency - radio.Frequency);
		radio.Rotate(90 - radio.Bearing);
		bool fixedNow = false;
		for (int i = 0; i < 60 && !fixedNow; i++)
		{
			fixedNow = radio.Update(1.0 / 30.0, holding: true);
		}
		Assert.True(fixedNow);
		Assert.True(radio.Fixed);
		double frequency = radio.Frequency;
		radio.Tune(5);
		Assert.Equal(frequency, radio.Frequency); // a fixed bearing stays
	}

	[Fact]
	public void ASensibleOperatorFindsEverySignal()
	{
		for (int seed = 1; seed <= 30; seed++)
		{
			RadioFix radio = new RadioFix(new InMemoryPlatform.SystemRandom(seed));
			OperateRadio(radio);
			Assert.True(radio.Fixed, $"seed {seed}");
			Assert.True(RadioFix.AngleBetween(radio.Bearing, radio.TargetBearing) < 25);
			Assert.True(radio.Stars >= 1);
		}
	}

	// ───────────── Andocken ─────────────

	/// <summary>A calm pilot: steers the collar onto the port, holds the ship while it is not lined up close to the port.</summary>
	private static DockingEvent Pilot(DockingApproach dock, double dt, bool patient = true)
	{
		double x = Math.Clamp(-(1.2 * dock.OffsetX + 2.2 * dock.VelocityX), -1, 1);
		double y = Math.Clamp(-(1.2 * dock.OffsetY + 2.2 * dock.VelocityY), -1, 1);
		double r = Math.Clamp(-(0.12 * dock.Roll + 0.3 * dock.RollRate), -1, 1);
		bool hold = patient && dock.Range < 6 && dock.Problem != DockingProblem.None;
		return dock.Update(dt, x, y, r, hold);
	}

	[Fact]
	public void ACalmPilotDocksTheWholeConvoyWithoutABounce()
	{
		for (int seed = 1; seed <= 30; seed++)
		{
			DockingApproach dock = new DockingApproach(new InMemoryPlatform.SystemRandom(seed));
			DockingEvent all = DockingEvent.None;
			for (int i = 0; i < 60 * 240 && !dock.Done; i++)
			{
				all |= Pilot(dock, 1.0 / 60.0);
			}
			Assert.True(dock.Done, $"seed {seed}");
			Assert.Equal(0, dock.Bounces);
			Assert.Equal(3, dock.Stars);
			Assert.True(all.HasFlag(DockingEvent.NextShip));
			Assert.True(all.HasFlag(DockingEvent.AllDocked));
			Assert.InRange(dock.Elapsed, 20, 150); // each ship takes a little while, but not forever
		}
	}

	[Fact]
	public void DoingNothingBouncesOffThePort()
	{
		DockingApproach dock = new DockingApproach(new InMemoryPlatform.SystemRandom(3));
		DockingEvent events = DockingEvent.None;
		for (int i = 0; i < 60 * 60 && !events.HasFlag(DockingEvent.Bounced); i++)
		{
			events = dock.Update(1.0 / 60.0, 0, 0, 0, hold: false);
		}
		Assert.True(events.HasFlag(DockingEvent.Bounced));
		Assert.Equal(1, dock.Bounces);
		Assert.Equal(DockingApproach.BounceRange, dock.Range, 3);
		Assert.Equal(0, dock.ShipIndex); // the same ship tries again
		Assert.False(dock.Done);
	}

	[Fact]
	public void HoldingStopsTheApproach()
	{
		DockingApproach dock = new DockingApproach(new InMemoryPlatform.SystemRandom(5));
		for (int i = 0; i < 60 * 4; i++)
		{
			dock.Update(1.0 / 60.0, 0, 0, 0, hold: true);
		}
		double range = dock.Range;
		for (int i = 0; i < 60 * 10; i++)
		{
			dock.Update(1.0 / 60.0, 0, 0, 0, hold: true);
		}
		Assert.True(dock.ClosingSpeed < 0.01);
		Assert.True(range - dock.Range < 0.05);
		Assert.True(dock.Range > 5);
	}

	[Fact]
	public void ContactNeedsOffsetRollAndSlideInsideTheTolerances()
	{
		DockingShip calm = new DockingShip("Test", "shuttle", 1, 0, 0, 20);
		// Lined up: docks.
		DockingApproach good = new DockingApproach(new InMemoryPlatform.SystemRandom(1), new[] { calm });
		good.Place(0.3, -0.2, 4, 0.5);
		DockingEvent events = Run(good);
		Assert.True(events.HasFlag(DockingEvent.Docked));
		Assert.True(good.Done);
		// Rolled too far: bounces.
		DockingApproach rolled = new DockingApproach(new InMemoryPlatform.SystemRandom(1), new[] { calm });
		rolled.Place(0, 0, DockingApproach.RollTolerance + 5, 0.5);
		Assert.Equal(DockingProblem.Roll, rolled.Problem);
		Assert.True(Run(rolled).HasFlag(DockingEvent.Bounced));
		// Off centre: bounces.
		DockingApproach off = new DockingApproach(new InMemoryPlatform.SystemRandom(1), new[] { calm });
		off.Place(DockingApproach.Tolerance + 0.3, 0, 0, 0.5);
		Assert.Equal(DockingProblem.Offset, off.Problem);
		Assert.True(Run(off).HasFlag(DockingEvent.Bounced));
		Assert.Equal(1, off.Bounces);

		static DockingEvent Run(DockingApproach dock)
		{
			DockingEvent all = DockingEvent.None;
			for (int i = 0; i < 60 * 5 && all == DockingEvent.None; i++)
			{
				all |= dock.Update(1.0 / 60.0, 0, 0, 0, hold: false);
			}
			return all;
		}
	}

	[Fact]
	public void TheClampsCloseBeforeTheNextShipComes()
	{
		DockingShip calm = new DockingShip("Test", "shuttle", 1, 0, 0, 20);
		DockingApproach dock = new DockingApproach(new InMemoryPlatform.SystemRandom(2), new[] { calm, calm });
		dock.Place(0, 0, 0, 0.2);
		DockingEvent events = DockingEvent.None;
		for (int i = 0; i < 60 && events == DockingEvent.None; i++)
		{
			events = dock.Update(1.0 / 60.0, 0, 0, 0, false);
		}
		Assert.Equal(DockingEvent.Docked, events);
		Assert.True(dock.Latching);
		double time = 0;
		events = DockingEvent.None;
		while (events == DockingEvent.None && time < 10)
		{
			events = dock.Update(1.0 / 60.0, 1, 1, 1, false); // thrusters do nothing while the clamps close
			time += 1.0 / 60.0;
			if (dock.Latching)
			{
				Assert.Equal(0, dock.Range);
			}
		}
		Assert.Equal(DockingEvent.NextShip, events);
		Assert.InRange(time, DockingApproach.LatchTime - 0.05, DockingApproach.LatchTime + 0.05);
		Assert.Equal(1, dock.ShipIndex);
		Assert.Equal(20, dock.Range, 1);
		Assert.False(dock.Done);
		Assert.Equal(0, dock.Stars); // not done yet
	}

	[Fact]
	public void HeavyShipsAnswerTheThrustersSlowerAndTheApproachSlowsNearThePort()
	{
		DockingShip light = new DockingShip("Leicht", "shuttle", 0.8, 0, 0, 30);
		DockingShip heavy = new DockingShip("Schwer", "freighter", 1.7, 0, 0, 30);
		DockingApproach a = new DockingApproach(new InMemoryPlatform.SystemRandom(4), new[] { light });
		DockingApproach b = new DockingApproach(new InMemoryPlatform.SystemRandom(4), new[] { heavy });
		a.Place(0, 0, 0, 30);
		b.Place(0, 0, 0, 30);
		a.Update(0.5, 1, 0, 0, true);
		b.Update(0.5, 1, 0, 0, true);
		Assert.True(a.VelocityX > b.VelocityX * 1.8);
		Assert.True(DockingApproach.ApproachSpeed(30) > DockingApproach.ApproachSpeed(10));
		Assert.True(DockingApproach.ApproachSpeed(10) > DockingApproach.ApproachSpeed(1));
		Assert.True(DockingApproach.ApproachSpeed(0) > 0);
	}

	[Fact]
	public void StarsCountTheBounces()
	{
		DockingShip calm = new DockingShip("Test", "shuttle", 1, 0, 0, 20);
		DockingApproach dock = new DockingApproach(new InMemoryPlatform.SystemRandom(6), new[] { calm });
		for (int bounce = 1; bounce <= 3; bounce++)
		{
			dock.Place(3, 0, 0, 0.2);
			for (int i = 0; i < 60 && dock.Bounces < bounce; i++)
			{
				dock.Update(1.0 / 60.0, 0, 0, 0, false);
			}
		}
		Assert.Equal(3, dock.Bounces);
		dock.Place(0, 0, 0, 0.2);
		for (int i = 0; i < 60 && !dock.Done; i++)
		{
			dock.Update(1.0 / 60.0, 0, 0, 0, false);
		}
		Assert.True(dock.Done);
		Assert.Equal(1, dock.Stars);
	}

	// ───────────── Druckventil ─────────────

	/// <summary>Runs the valve for at most the time limit with 60 steps per second.</summary>
	private static List<(double Time, ValveEvent Events)> Run(PressureValve valve, System.Func<PressureValve, bool> hold)
	{
		List<(double, ValveEvent)> log = new List<(double, ValveEvent)>();
		for (int i = 0; i < 60 * 60 && !valve.Done; i++)
		{
			ValveEvent events = valve.Update(1.0 / 60.0, hold(valve));
			if (events != ValveEvent.None)
			{
				log.Add((valve.Clock, events));
			}
		}
		return log;
	}

	[Fact]
	public void SkilledOperatorStabilisesThePressure()
	{
		for (int seed = 1; seed <= 20; seed++)
		{
			PressureValve valve = new PressureValve(new InMemoryPlatform.SystemRandom(seed));
			// Aim for the middle of the zone, open earlier when a surge is announced.
			Run(valve, v => v.Pressure > v.Zone + PressureValve.ZoneSize * (v.SurgeWarning ? 0.2f : 0.5f));
			Assert.True(valve.Won, $"seed {seed}");
			Assert.Equal(0, valve.Bursts);
			Assert.Equal(3, valve.Stars);
		}
	}

	[Fact]
	public void NeverOpeningEndsInASteamBurst()
	{
		PressureValve valve = new PressureValve(new InMemoryPlatform.SystemRandom(2));
		List<(double Time, ValveEvent Events)> log = Run(valve, _ => false);
		Assert.Contains(log, e => e.Events.HasFlag(ValveEvent.Burst));
		Assert.False(valve.Won);
		Assert.True(valve.Bursts >= 2);
	}

	[Fact]
	public void AlwaysOpenNeverWins()
	{
		PressureValve valve = new PressureValve(new InMemoryPlatform.SystemRandom(4));
		List<(double Time, ValveEvent Events)> log = Run(valve, _ => true);
		Assert.False(valve.Won);
		Assert.Equal(0f, valve.Pressure, 1);
		Assert.True(log[^1].Events.HasFlag(ValveEvent.TimedOut));
	}

	[Fact]
	public void SurgesAreAnnouncedBeforeTheyHit()
	{
		PressureValve valve = new PressureValve(new InMemoryPlatform.SystemRandom(9));
		List<(double Time, ValveEvent Events)> log = Run(valve, v => v.Pressure > 70f);
		List<double> warnings = log.Where(e => e.Events.HasFlag(ValveEvent.SurgeWarning)).Select(e => e.Time).ToList();
		List<double> surges = log.Where(e => e.Events.HasFlag(ValveEvent.Surge)).Select(e => e.Time).ToList();
		Assert.NotEmpty(surges);
		foreach (double surge in surges)
		{
			double warning = warnings.Last(w => w < surge);
			Assert.InRange(surge - warning, PressureValve.WarningTime - 0.05, PressureValve.WarningTime + 0.05);
		}
	}

	[Fact]
	public void TheValveOpensGradually()
	{
		PressureValve valve = new PressureValve(new InMemoryPlatform.SystemRandom(1));
		ValveEvent first = valve.Update(0.05, holding: true);
		Assert.True(first.HasFlag(ValveEvent.Opened));
		Assert.InRange(valve.Opening, 0.3f, 0.4f);
		valve.Update(0.2, holding: true);
		Assert.Equal(1f, valve.Opening);
		Assert.True(valve.Update(0.05, holding: false).HasFlag(ValveEvent.Closed));
	}
}
