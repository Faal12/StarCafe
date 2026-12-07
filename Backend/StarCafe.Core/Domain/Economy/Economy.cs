using System;
using System.Collections.Generic;

namespace StarCafe.Core.Domain.Money;

/// <summary>
/// The tavern's money, in one place: what a guest pays, the weekly costs, debts and the week report.
/// Stock: <see cref="BarStock"/>; traders, supply and demand: <see cref="Market"/>; upgrades: <see cref="TavernUpgrades"/>.
///
/// Still open (see Handlung.md): repairs after brawls, bribes (phase 3), fines of the Sternenwacht (phase 4),
/// wages for staff (Akt II), selling items (value in Data/Items/items.json).
/// </summary>
internal static class Economy
{
	/// <summary>Weekly docking fee at the Kreuzweg.</summary>
	public const int DockingFee = 30;

	/// <summary>Weekly energy for reactor, cooling and lights.</summary>
	public const int EnergyCost = 10;

	/// <summary>Interest on debts at the end of each week in debt (at least <see cref="MinInterest"/>).</summary>
	public const double InterestRate = 0.10;

	public const int MinInterest = 2;

	/// <summary>From this many weeks in debt on, the harbour authority takes Gastrecht every week.</summary>
	public const int DebtWeeksBeforeConsequences = 3;

	public const int DebtGastrechtLoss = 5;

	/// <summary>Price of a drink that is not a named recipe (own creations).</summary>
	public const int OwnCreationPrice = 6;

	/// <summary>Weeks in a row the shift ended with negative credits.</summary>
	public static int DebtWeeks { get; private set; }

	/// <summary>The cash book of the last shift, grouped (shift-end screen).</summary>
	public static WeekReport LastReport { get; private set; } = WeekReport.Empty;

	/// <summary>Stock, orders or upgrades changed (the terminal and the bar redraw).</summary>
	public static event Action Changed;

	internal static void RaiseChanged() => Changed?.Invoke();

	/// <summary>What the guest pays: the full price, or half if the drink was bad (score under 40).</summary>
	public static int PriceFor(RecipeDef served, int score)
	{
		int price = served?.Price ?? OwnCreationPrice;
		return score >= 40 ? price : (price + 1) / 2;
	}

	/// <summary>Tip for the quality of the drink (before upgrades): 30 % + 1 for perfect, 15 % for good, else nothing.</summary>
	public static int TipFor(RecipeDef served, string band)
	{
		int price = served?.Price ?? OwnCreationPrice;
		return band switch
		{
			"perfekt" => (int)Math.Round(price * 0.3, MidpointRounding.AwayFromZero) + 1,
			"gut" => (int)Math.Round(price * 0.15, MidpointRounding.AwayFromZero),
			_ => 0
		};
	}

	/// <summary>The tip with the tip upgrades (lamps, decoration) on top.</summary>
	public static int WithTipBonus(int tip)
	{
		double bonus = TavernUpgrades.Bonus(UpgradeDef.EffectTips);
		return tip <= 0 || bonus <= 0 ? tip : (int)Math.Round(tip * (1.0 + bonus), MidpointRounding.AwayFromZero);
	}

	/// <summary>What the end of this week will cost (docking fee, energy, upkeep) – without interest.</summary>
	public static int WeeklyCosts => DockingFee + EnergyCost + TavernUpgrades.WeeklyUpkeep;

	/// <summary>
	/// End of the week: fixed costs, then interest if the till is in the red. Three weeks in debt in a row
	/// and the harbour authority takes Gastrecht, every week until the debt is paid.
	/// </summary>
	public static void ChargeWeekly()
	{
		PlayerState.AddCredits(-DockingFee, "Liegegebühr am Kreuzweg", LedgerCategory.Fixkosten);
		PlayerState.AddCredits(-EnergyCost, "Energie (Reaktor, Kühlung, Licht)", LedgerCategory.Fixkosten);
		foreach (UpgradeDef upgrade in TavernUpgrades.Owned)
		{
			if (upgrade.Upkeep > 0)
			{
				PlayerState.AddCredits(-upgrade.Upkeep, "Unterhalt: " + upgrade.Name, LedgerCategory.Fixkosten);
			}
		}

		if (PlayerState.Credits >= 0)
		{
			if (DebtWeeks > 0)
			{
				GameNotices.Raise("Schulden beglichen. Die Hafenverwaltung ist zufrieden.");
			}
			DebtWeeks = 0;
			return;
		}

		int interest = Math.Max(MinInterest, (int)Math.Ceiling(-PlayerState.Credits * InterestRate));
		PlayerState.AddCredits(-interest, "Zinsen der Hafenverwaltung", LedgerCategory.Strafen);
		DebtWeeks++;
		if (DebtWeeks >= DebtWeeksBeforeConsequences)
		{
			ReputationService.State.ChangeGastrecht(-DebtGastrechtLoss, "Schulden bei der Hafenverwaltung");
			PlayerState.Record("schulden", $"Woche {DebtWeeks} in Folge mit Schulden bei der Hafenverwaltung.", new[] { "schulden" });
			GameNotices.Raise($"Schulden seit {DebtWeeks} Wochen: die Hafenverwaltung kürzt das Gastrecht.");
		}
		else
		{
			int left = DebtWeeksBeforeConsequences - DebtWeeks;
			GameNotices.Raise(left == 1
				? "Die Kasse ist im Minus. Letzte Mahnung: nächste Woche kostet es Gastrecht."
				: "Die Kasse ist im Minus. Die Hafenverwaltung berechnet Zinsen.");
		}
	}

	/// <summary>
	/// The night between two shifts: costs, the night delivery, then the market moves on to the next week.
	/// Takes the cash book of the shift and returns the week report.
	/// </summary>
	public static WeekReport CloseWeek()
	{
		ChargeWeekly();
		List<string> deliveries = Market.Deliver();
		List<string> market = Market.AdvanceWeek();
		LastReport = new WeekReport(PlayerState.TakeLedger(), PlayerState.Credits, DebtWeeks, deliveries, market);
		RaiseChanged();
		return LastReport;
	}

	public static void Reset()
	{
		DebtWeeks = 0;
		LastReport = WeekReport.Empty;
		BarStock.Reset();
		TavernUpgrades.Reset();
		Market.Reset();
		RaiseChanged();
	}

	public static EconomySnapshot Export()
	{
		EconomySnapshot snapshot = new EconomySnapshot { DebtWeeks = DebtWeeks, Market = Market.Export() };
		BarStock.Export(snapshot);
		TavernUpgrades.Export(snapshot);
		return snapshot;
	}

	/// <summary>Null (older saves): a fresh start for the economy, with the start bottles.</summary>
	public static void Import(EconomySnapshot snapshot)
	{
		if (snapshot == null)
		{
			Reset();
			return;
		}
		DebtWeeks = Math.Max(0, snapshot.DebtWeeks);
		LastReport = WeekReport.Empty;
		BarStock.Import(snapshot);
		TavernUpgrades.Import(snapshot);
		Market.Import(snapshot.Market);
		RaiseChanged();
	}
}
