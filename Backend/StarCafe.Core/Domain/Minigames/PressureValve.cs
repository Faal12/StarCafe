using System;

namespace StarCafe.Core.Domain.Minigames;

/// <summary>What happened in one step of the pressure valve (several at once are possible).</summary>
[Flags]
public enum ValveEvent
{
	None = 0,

	/// <summary>The player started to turn the valve open.</summary>
	Opened = 1,

	/// <summary>The player let go.</summary>
	Closed = 2,

	/// <summary>A surge is coming (<see cref="PressureValve.WarningTime"/> seconds ahead).</summary>
	SurgeWarning = 4,

	/// <summary>The surge hit: the pressure jumped by <see cref="PressureValve.SurgeJolt"/>.</summary>
	Surge = 8,

	/// <summary>Over <see cref="PressureValve.BurstAt"/>: steam burst, damage, part of the progress lost.</summary>
	Burst = 16,

	/// <summary>Enough time in the green zone: the generator runs.</summary>
	Completed = 32,

	TimedOut = 64,
}

/// <summary>
/// Rules of the mini-game "Druckventil" (generator repair): the pressure keeps rising in jolts. Holding the valve
/// opens it (not at once: the hand wheel needs a moment), which lets steam out. The needle must stay inside a slowly
/// wandering green zone for <see cref="Needed"/> seconds in total. Surges are announced shortly before they hit.
/// Over <see cref="BurstAt"/> bar the valve bursts: damage, pressure back to <see cref="ResetPressure"/>, a quarter
/// of the progress lost. No Godot here; the frontend (<c>Scripts/Minigames/PressureGame.cs</c>) only draws.
/// </summary>
public sealed class PressureValve
{
	public const double TimeLimit = 50.0;

	/// <summary>Seconds in the green zone to win.</summary>
	public const double Needed = 7.0;

	/// <summary>Height of the green zone in bar.</summary>
	public const float ZoneSize = 20f;

	public const float BurstAt = 100f, DangerFrom = 85f, MaxPressure = 110f, ResetPressure = 55f;

	/// <summary>Bar per second the fully open valve lets out.</summary>
	public const float VentRate = 46f;

	/// <summary>How fast the hand wheel opens and closes (share of fully open per second).</summary>
	public const float OpenSpeed = 7f, CloseSpeed = 5f;

	public const float SurgeJolt = 18f;

	public const double WarningTime = 0.9;

	/// <summary>Progress lost per second outside the zone (share of the time inside).</summary>
	public const double Decay = 0.25;

	public const float BurstDamage = 8f, TimeoutDamage = 10f;

	private readonly IRandom _random;

	private double _surgeIn = 4.0;

	private double _warning;

	private bool _holding;

	private double _inZone;

	public PressureValve(IRandom random)
	{
		_random = random ?? throw new ArgumentNullException(nameof(random));
	}

	/// <summary>Current pressure in bar (0 … <see cref="MaxPressure"/>).</summary>
	public float Pressure { get; private set; } = 40f;

	/// <summary>Lower edge of the green zone in bar (the zone is <see cref="ZoneSize"/> high).</summary>
	public float Zone { get; private set; } = 42f;

	/// <summary>How far the valve is open (0 … 1).</summary>
	public float Opening { get; private set; }

	/// <summary>Share of <see cref="Needed"/> already held in the zone (0 … 1).</summary>
	public double Progress => Math.Min(1.0, _inZone / Needed);

	public double TimeLeft { get; private set; } = TimeLimit;

	/// <summary>Game time since the start.</summary>
	public double Clock { get; private set; }

	/// <summary>A surge was announced and is about to hit.</summary>
	public bool SurgeWarning => _warning > 0;

	/// <summary>Seconds until the announced surge hits (0 without warning).</summary>
	public double SurgeIn => Math.Max(0, _warning);

	public bool InZone => Pressure >= Zone && Pressure <= Zone + ZoneSize;

	public bool Danger => Pressure >= DangerFrom;

	public int Bursts { get; private set; }

	public bool Done { get; private set; }

	public bool Won { get; private set; }

	/// <summary>1–3 stars: no burst and quick.</summary>
	public int Stars
	{
		get
		{
			if (!Won)
			{
				return 0;
			}
			double used = TimeLimit - TimeLeft;
			if (Bursts == 0 && used <= 20)
			{
				return 3;
			}
			return Bursts <= 1 && used <= 35 ? 2 : 1;
		}
	}

	/// <summary>One step of <paramref name="seconds"/>; <paramref name="holding"/> = the player holds the valve.</summary>
	public ValveEvent Update(double seconds, bool holding)
	{
		if (Done)
		{
			return ValveEvent.None;
		}
		ValveEvent events = ValveEvent.None;
		float dt = (float)seconds;
		if (holding && !_holding)
		{
			events |= ValveEvent.Opened;
		}
		else if (!holding && _holding)
		{
			events |= ValveEvent.Closed;
		}
		_holding = holding;
		Opening = holding ? Math.Min(1f, Opening + OpenSpeed * dt) : Math.Max(0f, Opening - CloseSpeed * dt);
		Clock += seconds;
		TimeLeft = Math.Max(0, TimeLeft - seconds);

		// The green zone wanders slowly.
		Zone = 42f + 14f * MathF.Sin((float)Clock * 0.45f);
		// Rising pressure with wobble; the valve lets it out.
		float rise = 15f + 9f * MathF.Sin((float)Clock * 1.7f) + (float)(_random.NextDouble() * 12.0 - 6.0);
		Pressure += (rise - VentRate * Opening) * dt;

		// Surges: a warning, then a jolt.
		_surgeIn -= seconds;
		if (_warning > 0)
		{
			_warning -= seconds;
			if (_warning <= 0)
			{
				Pressure += SurgeJolt;
				events |= ValveEvent.Surge;
			}
		}
		else if (_surgeIn <= 0)
		{
			_warning = WarningTime;
			_surgeIn = 4.0 + _random.NextDouble() * 3.0;
			events |= ValveEvent.SurgeWarning;
		}
		Pressure = Math.Clamp(Pressure, 0f, MaxPressure);

		_inZone = InZone ? _inZone + seconds : Math.Max(0, _inZone - seconds * Decay);
		if (Pressure >= BurstAt)
		{
			Bursts++;
			Pressure = ResetPressure;
			_inZone = Math.Max(0, _inZone - Needed * 0.25);
			events |= ValveEvent.Burst;
		}

		if (_inZone >= Needed)
		{
			Done = true;
			Won = true;
			events |= ValveEvent.Completed;
		}
		else if (TimeLeft <= 0)
		{
			Done = true;
			events |= ValveEvent.TimedOut;
		}
		return events;
	}
}
