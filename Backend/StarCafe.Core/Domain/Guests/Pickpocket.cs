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

/// <summary>
/// One pickpocket attempt (phase 5, "Taschendiebstahl"). The player holds the key to reach into the pocket:
/// <see cref="Progress"/> fills, <see cref="Suspicion"/> grows – slowly while the guest is calm, very fast while the guest
/// looks. Let go when the guest turns around. Witnesses and the Sternenwacht nearby make the guest more alert,
/// a guest busy with a drink is less alert. Rules only – the frontend shows the bars and reads the key.
/// </summary>
public sealed class PickpocketAttempt
{
	public GuestModel Guest { get; }

	/// <summary>0–1: how far the hand is in the pocket. 1 = loot.</summary>
	public double Progress { get; internal set; }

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

	public static PickpocketAttempt Begin(GuestModel guest, int witnesses, bool watchNearby)
	{
		PickpocketAttempt attempt = new PickpocketAttempt(guest, witnesses, watchNearby);
		attempt.PhaseLeft = CalmTime(guest);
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
		bool drinking = a.Guest.State == GuestState.Drinking;
		if (holding)
		{
			// About 5 s of holding: longer than the longest calm phase, so nobody gets through without one glance.
			double speed = drinking ? 0.22 : a.Guest.OnDuty ? 0.15 : 0.19;
			a.Progress = Math.Min(1, a.Progress + speed * delta);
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
		else if (a.Progress >= 1)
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
		guest.Robbed = true;
		(int min, int max, string item, double chance) = Loot(guest.Faction);
		int credits = GamePlatform.Random.Range(min, max);
		List<string> items = new List<string>();
		if (credits > 0)
		{
			PlayerState.AddCredits(credits, "Aus der Tasche von " + guest.DisplayName);
		}
		if (item != null && GamePlatform.Random.NextDouble() < chance && ItemLibrary.Get(item) != null
			&& PlayerState.Inventory.TryAdd(new ItemStack { ItemId = item }))
		{
			items.Add(item);
		}
		List<string> parts = new List<string>();
		if (credits > 0)
		{
			parts.Add("₡" + credits);
		}
		parts.AddRange(items.Select(i => ItemLibrary.Get(i)?.Name ?? i));
		string loot = parts.Count > 0 ? string.Join(", ", parts) : "nichts – leere Taschen";
		List<string> tags = Tags(guest, "unbemerkt");
		tags.AddRange(items.Select(i => "beute:" + i));
		PlayerState.Record("diebstahl", $"{guest.DisplayName} die Tasche geleert: {loot}.", tags);
		return new PickpocketResult(true, credits, items, "Unbemerkt: " + loot + ".", null);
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
