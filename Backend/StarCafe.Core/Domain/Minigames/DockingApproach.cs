using System;
using System.Collections.Generic;

namespace StarCafe.Core.Domain.Minigames;

/// <summary>
/// A ship that wants to dock. <see cref="Mass"/> makes it slower to answer the thrusters, <see cref="Drift"/> is how hard
/// the currents at the crossing push it sideways (m/s²), <see cref="RollDrift"/> how much it wants to roll (°/s²).
/// </summary>
public sealed record DockingShip(string Name, string Look, double Mass, double Drift, double RollDrift, double StartRange);

/// <summary>What happened in one step of <see cref="DockingApproach.Update"/>.</summary>
[Flags]
public enum DockingEvent
{
	None = 0,

	/// <summary>The collar touched the port well aligned: the clamps close.</summary>
	Docked = 1,

	/// <summary>The collar touched the port misaligned: the ship bounces off and backs away. No damage.</summary>
	Bounced = 2,

	/// <summary>The clamps are closed and the next ship of the convoy starts its approach.</summary>
	NextShip = 4,

	/// <summary>The last ship is docked.</summary>
	AllDocked = 8,
}

/// <summary>What keeps the ship from docking right now (for the hints in the window).</summary>
public enum DockingProblem { None, Offset, Roll, Sliding }

/// <summary>
/// Rules of the mini-game "Andocken": guide the ships of a convoy to the airlock of the Kupferlerche. The ship comes closer
/// on its own (slower near the port; <c>hold</c> stops it in place) – the player only steers it sideways and up/down with the
/// manoeuvring thrusters and turns its roll until the docking collar sits on the port. The currents at the crossing push it a
/// little. Touching the port misaligned makes it bounce back (no damage) and try again. No timer: stars by the bounces.
/// The camera looks out of the airlock: X is right, Y is up, Range is the distance to the port. No Godot here; the frontend
/// (<c>Scripts/Minigames/DockingGame.cs</c>) draws the view and passes on the keys.
/// </summary>
public sealed class DockingApproach
{
	/// <summary>Sideways acceleration of the thrusters at full thrust for a ship of mass 1 (m/s²).</summary>
	public const double ThrustAccel = 1.4;

	/// <summary>Roll acceleration at full thrust for a ship of mass 1 (°/s²).</summary>
	public const double RollAccel = 40.0;

	/// <summary>How quickly the stabiliser calms a motion when its thrusters are not used (per second).</summary>
	public const double Settle = 0.7;

	/// <summary>Largest offset of the collar from the port centre that still docks (m).</summary>
	public const double Tolerance = 0.6;

	/// <summary>Largest roll that still docks (°).</summary>
	public const double RollTolerance = 7.0;

	/// <summary>Largest sideways speed at contact that still docks (m/s).</summary>
	public const double SlideTolerance = 0.45;

	/// <summary>Where a ship waits after it bounced off (m).</summary>
	public const double BounceRange = 14.0;

	/// <summary>Seconds the clamps take before the next ship starts.</summary>
	public const double LatchTime = 2.2;

	/// <summary>The convoy of the Weitwanderer: a quick little shuttle, a heavy freighter, the eldest's old ship that likes to roll.</summary>
	public static readonly IReadOnlyList<DockingShip> Convoy = new[]
	{
		new DockingShip("Wanderkind", "shuttle", Mass: 0.8, Drift: 0.18, RollDrift: 0.0, StartRange: 30),
		new DockingShip("Lastträger", "freighter", Mass: 1.7, Drift: 0.26, RollDrift: 0.0, StartRange: 42),
		new DockingShip("Alte Sorge", "elder", Mass: 1.2, Drift: 0.2, RollDrift: 5.0, StartRange: 38),
	};

	private readonly IReadOnlyList<DockingShip> _ships;

	private readonly IRandom _random;

	private double _driftPhase;

	private double _latch;

