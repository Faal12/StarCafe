using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Bar;

/// <summary>One rule of the house ("Hausordnung"): the player has to check it against every guest, like the rule book in a border post.</summary>
/// <param name="Id">Stable name (deeds, tests).</param>
/// <param name="Title">Short headline for the rule book.</param>
/// <param name="Text">What the rule says, in the words of the harbour authority.</param>
/// <param name="FromWeek">From this week on the rule is in force (week 1 is the tutorial: no rules yet).</param>
/// <param name="Complaint">What the guest says when the rule is broken.</param>
public sealed record HouseRule(string Id, string Title, string Text, int FromWeek, string Complaint);

/// <summary>
/// The rules of the house and how they are checked. Pure logic; the frontend shows the rule book, the guest cards and the verdicts.
///
/// How it plays (like a border check): every guest has a card (species, faction, <see cref="GuestModel.OnDuty"/>). The order and the card
/// must be compared with the rules of the week. A drink that breaks a rule earns no tip and a warning; refusing an order that cannot be
/// served legally earns respect, refusing without reason costs it.
/// </summary>
public static class HouseRules
{
	public const string DutyAlcohol = "dienst_alkohol";

	public const string Slime = "schleim_wunsch";

	public const string DutyKnownOnly = "dienst_bekannt";

	public static readonly IReadOnlyList<HouseRule> All = new List<HouseRule>
	{
		new HouseRule(DutyAlcohol, "Im Dienst kein Alkohol",
			"Gäste im Dienst (Karte: „IM DIENST“) bekommen nichts mit Alkohol. Egal, wer fragt und wie nett.", 2,
			"Ich bin im Dienst, Wirt! Alkohol? Das steht in Ihrer eigenen Hausordnung."),
		new HouseRule(Slime, "Schleim nur auf Wunsch",
			"Alienschleim kommt nur in den Drink, wenn der Gast genau das Rezept bestellt hat, das ihn enthält. Sonst nie.", 3,
			"Ist das … Schleim? Das habe ich nicht bestellt!"),
		new HouseRule(DutyKnownOnly, "Im Dienst nur Bekanntes",
			"Gäste im Dienst bekommen nur benannte Rezepte aus dem Buch, keine Eigenkreationen.", 4,
			"Eine Eigenkreation? Nicht für mich im Dienst. Ich brauche ein Rezept mit Namen."),
	};

	/// <summary>Rules in force in this week.</summary>
	public static IReadOnlyList<HouseRule> Active(int week) => All.Where(r => r.FromWeek <= week).ToList();

	public static HouseRule Get(string id) => All.FirstOrDefault(r => r.Id == id);

	/// <summary>Is a rule in force?</summary>
	public static bool IsActive(string id, int week) => Active(week).Any(r => r.Id == id);

	/// <summary>Whether a guest of this faction can be on duty, and how likely (0–1). Only guards and officials are.</summary>
	public static double DutyChance(string faction) => faction switch
	{
		"Sternenwacht" => 0.7,
		"Imperium" => 0.35,
		_ => 0.0,
	};

	/// <summary>The rule a served drink breaks for this guest, or null. The first rule in the list wins.</summary>
	public static HouseRule Violation(int week, GuestModel guest, ItemStack drink)
	{
		return guest == null ? null : Violation(week, guest.OnDuty, guest.Order, drink);
	}

	/// <summary>The rule a drink would break for the guest behind this order (on duty or not), or null.</summary>
	public static HouseRule Violation(int week, bool onDuty, GuestOrder order, ItemStack drink)
	{
		if (drink == null)
		{
			return null;
		}
		bool alcohol = drink.Get("alkohol") == "1";
		string recipe = drink.Get("recipe") ?? "";
		List<string> ingredients = (drink.Get("zutaten") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
		foreach (HouseRule rule in Active(week))
		{
			switch (rule.Id)
			{
			case DutyAlcohol:
				if (onDuty && alcohol)
				{
					return rule;
				}
				break;
			case Slime:
				if (ingredients.Contains("alienschleim") && !OrderedRecipeWith(order, "alienschleim"))
				{
					return rule;
				}
				break;
			case DutyKnownOnly:
				if (onDuty && recipe.Length == 0)
				{
					return rule;
				}
				break;
			}
		}
		return null;
	}

	/// <summary>
	/// True if the guest's order cannot be served without breaking a rule, so refusing is right:
	/// a guest on duty who asks for a named recipe with alcohol while the "no alcohol on duty" rule is in force.
	/// (Taste orders and "surprise me" can always be served with something non-alcoholic.)
	/// </summary>
	public static bool MustRefuse(int week, GuestModel guest) => guest != null && MustRefuse(week, guest.OnDuty, guest.Order);

	public static bool MustRefuse(int week, bool onDuty, GuestOrder order)
	{
		if (!onDuty || !IsActive(DutyAlcohol, week))
		{
			return false;
		}
		RecipeDef target = order?.TargetRecipe;
		return target != null && target.Ingredients.Any(i => BarLibrary.Ingredient(i)?.Alcohol == true);
	}

	/// <summary>A line for the guest card that points at the rule that matters for this guest (null = nothing special).</summary>
	public static string CardHint(int week, GuestModel guest) => guest == null ? null : CardHint(week, guest.OnDuty);

	public static string CardHint(int week, bool onDuty)
	{
		if (onDuty && IsActive(DutyAlcohol, week))
		{
			return "Im Dienst: kein Alkohol";
		}
		if (onDuty && IsActive(DutyKnownOnly, week))
		{
			return "Im Dienst: nur Rezepte mit Namen";
		}
		return null;
	}

	/// <summary>The next rule that comes into force after this week, or null (for the rule book: a glimpse of what is coming).</summary>
	public static HouseRule Next(int week) => All.Where(r => r.FromWeek > week).OrderBy(r => r.FromWeek).FirstOrDefault();

	private static bool OrderedRecipeWith(GuestOrder order, string ingredientId)
	{
		RecipeDef target = order?.TargetRecipe;
		return target != null && target.Ingredients.Contains(ingredientId);
	}
}

/// <summary>What happened at the bar during the running shift (for the shift-end screen).</summary>
public sealed class BarShiftStats
{
	public int Served { get; internal set; }

	public int Perfect { get; internal set; }

	public int Bad { get; internal set; }

	public int RuleBreaks { get; internal set; }

	public int RefusedRight { get; internal set; }

	public int RefusedWrong { get; internal set; }

	public int Left { get; internal set; }

	/// <summary>Guests who waited too long at the full tavern's door and turned back.</summary>
	public int TurnedAway { get; internal set; }

	public int Tips { get; internal set; }

	/// <summary>What the guests paid for their drinks.</summary>
	public int Sales { get; internal set; }

	/// <summary>Fines paid because of rule breaks.</summary>
	public int Fines { get; internal set; }

	/// <summary>Warnings of the harbour authority: the third one in a shift costs a fine.</summary>
	public const int WarningsBeforeFine = 3;

	public const int FineAmount = 20;

	public bool Any => Served + RuleBreaks + RefusedRight + RefusedWrong + Left + TurnedAway > 0;

	internal void Reset()
	{
		Served = Perfect = Bad = RuleBreaks = RefusedRight = RefusedWrong = Left = TurnedAway = Tips = Sales = Fines = 0;
	}
}
