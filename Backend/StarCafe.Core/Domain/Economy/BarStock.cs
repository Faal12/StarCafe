using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Money;

/// <summary>
/// The bottles behind the bar. Every bought ingredient (price &gt; 0, no stock item like Alienschleim) is kept in portions;
/// mixing uses them up. New bottles come from the supplier: normally with the night delivery at the end of the shift,
/// as express right away for a surcharge. Free things (Eiswasser) never run out.
/// </summary>
internal static class BarStock
{
	public const int PortionsPerBottle = 8;

	/// <summary>Bottles of every ingredient on the shelf in a new game.</summary>
	public const int StartBottles = 2;

	/// <summary>Shelf space per ingredient (bottles on the shelf plus those ordered).</summary>
	public const int MaxBottles = 6;

	/// <summary>Express costs half as much again.</summary>
	public const double ExpressSurcharge = 0.5;

	/// <summary>A bottle counts as "running low" with this many portions or fewer left.</summary>
	public const int LowPortions = 3;

	private static readonly Dictionary<string, int> _portions = new Dictionary<string, int>();

	private static readonly Dictionary<string, int> _pending = new Dictionary<string, int>();

	static BarStock()
	{
		// Like PlayerState: a tavern started without "new game" or "load" still has its start bottles.
		Reset();
	}

	/// <summary>Kept in portions (bought from the supplier)?</summary>
	public static bool IsStocked(IngredientDef ingredient) =>
		ingredient != null && ingredient.Price > 0 && string.IsNullOrEmpty(ingredient.RequiresItem);

	public static IEnumerable<IngredientDef> StockedIngredients => BarLibrary.Ingredients.Where(IsStocked);

	public static int Portions(string ingredientId) => _portions.TryGetValue(ingredientId ?? "", out int n) ? n : 0;

	public static int PendingBottles(string ingredientId) => _pending.TryGetValue(ingredientId ?? "", out int n) ? n : 0;

	/// <summary>How many more bottles fit on the shelf (a started bottle counts as a whole one).</summary>
	public static int FreeShelf(string ingredientId)
	{
		int onShelf = (Portions(ingredientId) + PortionsPerBottle - 1) / PortionsPerBottle;
		return Math.Max(0, MaxBottles - onShelf - PendingBottles(ingredientId));
	}

	/// <summary>Price of one bottle (portion price × portions, minus the cold-store discount; express +50 %).</summary>
	public static int BottlePrice(IngredientDef ingredient, bool express = false)
	{
		if (!IsStocked(ingredient))
		{
			return 0;
		}
		double price = ingredient.Price * PortionsPerBottle * (1.0 - TavernUpgrades.Bonus(UpgradeDef.EffectSupplier));
		if (express)
		{
			price *= 1.0 + ExpressSurcharge;
		}
		return Math.Max(1, (int)Math.Round(price, MidpointRounding.AwayFromZero));
	}

	/// <summary>Orders bottles. Paid at once (no buying on credit); express bottles are on the shelf right away.</summary>
	public static StockOrderResult Order(string ingredientId, int bottles, bool express)
	{
		IngredientDef ingredient = BarLibrary.Ingredient(ingredientId);
		if (!IsStocked(ingredient))
		{
			return new StockOrderResult(false, "Das führt der Lieferant nicht.", 0);
		}
		if (bottles <= 0)
		{
			return new StockOrderResult(false, "Wie viele Flaschen?", 0);
		}
		if (bottles > FreeShelf(ingredientId))
		{
			return new StockOrderResult(false, $"Kein Platz im Regal: höchstens {MaxBottles} Flaschen {ingredient.Name}.", 0);
		}
		int cost = BottlePrice(ingredient, express) * bottles;
		string what = bottles == 1 ? "1 Flasche " + ingredient.Name : $"{bottles} Flaschen {ingredient.Name}";
		if (!PlayerState.TrySpend(cost, (express ? "Expresslieferung: " : "Bestellung: ") + what, LedgerCategory.Einkauf))
		{
			return new StockOrderResult(false, $"Zu wenig Credits (₡{cost} nötig). Der Lieferant gibt keinen Kredit.", 0);
		}
		if (express)
		{
			Add(_portions, ingredientId, bottles * PortionsPerBottle);
		}
		else
		{
			Add(_pending, ingredientId, bottles);
		}
		Economy.RaiseChanged();
		return new StockOrderResult(true, express ? what + " – per Express schon im Regal." : what + " – kommt mit der Nachtlieferung.", cost);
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

	/// <summary>The night delivery: ordered bottles go on the shelf. Returns lines like "2× Kaldor-Stout".</summary>
	public static List<string> Deliver()
	{
		List<string> lines = new List<string>();
		foreach ((string id, int bottles) in _pending.ToList())
		{
			if (bottles <= 0)
			{
				continue;
			}
			Add(_portions, id, bottles * PortionsPerBottle);
			lines.Add($"{bottles}× {BarLibrary.Ingredient(id)?.Name ?? id}");
		}
		_pending.Clear();
		if (lines.Count > 0)
		{
			Economy.RaiseChanged();
		}
		return lines;
	}

	public static void Reset()
	{
		_portions.Clear();
		_pending.Clear();
		foreach (IngredientDef ingredient in StockedIngredients)
		{
			_portions[ingredient.Id] = StartBottles * PortionsPerBottle;
		}
	}

	public static void Export(EconomySnapshot snapshot)
	{
		snapshot.Stock = new Dictionary<string, int>(_portions);
		snapshot.Pending = new Dictionary<string, int>(_pending);
	}

	public static void Import(EconomySnapshot snapshot)
	{
		_portions.Clear();
		_pending.Clear();
		foreach (IngredientDef ingredient in StockedIngredients)
		{
			// Bottles that came into the game after the save start at nothing – they can be ordered.
			_portions[ingredient.Id] = snapshot.Stock != null && snapshot.Stock.TryGetValue(ingredient.Id, out int n) ? Math.Max(0, n) : 0;
			if (snapshot.Pending != null && snapshot.Pending.TryGetValue(ingredient.Id, out int p) && p > 0)
			{
				_pending[ingredient.Id] = p;
			}
		}
	}

	private static void Add(Dictionary<string, int> map, string id, int amount)
	{
		map[id] = (map.TryGetValue(id, out int n) ? n : 0) + amount;
	}
}