	public DockingApproach(IRandom random, IReadOnlyList<DockingShip> ships = null)
	{
		_random = random;
		_ships = ships ?? Convoy;
		if (_ships.Count == 0)
		{
			throw new ArgumentException("At least one ship.", nameof(ships));
		}
		Begin(0);
	}

	public IReadOnlyList<DockingShip> Ships => _ships;

	/// <summary>Index of the ship approaching now (equals the number of docked ships).</summary>
	public int ShipIndex { get; private set; }

	public DockingShip Ship => _ships[Math.Min(ShipIndex, _ships.Count - 1)];

	/// <summary>Sideways offset of the collar from the port centre (m, right is positive).</summary>
	public double OffsetX { get; private set; }

	/// <summary>Up/down offset of the collar from the port centre (m, up is positive).</summary>
	public double OffsetY { get; private set; }

	public double VelocityX { get; private set; }

	public double VelocityY { get; private set; }

	/// <summary>Roll of the ship against the port (°, −180–180, clockwise positive).</summary>
	public double Roll { get; private set; }

	public double RollRate { get; private set; }

	/// <summary>Distance of the collar to the port (m).</summary>
	public double Range { get; private set; }

	/// <summary>How fast the ship comes closer (m/s).</summary>
	public double ClosingSpeed { get; private set; }

	/// <summary>The clamps are closing on the current ship (between <see cref="DockingEvent.Docked"/> and the next ship).</summary>
	public bool Latching => _latch > 0;

	public bool Done { get; private set; }

	public int Bounces { get; private set; }

	public double Elapsed { get; private set; }

	public double Offset => Math.Sqrt(OffsetX * OffsetX + OffsetY * OffsetY);

	public double SlideSpeed => Math.Sqrt(VelocityX * VelocityX + VelocityY * VelocityY);

	/// <summary>What would make the ship bounce if it touched the port now (the worst first).</summary>
	public DockingProblem Problem =>
		Offset > Tolerance ? DockingProblem.Offset
		: Math.Abs(Roll) > RollTolerance ? DockingProblem.Roll
		: SlideSpeed > SlideTolerance ? DockingProblem.Sliding
		: DockingProblem.None;

	/// <summary>0–1: how well the ship lines up (1 = everything inside the tolerances with room to spare).</summary>
	public double Alignment
	{
		get
		{
			double offset = Math.Max(0, 1 - Offset / (Tolerance * 4));
			double roll = Math.Max(0, 1 - Math.Abs(Roll) / (RollTolerance * 4));
			double slide = Math.Max(0, 1 - SlideSpeed / (SlideTolerance * 4));
			return offset * roll * slide;
		}
	}

	/// <summary>The speed the ship approaches with on its own at <paramref name="range"/>: brisk far out, slow near the port.</summary>
	public static double ApproachSpeed(double range) => Math.Clamp(0.6 + 0.16 * range, 0.6, 5.0);

