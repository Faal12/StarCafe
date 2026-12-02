using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Guests;

/// <summary>Where the guest's attention is during a pickpocket attempt.</summary>
public enum PickpocketPhase
{
	/// <summary>Looks at the drink, the table, the others: now is the moment.</summary>
	Calm,

	/// <summary>About to turn around (warning – let go!).</summary>
	Turning,

	/// <summary>Looks right at the Wirt: holding on now raises suspicion fast.</summary>
	Looking,
}

/// <summary>Loot or "caught". <see cref="CaughtEvent"/> is the "Erwischt!" conversation to show when caught.</summary>
public sealed record PickpocketResult(bool Success, int Credits, IReadOnlyList<string> Items, string Message, GameEventDef CaughtEvent);

/// <summary>The two stages of an attempt.</summary>
public enum PickpocketStage
{
	/// <summary>Hand slides in while the key is held: time is gathered on the dial.</summary>
	Gather,

	/// <summary>The pocket is open: take things (each costs time), then leave before the time is up.</summary>
	Loot,
}

/// <summary>One thing in the guest's pocket.</summary>
public sealed class PocketSlot
{
	public string Label { get; internal set; } = "";

	/// <summary>Credits in it (0 for an item or an empty pocket).</summary>
	public int Credits { get; internal set; }

	/// <summary>Item id (null for credits or an empty pocket).</summary>
	public string ItemId { get; internal set; }

	/// <summary>Seconds of the gathered time it takes to get it out.</summary>
	public double Cost { get; internal set; }

	/// <summary>A hidden inner pocket: shows "?" until it is taken.</summary>
	public bool Hidden { get; internal set; }

	public bool Taken { get; internal set; }

	/// <summary>Short kind for the icon: "muenzen", "beutel", "gegenstand", "leer".</summary>
	public string Kind { get; internal set; } = "muenzen";
}

/// <summary>
/// One pickpocket attempt (phase 5, "Taschendiebstahl"), in two stages.
/// <b>Gather:</b> the player holds the key, the hand slides in and time is gathered on the dial (<see cref="Bank"/>).
/// <see cref="Suspicion"/> grows slowly while the guest is calm and very fast while the guest looks – let go when the
/// guest turns around. Letting go past the mark <see cref="MinBank"/> opens the pocket.
/// <b>Loot:</b> the pocket shows what is in it (<see cref="Pocket"/>); taking something costs its time, the time also
/// runs down (faster while the guest looks). Leave in time with what you took – or run out of time and get caught.
/// Witnesses and the Sternenwacht nearby make the guest more alert, a guest busy with a drink is less alert.
/// Rules only – the frontend draws the dial and reads the keys.
/// </summary>
public sealed class PickpocketAttempt
{
	/// <summary>Most time that can be gathered (seconds).</summary>
	public const double MaxBank = 6.0;

	/// <summary>The mark: gather at least this much, then let go to open the pocket.</summary>
	public const double MinBank = 2.0;

	public GuestModel Guest { get; }

	public PickpocketStage Stage { get; internal set; } = PickpocketStage.Gather;

	/// <summary>Gathered time in seconds (0 … <see cref="MaxBank"/>).</summary>
	public double Bank { get; internal set; }

	/// <summary>What is in the pocket (fixed when the attempt starts, shown in the loot stage).</summary>
	public IReadOnlyList<PocketSlot> Pocket => _pocket;

	internal readonly List<PocketSlot> _pocket = new List<PocketSlot>();

	/// <summary>0–1: share of the dial filled with gathered time.</summary>
	public double Progress => Bank / MaxBank;

	/// <summary>0–1: how suspicious the guest is. 1 = caught.</summary>
	public double Suspicion { get; internal set; }

	public PickpocketPhase Phase { get; internal set; } = PickpocketPhase.Calm;

	/// <summary>Other guests close by (front end counts them).</summary>
	public int Witnesses { get; }

	/// <summary>Sternenwacht guest close by.</summary>
	public bool WatchNearby { get; }

	public bool Done => Result != null || Aborted;

	public bool Aborted { get; internal set; }

	public PickpocketResult Result { get; internal set; }

	/// <summary>Floki's whisper when the guest is about to turn (new text each time; empty while calm).</summary>
	public string Whisper { get; internal set; } = "";

