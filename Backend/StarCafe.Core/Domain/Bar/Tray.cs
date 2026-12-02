using System;
using System.Linq;

namespace StarCafe.Core.Domain.Bar;

/// <summary>What happened on the tray in one step (several at once are possible).</summary>
[Flags]
public enum TrayEvent
{
	None = 0,

	/// <summary>The drinks start to wobble noticeably (glasses clink).</summary>
	Wobble = 1,

	/// <summary>Liquid reaches the rim: a short moment to calm it down before a drink is lost.</summary>
	Overflowing = 2,

	/// <summary>Calmed down in time while it was overflowing ("Gerade noch!").</summary>
	Saved = 4,

	/// <summary>Over the rim for too long: one drink is lost (call <see cref="Tray.SpillOne"/>).</summary>
	Spill = 8,
}

/// <summary>
/// Rules of the "Tablett" mini-game. The liquid on the tray is a damped spring in two directions: every sudden start,
/// stop or turn of the Wirt pushes it the other way, then it swings back and calms down. Walking evenly never sloshes,
/// walking carefully (Shift) is gentler, more drinks make the tray touchier, and stopping or turning in the rhythm of
/// the swing makes it worse – against the swing calms it. Short peaks over the rim are forgiven; only liquid that stays
/// over the rim for <see cref="SpillAfter"/> seconds spills a drink (lost, puddle for a week, remembered).
/// A drink carried without ever wobbling hard is marked as calm and earns a small extra tip when served.
/// The frontend only reports how the player's velocity changed and draws the tray.
/// </summary>
public sealed class Tray
{
	/// <summary>Slosh speed (rim units per second) per px/s of sudden velocity change.</summary>
	public double Impulse { get; set; } = 0.011;

	/// <summary>Swing frequency of the liquid in Hz.</summary>
	public double Frequency { get; set; } = 0.9;

	/// <summary>Damping ratio of the swing (0 = swings forever, 1 = no swing).</summary>
	public double Damping { get; set; } = 0.18;

	/// <summary>Extra touchiness per additional drink.</summary>
	public double PerDrink { get; set; } = 0.15;

	/// <summary>Careful walking (Shift) on top of the slower speed.</summary>
	public double CarefulFactor { get; set; } = 0.6;

	/// <summary>Seconds the liquid may stay over the rim before a drink spills.</summary>
	public double SpillAfter { get; set; } = 0.3;

	/// <summary>Wobbling above this marks the drinks as not carried calmly.</summary>
	public const double SteadyLimit = 0.55;

	/// <summary>Glasses start to clink above this.</summary>
	public const double WobbleAt = 0.6;

	/// <summary>Extra tip for a drink that was carried calmly.</summary>
	public const int SteadyBonus = 1;

	/// <summary>Data key on a drink item: "1" once it wobbled over <see cref="SteadyLimit"/>.</summary>
	public const string ShakenKey = "verschwappt";

	/// <summary>Where the liquid leans (x: right, y: down), 1 = at the rim.</summary>
	public double SloshX { get; private set; }

	public double SloshY { get; private set; }

	/// <summary>How far the liquid is out of rest (0 = calm, 1 = at the rim).</summary>
	public double Tilt => Math.Sqrt(SloshX * SloshX + SloshY * SloshY);

	/// <summary>Share of <see cref="SpillAfter"/> already spent over the rim (0..1): the "almost" moment.</summary>
	public double Overflow => SpillAfter <= 0 ? 0 : Math.Min(1.0, _over / SpillAfter);

	private double _velX, _velY;

	private double _over;

	private bool _wobbling;

	private int _spills;

	/// <summary>Number of drinks on the tray (in the inventory).</summary>
	public static int DrinkCount => PlayerState.Inventory.All().Count(s => s.Stack.ItemId == "getraenk");

	/// <summary>Nothing on the tray: calm again.</summary>
	public void Reset()
	{
		SloshX = SloshY = _velX = _velY = _over = 0;
		_wobbling = false;
	}

	/// <summary>
	/// One physics step. (<paramref name="dvx"/>, <paramref name="dvy"/>) is how much the player's velocity changed
	/// since the last step (px/s); walking evenly means 0.
	/// </summary>
	public TrayEvent Step(double dvx, double dvy, int drinks, bool careful, double delta)
	{
		if (drinks <= 0)
		{
			Reset();
			return TrayEvent.None;
		}
		TrayEvent events = TrayEvent.None;
		double factor = (1.0 + PerDrink * (drinks - 1)) * (careful ? CarefulFactor : 1.0);
		// The liquid lags behind: a push to the right sends it to the left.
		_velX -= dvx * Impulse * factor;
		_velY -= dvy * Impulse * factor;
		double omega = 2.0 * Math.PI * Frequency;
		double ax = -omega * omega * SloshX - 2.0 * Damping * omega * _velX;
		double ay = -omega * omega * SloshY - 2.0 * Damping * omega * _velY;
		_velX += ax * delta;
		_velY += ay * delta;
		SloshX += _velX * delta;
		SloshY += _velY * delta;

		double tilt = Tilt;
		if (tilt > SteadyLimit)
		{
			MarkShaken();
		}
		if (tilt > WobbleAt && !_wobbling)
		{
			_wobbling = true;
			events |= TrayEvent.Wobble;
		}
		else if (tilt < WobbleAt * 0.7)
		{
			_wobbling = false;
		}

		if (tilt >= 1.0)
		{
			if (_over <= 0)
			{
				events |= TrayEvent.Overflowing;
			}
			_over += delta;
			if (_over >= SpillAfter)
			{
				events |= TrayEvent.Spill;
			}
		}
		else if (_over > 0)
		{
			_over = Math.Max(0, _over - delta * 2.0);
			if (_over <= 0)
			{
				events |= TrayEvent.Saved;
			}
		}
		return events;
	}

	/// <summary>
	/// Loses the last drink, leaves a puddle at the given place for a week and remembers it. The rest of the liquid
	/// calms down a lot. Returns the spilled drink (null if there was none).
	/// </summary>
	public ItemStack SpillOne(double x, double y)
	{
		SloshX *= 0.3;
		SloshY *= 0.3;
		_velX *= 0.2;
		_velY *= 0.2;
		_over = 0;
		var drink = PlayerState.Inventory.All().LastOrDefault(s => s.Stack.ItemId == "getraenk");
		if (drink.Stack == null)
		{
			return null;
		}

		PlayerState.Inventory.TakeSlot(drink.Slot);
		_spills++;
		int week = GameSession.Clock.Week;
		WorldService.State.Apply(new WorldEffectDef
		{
			Type = "prop",
			Id = $"pfuetze_{week}_{_spills}_{GamePlatform.Random.Range(0, 9999)}",
			Label = "Pfütze",
			X = (float)x,
			Y = (float)y,
			Color = "#7a5a3a",
			Scale = 0.55f,
			Weeks = 1,
			Appear = "pop"
		}, week);
		PlayerState.Record("verschuettet", $"{drink.Stack.DisplayName} verschüttet.", new[] { "rezept:" + (drink.Stack.Get("recipe") ?? "") }, witnessed: true);
		return drink.Stack;
	}

	/// <summary>True if this drink was carried without wobbling hard (earns <see cref="SteadyBonus"/>).</summary>
	public static bool CarriedCalmly(ItemStack drink) => drink != null && drink.Get(ShakenKey) != "1";

	private static void MarkShaken()
	{
		foreach (var entry in PlayerState.Inventory.All())
		{
			if (entry.Stack.ItemId == "getraenk")
			{
				entry.Stack.Data[ShakenKey] = "1";
			}
		}
	}
}
