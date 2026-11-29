using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Bar;

// Loader for the bar data (res://Data/Bar/*.json). The pure data types live in Backend/StarCafe.Core/Domain/Bar/BarModels.cs.

/// <summary>Loads and validates the bar data once.</summary>
public static class BarLibrary
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	private static bool _loaded;

	public static List<IngredientDef> Ingredients { get; private set; } = new List<IngredientDef>();

	public static List<MethodDef> Methods { get; private set; } = new List<MethodDef>();

	public static List<RecipeDef> Recipes { get; private set; } = new List<RecipeDef>();

	public static List<SpeciesDef> Species { get; private set; } = new List<SpeciesDef>();

	public static List<OrderTemplate> Orders { get; private set; } = new List<OrderTemplate>();

	public static Reactions Reactions { get; private set; } = new Reactions();

	public static void EnsureLoaded()
	{
		if (_loaded)
		{
			return;
		}
		_loaded = true;
		Ingredients = Load<IngredientFile>("res://Data/Bar/ingredients.json")?.Ingredients ?? new List<IngredientDef>();
		RecipeFile recipes = Load<RecipeFile>("res://Data/Bar/recipes.json");
		Methods = recipes?.Methods ?? new List<MethodDef>();
		Recipes = recipes?.Recipes ?? new List<RecipeDef>();
		GuestFile guests = Load<GuestFile>("res://Data/Bar/guests.json");
		Species = guests?.Species ?? new List<SpeciesDef>();
		Orders = guests?.Orders ?? new List<OrderTemplate>();
		Reactions = guests?.Reactions ?? new Reactions();
		Validate();
		GamePlatform.Log.Info($"Bar geladen: {Ingredients.Count} Zutaten, {Recipes.Count} Rezepte, {Species.Count} Spezies, {Orders.Count} Bestellungen");
	}

	public static IngredientDef Ingredient(string id)
	{
		EnsureLoaded();
		return Ingredients.FirstOrDefault(i => i.Id == id);
	}

	public static MethodDef Method(string id)
	{
		EnsureLoaded();
		return Methods.FirstOrDefault(m => m.Id == id);
	}

	public static RecipeDef Recipe(string id)
	{
		EnsureLoaded();
		return Recipes.FirstOrDefault(r => r.Id == id);
	}

	public static SpeciesDef SpeciesById(string id)
	{
		EnsureLoaded();
		return Species.FirstOrDefault(s => s.Id == id);
	}

	/// <summary>Recipe for exactly these ingredients and method, or null.</summary>
	public static RecipeDef Match(IEnumerable<string> ingredients, string method)
	{
		EnsureLoaded();
		string key = MixKey(ingredients, method);
		return Recipes.FirstOrDefault(r => r.Key == key);
	}

	public static string MixKey(IEnumerable<string> ingredients, string method)
	{
		return RecipeDef.MixKey(ingredients, method);
	}

	private static T Load<T>(string path) where T : class
	{
		string text = GamePlatform.Files.ReadText(path);
		if (text == null)
		{
			GamePlatform.Log.Warn("Bar: Datei fehlt: " + path);
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<T>(text, Options);
		}
		catch (JsonException ex)
		{
			GamePlatform.Log.Warn($"Bar: JSON-Fehler in {path}: {ex.Message}");
			return null;
		}
	}

	private static void Validate()
	{
		HashSet<string> keys = new HashSet<string>();
		foreach (RecipeDef recipe in Recipes.ToList())
		{
			string missing = recipe.Ingredients.FirstOrDefault(i => Ingredients.All(x => x.Id != i));
			if (missing != null || Methods.All(m => m.Id != recipe.Method))
			{
				GamePlatform.Log.Warn($"Bar: Rezept \"{recipe.Id}\" hat unbekannte Zutat \"{missing}\" oder Methode \"{recipe.Method}\" – übersprungen.");
				Recipes.Remove(recipe);
				continue;
			}
			if (recipe.Ingredients.Count < 1 || recipe.Ingredients.Count > DrinkMixer.MaxIngredients)
			{
				GamePlatform.Log.Warn($"Bar: Rezept \"{recipe.Id}\" braucht 1–{DrinkMixer.MaxIngredients} Zutaten – übersprungen.");
				Recipes.Remove(recipe);
				continue;
			}
			if (!keys.Add(recipe.Key))
			{
				GamePlatform.Log.Warn($"Bar: Rezept \"{recipe.Id}\" hat dieselben Zutaten und Methode wie ein anderes – übersprungen.");
				Recipes.Remove(recipe);
			}
		}
		foreach (OrderTemplate order in Orders.ToList())
		{
			if (order.Kind == "rezept" && Recipe(order.Recipe) == null)
			{
				GamePlatform.Log.Warn($"Bar: Bestellung \"{order.Text}\" verweist auf unbekanntes Rezept \"{order.Recipe}\" – übersprungen.");
				Orders.Remove(order);
			}
		}
	}
}
