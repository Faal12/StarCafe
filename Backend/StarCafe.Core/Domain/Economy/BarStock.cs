using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Money;

/// <summary>
/// The bottles behind the bar. Every bought ingredient (price &gt; 0, no stock item like Alienschleim) is kept in portions;
/// mixing uses them up. New bottles are bought on the <see cref="Market"/> and come with the night delivery
/// (or as express right away). Free things (Eiswasser) never run out.
/// </summary>
internal static class BarStock
{
	public const int PortionsPerBottle = 8;

	/// <summary>Bottles of every ingredient on the shelf in a new game.</summary>
	public const int StartBottles = 2;

	/// <summary>Shelf space per ingredient (bottles on the shelf plus those ordered).</summary>
	public const int MaxBottles = 6;

	/// <summary>A bottle counts as "running low" with this many portions or fewer left.</summary>
	public const int LowPortions = 3;

	private static readonly Dictionary<string, int> _portions = new Dictionary<string, int>();

	private static readonly List<Shipment> _shipments = new List<Shipment>();

	static BarStock()
	{
		// Like PlayerState: a tavern started without "new game" or "load" still has its start bottles.
		Reset();
	}

	/// <summary>Kept in portions (bought on the market)?</summary>
	public static bool IsStocked(IngredientDef ingredient) =>
		ingredient != null && ingredient.Price > 0 && string.IsNullOrEmpty(ingredient.RequiresItem);

	public static IEnumerable<IngredientDef> StockedIngredients => BarLibrary.Ingredients.Where(IsStocked);

	public static int Portions(string ingredientId) => _portions.TryGetValue(ingredientId ?? "", out int n) ? n : 0;

	/// <summary>Bottles ordered for the coming night (from all traders).</summary>
	public static int PendingBottles(string ingredientId) => _shipments.Where(s => s.Ingredient == ingredientId).Sum(s => s.Bottles);

	/// <summary>Everything on its way to the tavern.</summary>
	public static IReadOnlyList<Shipment> Shipments => _shipments;

	/// <summary>How many more bottles fit on the shelf (a started bottle counts as a whole one).</summary>
	public static int FreeShelf(string ingredientId)
	{
		int onShelf = (Portions(ingredientId) + PortionsPerBottle - 1) / PortionsPerBottle;
		return Math.Max(0, MaxBottles - onShelf - PendingBottles(ingredientId));
	}

	/// <summary>Uses one portion when a drink is finished. False if there was none.</summary>
	public static bool Take(string ingredientId)
	{
		int have = Portions(ingredientId);
		if (have <= 0)
		{
			return false;
		}
		_portions[ingredientId] = have - 1;
		return true;
	}

	public static void AddPortions(string ingredientId, int portions)
	{
		_portions[ingredientId] = Portions(ingredientId) + portions;
	}

	/// <summary>Bottles for the night delivery (same trader and good add up).</summary>
	public static void Ship(string ingredientId, int bottles, string traderId)
	{
		Shipment same = _shipments.FirstOrDefault(s => s.Ingredient == ingredientId && s.Trader == traderId);
		if (same != null)
		{
			same.Bottles += bottles;
			return;
		}
		_shipments.Add(new Shipment { Ingredient = ingredientId, Bottles = bottles, Trader = traderId });
	}

	/// <summary>All shipments of the night (the list is empty afterwards).</summary>
	public static List<Shipment> TakeShipments()
	{
		List<Shipment> all = _shipments.Where(s => s.Bottles > 0).ToList();
		_shipments.Clear();
		return all;
	}

	public static void Reset()
	{
		_portions.Clear();
		_shipments.Clear();
		foreach (IngredientDef ingredient in StockedIngredients)
		{
			_portions[ingredient.Id] = StartBottles * PortionsPerBottle;
		}
	}

	public static void Export(EconomySnapshot snapshot)
	{
		snapshot.Stock = new Dictionary<string, int>(_portions);
		snapshot.Shipments = _shipments.Select(s => new Shipment { Ingredient = s.Ingredient, Bottles = s.Bottles, Trader = s.Trader }).ToList();
		snapshot.Pending = new Dictionary<string, int>();
	}

	public static void Import(EconomySnapshot snapshot)
	{
		_portions.Clear();
		_shipments.Clear();
		foreach (IngredientDef ingredient in StockedIngredients)
		{
			// Bottles that came into the game after the save start at nothing – they can be ordered.
			_portions[ingredient.Id] = snapshot.Stock != null && snapshot.Stock.TryGetValue(ingredient.Id, out int n) ? Math.Max(0, n) : 0;
			// Saves from before the market: one supplier, no trader.
			if (snapshot.Pending != null && snapshot.Pending.TryGetValue(ingredient.Id, out int p) && p > 0)
			{
				Ship(ingredient.Id, p, "");
			}
		}
		foreach (Shipment shipment in snapshot.Shipments ?? new List<Shipment>())
		{
			if (shipment != null && shipment.Bottles > 0 && IsStocked(BarLibrary.Ingredient(shipment.Ingredient)))
			{
				Ship(shipment.Ingredient, shipment.Bottles, shipment.Trader ?? "");
			}
		}
	}
}