	internal double PhaseLeft { get; set; }

	internal bool WasHolding { get; set; }

	internal PickpocketAttempt(GuestModel guest, int witnesses, bool watchNearby)
	{
		Guest = guest;
		Witnesses = Math.Max(0, witnesses);
		WatchNearby = watchNearby;
	}
}

/// <summary>The rules of pickpocketing guests. Used through <see cref="GuestSimulation"/>.</summary>
internal static class Pickpocket
{
	public const double TurningTime = 0.6;

	private static readonly string[] Whispers =
	{
		"Psst! Dreht sich um!",
		"Chef – Hand raus. Jetzt.",
		"Achtung, er guckt!",
		"Nicht bewegen. Ich bin eine Lampe. Du auch.",
	};

	/// <summary>Who can be robbed: seated, not robbed yet, not warned.</summary>
	public static bool CanTry(GuestModel guest) =>
		guest != null && !guest.Robbed && !guest.Suspicious
		&& guest.State is GuestState.WantsToOrder or GuestState.WaitingForDrink or GuestState.Drinking;

	/// <summary>In the pocket the time runs down this fast (per second), and this much faster while the guest looks.</summary>
	public const double LootDrain = 0.8, LookingDrain = 2.2;

	public static PickpocketAttempt Begin(GuestModel guest, int witnesses, bool watchNearby)
	{
		PickpocketAttempt attempt = new PickpocketAttempt(guest, witnesses, watchNearby);
		attempt.PhaseLeft = CalmTime(guest);
		FillPocket(attempt);
		return attempt;
	}

	/// <summary>Advances the attempt. <paramref name="holding"/>: the player holds the key (hand in the pocket).</summary>
	public static void Update(PickpocketAttempt a, double delta, bool holding)
	{
		if (a.Done)
		{
			return;
		}
		a.PhaseLeft -= delta;
		if (a.PhaseLeft <= 0)
		{
			NextPhase(a);
		}
		if (a.Stage == PickpocketStage.Loot)
		{
			// The pocket is open: the gathered time runs out, faster while the guest looks this way.
			a.Bank -= delta * (a.Phase == PickpocketPhase.Looking ? LookingDrain : LootDrain);
			if (a.Bank <= 0)
			{
				a.Bank = 0;
				a.Result = Caught(a);
			}
			return;
		}

		bool drinking = a.Guest.State == GuestState.Drinking;
		if (holding)
		{
			// Gathering the full dial takes about 5 s: longer than the longest calm phase, so greed meets a glance.
			double speed = drinking ? 1.3 : a.Guest.OnDuty ? 0.95 : 1.15;
			a.Bank = Math.Min(PickpocketAttempt.MaxBank, a.Bank + speed * delta);
			double rise = a.Phase switch
			{
				PickpocketPhase.Looking => 2.2,
				PickpocketPhase.Turning => 0.14,
				_ => 0.05,
			};
			rise *= (1 + 0.25 * a.Witnesses) * (a.WatchNearby ? 1.5 : 1) * (a.Guest.OnDuty ? 1.3 : 1);
			a.Suspicion = Math.Min(1, a.Suspicion + rise * delta);
		}
		else
		{
			a.Suspicion = Math.Max(0, a.Suspicion - 0.08 * delta);
		}
		if (a.Suspicion >= 1)
		{
			a.Result = Caught(a);
		}
		else if (!holding && a.WasHolding && a.Bank >= PickpocketAttempt.MinBank)
		{
			// Let go past the mark: the pocket opens. The hand kept still, so the guest looks away again for a while
			// (a fresh calm phase plus a second) – dawdle longer and they turn round once more.
			a.Stage = PickpocketStage.Loot;
			a.Phase = PickpocketPhase.Calm;
			a.PhaseLeft = CalmTime(a.Guest) + 1.0;
			a.Whisper = "";
		}
		a.WasHolding = holding;
	}

