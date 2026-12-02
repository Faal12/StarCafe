using System;
using System.Collections.Generic;

namespace StarCafe.Core.Domain.Minigames;

/// <summary>A broadcaster on the dial (not the signal being searched for).</summary>
public sealed record RadioStation(string Name, double Frequency);

/// <summary>
/// Rules of the mini-game "Funkpeilung": find a signal with the radio behind the bar. Tune the frequency until the
/// noise turns into the signal's rhythm (<see cref="Clarity"/>), turn the directional antenna towards the strongest
/// reception (<see cref="Strength"/>), then hold the bearing steady for <see cref="LockTime"/> seconds. The signal drifts
/// a little in frequency, so the dial wants a light touch now and then. No timer and no damage: rated by the time taken.
/// No Godot here; the frontend (<c>Scripts/Minigames/RadioGame.cs</c>) draws the set and passes on the knobs.
/// </summary>
public sealed class RadioFix
{
	public const double MinFrequency = 100.0, MaxFrequency = 140.0;

	/// <summary>How sharply the signal sits on the dial (Gaussian width in dial units).</summary>
	public const double Tuning = 0.55;

	/// <summary>Seconds the bearing must be held with a strong signal.</summary>
	public const double LockTime = 1.6;

	/// <summary>Strength needed to hold the bearing.</summary>
	public const double LockThreshold = 0.8;

	/// <summary>How far the frequency of the signal wanders (dial units).</summary>
	public const double Drift = 0.18;

	/// <summary>The broadcasters of the Galactic Radio, for orientation on the dial.</summary>
	public static readonly IReadOnlyList<RadioStation> Stations = new[]
	{
		new RadioStation("Reichssender", 108.4),
		new RadioStation("Piratensender", 121.7),
		new RadioStation("Knotensender", 133.0),
	};

	private readonly double _baseFrequency;

	private readonly double _driftPhase;

	public RadioFix(IRandom random, double? targetBearing = null)
	{
		// Somewhere between the broadcasters, never right on one.
		do
		{
			_baseFrequency = MinFrequency + 3.0 + random.NextDouble() * (MaxFrequency - MinFrequency - 6.0);
		}
		while (StationNear(_baseFrequency, 2.0) != null);
		TargetBearing = targetBearing ?? random.NextDouble() * 360.0;
		_driftPhase = random.NextDouble() * Math.PI * 2;
		Frequency = Math.Abs(_baseFrequency - 110.0) < 6 ? 128.0 : 110.0; // start away from the signal
		Bearing = Normalize(TargetBearing + 150.0 + random.NextDouble() * 60.0);
	}

	/// <summary>Where the dial stands.</summary>
	public double Frequency { get; private set; }

	/// <summary>Where the antenna points (degrees, 0 = bow, clockwise).</summary>
	public double Bearing { get; private set; }

	/// <summary>Where the signal comes from (degrees).</summary>
	public double TargetBearing { get; }

	/// <summary>The signal's frequency right now (it drifts slowly).</summary>
	public double TargetFrequency => _baseFrequency + Drift * Math.Sin(Elapsed * 0.35 + _driftPhase);

	public double Elapsed { get; private set; }

	/// <summary>0–1: how clearly the signal comes through the noise (tuning only).</summary>
	public double Clarity
	{
		get
		{
			double off = (Frequency - TargetFrequency) / Tuning;
			return Math.Exp(-0.5 * off * off);
		}
	}

	/// <summary>0–1: how well the antenna points at the signal (a quarter of the signal comes in from any side).</summary>
	public double Beam
	{
		get
		{
			double off = AngleBetween(Bearing, TargetBearing) * Math.PI / 180.0;
			return 0.25 + 0.75 * Math.Pow((1 + Math.Cos(off)) / 2, 6);
		}
	}

	/// <summary>0–1: received signal strength (tuning × antenna).</summary>
	public double Strength => Clarity * Beam;

	/// <summary>0–1: how long the bearing has been held steady (1 = fixed).</summary>
	public double Lock { get; private set; }

	public bool Fixed { get; private set; }

	/// <summary>The broadcaster the dial stands on, if any (within ±0.5).</summary>
	public RadioStation Station => StationNear(Frequency, 0.5);

	/// <summary>Turns the frequency dial by <paramref name="delta"/> dial units (clamped to the band).</summary>
	public void Tune(double delta)
	{
		if (!Fixed)
		{
			Frequency = Math.Clamp(Frequency + delta, MinFrequency, MaxFrequency);
		}
	}

	/// <summary>Turns the antenna by <paramref name="degrees"/>.</summary>
	public void Rotate(double degrees)
	{
		if (!Fixed)
		{
			Bearing = Normalize(Bearing + degrees);
		}
	}

	/// <summary>Runs the clock. <paramref name="holding"/>: the player holds the bearing. True in the step it is fixed.</summary>
	public bool Update(double seconds, bool holding)
	{
		if (Fixed)
		{
			return false;
		}
		Elapsed += seconds;
		if (holding && Strength >= LockThreshold)
		{
			Lock = Math.Min(1.0, Lock + seconds / LockTime);
		}
		else
		{
			Lock = Math.Max(0.0, Lock - seconds * (holding ? 1.5 : 0.8));
		}
		if (Lock >= 1.0)
		{
			Fixed = true;
			return true;
		}
		return false;
	}

	/// <summary>1–3 stars by the time it took.</summary>
	public int Stars => !Fixed ? 0 : Elapsed <= 25 ? 3 : Elapsed <= 50 ? 2 : 1;

	/// <summary>Smallest angle between two bearings (0–180°).</summary>
	public static double AngleBetween(double a, double b)
	{
		double d = Math.Abs(Normalize(a) - Normalize(b));
		return d > 180 ? 360 - d : d;
	}

	public static double Normalize(double degrees) => ((degrees % 360) + 360) % 360;

	private static RadioStation StationNear(double frequency, double range)
	{
		foreach (RadioStation station in Stations)
		{
			if (Math.Abs(station.Frequency - frequency) <= range)
			{
				return station;
			}
		}
		return null;
	}
}
