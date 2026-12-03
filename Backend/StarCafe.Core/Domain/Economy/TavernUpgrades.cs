using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Money;

/// <summary>
/// Upgrades the Wirt buys for the tavern (Data/Economy/upgrades.json). Each has one effect the rules apply:
/// more guests at once, more patience, a bigger rush, cheaper bottles, better tips. Bought once, some cost upkeep weekly.
/// </summary>
internal static class TavernUpgrades
{
	private const string DataPath = "res://Data/Economy/upgrades.json";

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	private static readonly HashSet<string> _owned = new HashSet<string>();

	private static List<UpgradeDef> _all;

	/// <summary>All upgrades in the order of the data file.</summary>
	public static IReadOnlyList<UpgradeDef> All => _all ??= Load();

	public static UpgradeDef Get(string id) => All.FirstOrDefault(u => u.Id == id);

	public static bool Owns(string id) => _owned.Contains(id ?? "");

	public static IEnumerable<UpgradeDef> Owned => All.Where(u => _owned.Contains(u.Id));

	/// <summary>Sum of the values of all bought upgrades with this effect (0 if none).</summary>
	public static double Bonus(string effect) => Owned.Where(u => u.Effect == effect).Sum(u => u.Value);

	/// <summary>Extra guests at once (whole number).</summary>
	public static int ExtraGuests => (int)Math.Round(Bonus(UpgradeDef.EffectGuests));

	public static int WeeklyUpkeep => Owned.Sum(u => Math.Max(0, u.Upkeep));

	/// <summary>Why it cannot be bought right now, or null if it can.</summary>
	public static string Blocker(string id)
	{
		UpgradeDef upgrade = Get(id);
		if (upgrade == null)
		{
			return "Unbekannter Ausbau.";
		}
		if (Owns(id))
		{
			return "Schon eingebaut.";
		}
		if (!string.IsNullOrEmpty(upgrade.Requires) && !Owns(upgrade.Requires))
		{
			return "Erst " + (Get(upgrade.Requires)?.Name ?? upgrade.Requires) + " einbauen.";
		}
		if (PlayerState.Credits < upgrade.Price)
		{
			return $"Zu wenig Credits (₡{upgrade.Price} nötig).";
		}
		return null;
	}

	/// <summary>Buys an upgrade (no buying on credit). The message says what happened.</summary>
	public static bool TryBuy(string id, out string message)
	{
		message = Blocker(id);
		if (message != null)
		{
			return false;
		}
		UpgradeDef upgrade = Get(id);
		if (!PlayerState.TrySpend(upgrade.Price, "Ausbau: " + upgrade.Name, LedgerCategory.Ausbau))
		{
			message = $"Zu wenig Credits (₡{upgrade.Price} nötig).";
			return false;
		}
		_owned.Add(id);
		PlayerState.Record("ausbau", upgrade.Name + " für die Taverne gekauft.", new[] { "ausbau:" + id });
		message = upgrade.Name + " ist eingebaut." + (upgrade.Upkeep > 0 ? $" Unterhalt: ₡{upgrade.Upkeep} pro Woche." : "");
		Economy.RaiseChanged();
		return true;
	}

	public static void Reset() => _owned.Clear();

	public static void Export(EconomySnapshot snapshot) => snapshot.Upgrades = _owned.ToList();

	public static void Import(EconomySnapshot snapshot)
	{
		_owned.Clear();
		foreach (string id in snapshot.Upgrades ?? new List<string>())
		{
			if (Get(id) != null)
			{
				_owned.Add(id);
			}
		}
	}

	private static List<UpgradeDef> Load()
	{
		List<UpgradeDef> list = new List<UpgradeDef>();
		string text = GamePlatform.Files.ReadText(DataPath);
		if (text == null)
		{
			GamePlatform.Log.Warn("Wirtschaft: Datei fehlt: " + DataPath);
			return list;
		}
		try
		{
			list = JsonSerializer.Deserialize<UpgradeFile>(text, Options)?.Upgrades ?? list;
		}
		catch (JsonException ex)
		{
			GamePlatform.Log.Warn($"Wirtschaft: JSON-Fehler in {DataPath}: {ex.Message}");
			return new List<UpgradeDef>();
		}
		HashSet<string> ids = new HashSet<string>();
		foreach (UpgradeDef upgrade in list.ToList())
		{
			if (string.IsNullOrWhiteSpace(upgrade.Id) || !ids.Add(upgrade.Id) || upgrade.Price < 0
				|| !UpgradeDef.Effects.Contains(upgrade.Effect))
			{
				GamePlatform.Log.Warn($"Wirtschaft: Ausbau \"{upgrade.Id}\" hat keine/doppelte Id, negativen Preis oder unbekannte Wirkung \"{upgrade.Effect}\" – übersprungen.");
				list.Remove(upgrade);
			}
		}
		foreach (UpgradeDef upgrade in list.ToList())
		{
			if (!string.IsNullOrEmpty(upgrade.Requires) && list.All(u => u.Id != upgrade.Requires))
			{
				GamePlatform.Log.Warn($"Wirtschaft: Ausbau \"{upgrade.Id}\" braucht unbekannten Ausbau \"{upgrade.Requires}\" – Voraussetzung entfernt.");
				upgrade.Requires = null;
			}
		}
		return list;
	}
}