	/// <summary>Takes one thing from the open pocket: costs its time (out of time = caught). False if not possible.</summary>
	public static bool Take(PickpocketAttempt a, int index)
	{
		if (a.Done || a.Stage != PickpocketStage.Loot || index < 0 || index >= a._pocket.Count || a._pocket[index].Taken)
		{
			return false;
		}
		PocketSlot slot = a._pocket[index];
		slot.Taken = true;
		a.Bank -= slot.Cost;
		if (a.Bank <= 0)
		{
			a.Bank = 0;
			a.Result = Caught(a);
		}
		return true;
	}

	/// <summary>Pulls the hand out of the open pocket with what was taken: the loot is paid out now.</summary>
	public static void Leave(PickpocketAttempt a)
	{
		if (!a.Done && a.Stage == PickpocketStage.Loot)
		{
			a.Result = Success(a);
		}
	}

	/// <summary>The player gave up (walked away, pressed Esc). Nothing happens.</summary>
	public static void Abort(PickpocketAttempt a)
	{
		if (!a.Done)
		{
			a.Aborted = true;
		}
	}

	private static double CalmTime(GuestModel guest)
	{
		double min = guest.State == GuestState.Drinking ? 1.8 : 1.2;
		double max = guest.State == GuestState.Drinking ? 3.5 : 2.6;
		return min + (max - min) * GamePlatform.Random.NextDouble();
	}

	private static void NextPhase(PickpocketAttempt a)
	{
		switch (a.Phase)
		{
		case PickpocketPhase.Calm:
			a.Phase = PickpocketPhase.Turning;
			a.PhaseLeft = TurningTime;
			a.Whisper = Whispers[GamePlatform.Random.Range(0, Whispers.Length - 1)];
			break;
		case PickpocketPhase.Turning:
			a.Phase = PickpocketPhase.Looking;
			a.PhaseLeft = 0.9 + 0.5 * GamePlatform.Random.NextDouble();
			break;
		default:
			a.Phase = PickpocketPhase.Calm;
			a.PhaseLeft = CalmTime(a.Guest);
			a.Whisper = "";
			break;
		}
	}

	private static List<string> Tags(GuestModel guest, string result)
	{
		List<string> tags = guest.Tags();
		tags.Add("opfer:" + guest.DisplayName);
		tags.Add("taschendiebstahl");
		tags.Add(result);
		return tags;
	}

	private static PickpocketResult Success(PickpocketAttempt a)
	{
		GuestModel guest = a.Guest;
		List<PocketSlot> taken = a._pocket.Where(s => s.Taken).ToList();
		if (taken.Count == 0)
		{
			// Hand out again without anything: nobody noticed, nothing happened.
			return new PickpocketResult(true, 0, Array.Empty<string>(), "Hand leer wieder raus – niemand hat etwas gemerkt.", null);
		}
		guest.Robbed = true;
		int credits = taken.Sum(s => s.Credits);
		List<string> items = new List<string>();
		if (credits > 0)
		{
			PlayerState.AddCredits(credits, "Aus der Tasche von " + guest.DisplayName);
		}
		foreach (PocketSlot slot in taken.Where(s => s.ItemId != null))
		{
			if (ItemLibrary.Get(slot.ItemId) != null && PlayerState.Inventory.TryAdd(new ItemStack { ItemId = slot.ItemId }))
			{
				items.Add(slot.ItemId);
			}
		}
		List<string> parts = new List<string>();
		if (credits > 0)
		{
			parts.Add("₡" + credits);
		}
		parts.AddRange(items.Select(i => ItemLibrary.Get(i)?.Name ?? i));
		string loot = parts.Count > 0 ? string.Join(", ", parts) : "nichts – die Tasche war leer";
		List<string> tags = Tags(guest, "unbemerkt");
		tags.AddRange(items.Select(i => "beute:" + i));
		PlayerState.Record("diebstahl", $"{guest.DisplayName} in die Tasche gegriffen: {loot}.", tags);
		return new PickpocketResult(true, credits, items, "Unbemerkt: " + loot + ".", null);
	}

