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
