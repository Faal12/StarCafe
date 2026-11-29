using System;
using System.Linq;

namespace StarCafe.Core.Domain.Bar;

/// <summary>
/// Rules of the "Tablett" mini-game: while drinks are on the tray every sudden start, stop or turn adds sloshing,
/// walking evenly lets it calm down, walking carefully is gentler, and more drinks make the tray touchier.
/// Too much sloshing spills a drink: it is lost, a puddle stays on the floor for a week and the deed is remembered.
/// The frontend only reports how the player moved and draws the result.
/// </summary>
public sealed class Tray
{
	/// <summary>Sloshing per px/s of sudden speed change (any direction).</summary>
	public double Impulse { get; set; } = 0.0011;

	/// <summary>How fast the sloshing calms down when walking evenly (per second).</summary>
	public double Settle { get; set; } = 0.6;

	/// <summary>Extra wobble per additional drink.</summary>
	public double PerDrink { get; set; } = 0.22;

	/// <summary>0 = calm, 1 = the drink spills.</summary>
	public double Tilt { get; private set; }

	private int _spills;

	/// <summary>Number of drinks on the tray (in the inventory).</summary>
	public static int DrinkCount => PlayerState.Inventory.All().Count(s => s.Stack.ItemId == "getraenk");

	/// <summary>Nothing on the tray: calm again.</summary>
	public void Reset() => Tilt = 0;

	/// <summary>
	/// One physics step. <paramref name="velocityChange"/> is the length of the change of the player's velocity (px/s).
	/// Returns true if the tilt got too big (then call <see cref="SpillOne"/>).
	/// </summary>
	public bool Step(double velocityChange, int drinks, bool careful, double delta)
	{
		if (drinks <= 0)
		{
			Tilt = 0;
			return false;
		}

		double factor = (1.0 + PerDrink * (drinks - 1)) * (careful ? 0.5 : 1.0);
		if (velocityChange * velocityChange > 1.0)
		{
			Tilt += velocityChange * Impulse * factor;
		}

		Tilt = MoveToward(Tilt, 0, Settle * delta);
		return Tilt >= 1.0;
	}

	/// <summary>
	/// Loses the last drink, leaves a puddle at the given place for a week and remembers it.
	/// Returns the spilled drink (null if there was none).
	/// </summary>
	public ItemStack SpillOne(double x, double y)
	{
		Tilt = 0;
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

	private static double MoveToward(double from, double to, double maxDelta)
	{
		return Math.Abs(to - from) <= maxDelta ? to : from + Math.Sign(to - from) * maxDelta;
	}
}