	/// <summary>
	/// What the guest carries, by faction: loose change, maybe a full purse, maybe a faction item, maybe a hidden
	/// inner pocket. Bigger things take longer to get out.
	/// </summary>
	private static void FillPocket(PickpocketAttempt a)
	{
		IRandom random = GamePlatform.Random;
		(int min, int max, string item, double chance) = Loot(a.Guest.Faction);
		List<PocketSlot> pocket = a._pocket;
		int mid = (min + max) / 2;
		int change = Math.Max(1, random.Range(Math.Max(1, min / 2), Math.Max(1, mid / 2 + 1)));
		pocket.Add(new PocketSlot { Label = "Kleingeld", Kind = "muenzen", Credits = change, Cost = 0.8 });
		if (max >= 12)
		{
			int purse = random.Range(mid, max);
			pocket.Add(new PocketSlot { Label = "Geldbeutel", Kind = "beutel", Credits = purse, Cost = 1.3 + purse / 40.0 });
		}
		if (item != null && random.NextDouble() < chance + 0.3)
		{
			pocket.Add(new PocketSlot { Label = ItemLibrary.Get(item)?.Name ?? item, Kind = "gegenstand", ItemId = item, Cost = 1.6 });
		}
		if (random.NextDouble() < 0.45)
		{
			// Hidden inner pocket: could be anything – or nothing.
			double roll = random.NextDouble();
			PocketSlot hidden = roll < 0.35
				? new PocketSlot { Label = "leer", Kind = "leer" }
				: roll < 0.8 || item == null
					? new PocketSlot { Label = "Notgroschen", Kind = "beutel", Credits = random.Range(Math.Max(3, mid / 2), Math.Max(4, max)) }
					: new PocketSlot { Label = ItemLibrary.Get(item)?.Name ?? item, Kind = "gegenstand", ItemId = item };
			hidden.Hidden = true;
			hidden.Cost = 1.1;
			pocket.Add(hidden);
		}
	}

	private static PickpocketResult Caught(PickpocketAttempt a)
	{
		GuestModel guest = a.Guest;
		guest.Suspicious = true;
		// Caught red-handed in front of everyone: the memory raises the wanted level (+15) on its own.
		PlayerState.Record("diebstahl", $"Beim Taschendiebstahl an {guest.DisplayName} erwischt.", Tags(guest, "erwischt"), witnessed: true);
		GameEventDef caught = CaughtEvent(guest);
		return new PickpocketResult(false, 0, Array.Empty<string>(), guest.DisplayName + " packt dein Handgelenk!", caught);
	}

	/// <summary>
	/// The "Erwischt!" conversation for this guest: a copy of the template "erwischt" from Data/Events with the guest
	/// as speaker. Null if the template is missing.
	/// </summary>
	public static GameEventDef CaughtEvent(GuestModel guest)
	{
		GameEventDef template = EventLibrary.Events.FirstOrDefault(e => e.Id == "erwischt");
		if (template == null)
		{
			return null;
		}
		string json = JsonSerializer.Serialize(template);
		// The name goes into the JSON text, so escape it like a JSON string (without the quotes).
		string name = JsonSerializer.Serialize(guest.DisplayName);
		name = name.Substring(1, name.Length - 2);
		GameEventDef def = JsonSerializer.Deserialize<GameEventDef>(json.Replace("{gast}", name));
		def.Template = false;
		def.Speaker.Name = guest.DisplayName;
		def.Speaker.Faction = guest.Faction ?? "";
		def.Speaker.Strength = guest.Species?.Id switch
		{
			"vhorren" or "ghel" => 3,
			"quirren" or "myrr" => 1,
			_ => 2,
		};
		def.Speaker.Pockets = new EventPockets { CreditsMin = 0, CreditsMax = 0 };
		return def;
	}

	/// <summary>What is in a guest's pockets, by faction: credits and maybe one item.</summary>
	private static (int Min, int Max, string Item, double Chance) Loot(string faction) => faction switch
	{
		"Imperium" => (15, 35, "dienstchip", 0.3),
		"GraueHaende" => (10, 30, GamePlatform.Random.NextDouble() < 0.25 ? "schuldschein" : "falschgeld", 0.3),
		"Rebellen" => (5, 20, "datenchip", 0.2),
		"Funkenwerkstatt" => (5, 15, "datenchip", 0.25),
		"Silberkiel" => (25, 60, null, 0),
		"Soeldner" => (10, 25, null, 0),
		"Sternenwacht" => (5, 15, null, 0),
		"Weitwanderer" => (0, 6, null, 0),
		_ => (3, 12, null, 0),
	};
}
