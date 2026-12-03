using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Bar;

// Data for the bar mini-game, loaded from res://Data/Bar/*.json (see Data/Bar/README.md).

/// <summary>Taste profile of a drink: three axes.</summary>
public readonly record struct Taste(int Waerme, int Suesse, int Staerke)
{
	public static Taste operator +(Taste a, Taste b) => new Taste(a.Waerme + b.Waerme, a.Suesse + b.Suesse, a.Staerke + b.Staerke);

	public override string ToString() => $"Wärme {Waerme} · Süße {Suesse} · Stärke {Staerke}";
}

public sealed class IngredientDef
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Description { get; set; } = "";

	public int Waerme { get; set; }

	public int Suesse { get; set; }

	public int Staerke { get; set; }

	public bool Alcohol { get; set; }

	public string Color { get; set; } = "#888888";

	/// <summary>Purchase price per portion; a bottle from the supplier holds 8 (see BarStock). 0 = free, never runs out.</summary>
	public int Price { get; set; }

	/// <summary>If set, each use consumes one of this item from the inventory.</summary>
	public string RequiresItem { get; set; }

	public Taste Taste => new Taste(Waerme, Suesse, Staerke);
}

public sealed class MethodDef
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Description { get; set; } = "";

	public int Waerme { get; set; }

	public int Suesse { get; set; }

	public int Staerke { get; set; }

	public Taste Taste => new Taste(Waerme, Suesse, Staerke);
}

public sealed class RecipeDef
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Description { get; set; } = "";

	/// <summary>Exact ingredients (order does not matter, duplicates count).</summary>
	public List<string> Ingredients { get; set; } = new List<string>();

	public string Method { get; set; } = "";

	/// <summary>Base price in credits; the tip depends on it.</summary>
	public int Price { get; set; } = 8;

	/// <summary>Special effects for later systems: "wahrheit", "beruhigend", "heilung", "mutig".</summary>
	public List<string> Effects { get; set; } = new List<string>();

	/// <summary>Canonical key of ingredients + method for matching.</summary>
	public string Key => MixKey(Ingredients, Method);

	public static string MixKey(IEnumerable<string> ingredients, string method)
	{
		return string.Join("+", ingredients.OrderBy(i => i, StringComparer.Ordinal)) + "|" + method;
	}
}

public sealed class SpeciesDef
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public int Weight { get; set; } = 1;

	public List<string> Roles { get; set; } = new List<string>();

	public string Description { get; set; } = "";

	public int? MaxStaerke { get; set; }

	public int? MinStaerke { get; set; }

	public int? MinSuesse { get; set; }

	public int? MaxWaerme { get; set; }

	public string TooStrong { get; set; }

	public string TooWeak { get; set; }

	public string TooBitter { get; set; }

	public string TooHot { get; set; }
}

public sealed class OrderTemplate
{
	/// <summary>"rezept" (a named drink), "geschmack" (taste limits) or "ueberraschung" (any known recipe).</summary>
	public string Kind { get; set; } = "rezept";

	public string Recipe { get; set; }

	public string Text { get; set; } = "";

	/// <summary>Revealed when the player asks ("Nachfragen").</summary>
	public string Hint { get; set; } = "";

	public Dictionary<string, int> Min { get; set; } = new Dictionary<string, int>();

	public Dictionary<string, int> Max { get; set; } = new Dictionary<string, int>();

	public bool NoAlcohol { get; set; }
}

public sealed class Reactions
{
	public List<string> Perfekt { get; set; } = new List<string>();

	public List<string> Gut { get; set; } = new List<string>();

	public List<string> Mittel { get; set; } = new List<string>();

	public List<string> Schlecht { get; set; } = new List<string>();
}

public sealed class IngredientFile
{
	public List<IngredientDef> Ingredients { get; set; } = new List<IngredientDef>();
}

public sealed class RecipeFile
{
	public List<MethodDef> Methods { get; set; } = new List<MethodDef>();

	public List<RecipeDef> Recipes { get; set; } = new List<RecipeDef>();
}

public sealed class GuestFile
{
	public List<SpeciesDef> Species { get; set; } = new List<SpeciesDef>();

	public List<OrderTemplate> Orders { get; set; } = new List<OrderTemplate>();

	public Reactions Reactions { get; set; } = new Reactions();
}