	/// <summary>
	/// Runs the approach. <paramref name="thrustX"/>/<paramref name="thrustY"/>/<paramref name="roll"/>: the thrusters (−1–1),
	/// <paramref name="hold"/>: the ship stops where it is (to line up at leisure).
	/// </summary>
	public DockingEvent Update(double seconds, double thrustX, double thrustY, double roll, bool hold)
	{
		if (Done || seconds <= 0)
		{
			return DockingEvent.None;
		}
		Elapsed += seconds;
		if (Latching)
		{
			_latch -= seconds;
			if (_latch > 0)
			{
				return DockingEvent.None;
			}
			_latch = 0;
			Begin(ShipIndex + 1);
			return DockingEvent.NextShip;
		}
		thrustX = Math.Clamp(thrustX, -1, 1);
		thrustY = Math.Clamp(thrustY, -1, 1);
		roll = Math.Clamp(roll, -1, 1);
		DockingShip ship = Ship;
		// The currents at the crossing: a slow wandering push.
		double t = Elapsed + _driftPhase;
		double driftX = ship.Drift * Math.Cos(t * 0.41) * (0.6 + 0.4 * Math.Sin(t * 0.17));
		double driftY = ship.Drift * Math.Sin(t * 0.33 + 1.3) * (0.6 + 0.4 * Math.Cos(t * 0.23));
		double driftRoll = ship.RollDrift * Math.Sin(t * 0.5);
		VelocityX = Steer(VelocityX, thrustX * ThrustAccel / ship.Mass + driftX, thrustX, seconds);
		VelocityY = Steer(VelocityY, thrustY * ThrustAccel / ship.Mass + driftY, thrustY, seconds);
		RollRate = Steer(RollRate, roll * RollAccel / ship.Mass + driftRoll, roll, seconds);
		OffsetX += VelocityX * seconds;
		OffsetY += VelocityY * seconds;
		Roll = NormalizeRoll(Roll + RollRate * seconds);
		double target = hold ? 0 : ApproachSpeed(Range);
		ClosingSpeed += (target - ClosingSpeed) * Math.Min(1, seconds * 1.6);
		Range -= ClosingSpeed * seconds;
		if (Range > 0)
		{
			return DockingEvent.None;
		}
		return Contact();
	}

	private DockingEvent Contact()
	{
		if (Problem == DockingProblem.None)
		{
			Range = 0;
			ClosingSpeed = 0;
			VelocityX = VelocityY = RollRate = 0;
			if (ShipIndex + 1 >= _ships.Count)
			{
				ShipIndex = _ships.Count;
				Done = true;
				return DockingEvent.Docked | DockingEvent.AllDocked;
			}
			_latch = LatchTime;
			return DockingEvent.Docked;
		}
		// Bounce: the ship is pushed back and a little further off, then waits for the next try.
		Bounces++;
		Range = BounceRange;
		ClosingSpeed = 0;
		double away = Offset > 0.01 ? 0.25 / Offset : 0;
		VelocityX += OffsetX * away;
		VelocityY += OffsetY * away;
		RollRate += Math.Sign(Roll) * 4;
		return DockingEvent.Bounced;
	}

	/// <summary>1–3 stars: no bounce 3, one or two 2, more 1.</summary>
	public int Stars => !Done ? 0 : Bounces == 0 ? 3 : Bounces <= 2 ? 2 : 1;

	/// <summary>Velocity after a step: thrust and drift accelerate, the stabiliser calms an axis whose thrusters rest.</summary>
	private static double Steer(double velocity, double acceleration, double input, double seconds)
	{
		velocity += acceleration * seconds;
		if (Math.Abs(input) < 0.01)
		{
			velocity *= Math.Exp(-Settle * seconds);
		}
		return velocity;
	}

	private void Begin(int index)
	{
		ShipIndex = index;
		DockingShip ship = Ship;
		Range = ship.StartRange;
		ClosingSpeed = ApproachSpeed(Range);
		double angle = _random.NextDouble() * Math.PI * 2;
		double distance = 2.5 + _random.NextDouble() * 2.0;
		OffsetX = Math.Cos(angle) * distance;
		OffsetY = Math.Sin(angle) * distance;
		VelocityX = VelocityY = RollRate = 0;
		Roll = (_random.NextDouble() < 0.5 ? -1 : 1) * (15 + _random.NextDouble() * 20);
		_driftPhase = _random.NextDouble() * 100;
	}

	/// <summary>For tests: puts the current ship at a given spot, at rest.</summary>
	internal void Place(double offsetX, double offsetY, double roll, double range)
	{
		OffsetX = offsetX;
		OffsetY = offsetY;
		Roll = roll;
		Range = range;
		VelocityX = VelocityY = RollRate = 0;
	}

	public static double NormalizeRoll(double degrees)
	{
		double d = ((degrees + 180) % 360 + 360) % 360 - 180;
		return d;
	}
}
