using System;

namespace StarCafe.Core.Domain.Events;

/// <summary>How often events come. All times are seconds of calm play (see <see cref="EventScheduler"/>).</summary>
public sealed class EventPacing
{
	/// <summary>The first event of a shift comes no earlier than this after the shift began …</summary>
	public double FirstDelayMin { get; set; } = 60;

	/// <summary>… and no later than this.</summary>
	public double FirstDelayMax { get; set; } = 90;

	/// <summary>Between two events: at least this long …</summary>
	public double BetweenMin { get; set; } = 120;

	/// <summary>… and at most this long.</summary>
	public double BetweenMax { get; set; } = 180;

	/// <summary>After the player was busy (dialogue, bar, menu, task, brawl, other deck) nothing happens for this long.</summary>
	public double GraceAfterBusy { get; set; } = 15;
}

/// <summary>
/// Decides WHEN an event comes. The rules, so that events never bombard the player:
/// <list type="number">
/// <item>A shift has a budget of events (from the "Konflikte" setting, +1 in a conjunction). When it is used up, nothing more comes.</item>
/// <item>The clock only runs while the player is free. While something else is going on (event window, dialogue, bar, menu,
///   task, brawl, below deck, in the lift) it stands still, so no event is "waiting" for the moment the player is free.</item>
/// <item>The first event comes 60–90 s of calm play after the shift began, every further one 120–180 s after the previous one.</item>
/// <item>After the player was busy there is a pause of 15 s before the clock runs on.</item>
/// <item>Never more than one event at a time: a new one only comes when the previous window is closed (that is "busy").</item>
/// </list>
/// Which event it is, is decided by <see cref="EventService"/>; how it is shown, by the frontend.
/// </summary>
public sealed class EventScheduler
{
	private double _grace;

	private bool _wasBusy;

	public EventPacing Pacing { get; } = new EventPacing();

	/// <summary>Events still to come in this shift.</summary>
	public int Remaining { get; private set; }

	/// <summary>Seconds of calm play until the next event.</summary>
	public double Countdown { get; private set; }

	/// <summary>A new shift: <paramref name="events"/> events are planned.</summary>
	public void StartShift(int events)
	{
		Remaining = Math.Max(0, events);
		Countdown = Between(Pacing.FirstDelayMin, Pacing.FirstDelayMax);
		_grace = 0;
		_wasBusy = false;
	}

	/// <summary>Advances time. Returns true when an event should be shown now (once per event).</summary>
	public bool Update(double delta, bool busy)
	{
		if (Remaining <= 0)
		{
			return false;
		}
		if (busy)
		{
			_wasBusy = true;
			return false;
		}
		if (_wasBusy)
		{
			_wasBusy = false;
			_grace = Pacing.GraceAfterBusy;
		}
		if (_grace > 0)
		{
			_grace -= delta;
			return false;
		}
		Countdown -= delta;
		if (Countdown > 0)
		{
			return false;
		}
		Remaining--;
		Countdown = Between(Pacing.BetweenMin, Pacing.BetweenMax);
		return true;
	}

	/// <summary>No event could be picked for the one just handed out: give it back and try again after a while.</summary>
	public void GiveBack(double retryAfter = 30)
	{
		Remaining++;
		Countdown = retryAfter;
	}

	private static double Between(double min, double max) => min + (max - min) * GamePlatform.Random.NextDouble();
}
