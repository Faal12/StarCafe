using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Guests;

public enum GuestState
{
	/// <summary>Walking to the seat.</summary>
	Arriving,

	WantsToOrder,

	WaitingForDrink,

	Drinking,

	/// <summary>Already gone as far as the rules are concerned (the frontend lets the figure walk out).</summary>
	Leaving
}

/// <summary>One guest as the rules see it. The frontend draws a figure for it.</summary>
public sealed class GuestModel
{
	public string Id { get; } = Guid.NewGuid().ToString("N").Substring(0, 8);

	public string DisplayName { get; init; } = "Gast";

	public SpeciesDef Species { get; init; }

	public string Faction { get; init; } = "";

	public GuestOrder Order { get; init; }

	/// <summary>On duty (only guards and officials): no alcohol, only named recipes – see <see cref="HouseRules"/>.</summary>
	public bool OnDuty { get; init; }

	public int SeatIndex { get; init; } = -1;

	public GuestState State { get; internal set; } = GuestState.Arriving;

	public double Patience { get; internal set; }

	public double PatienceMax { get; internal set; }

	/// <summary>1 = just started waiting, 0 = about to leave.</summary>
	public double PatienceFraction => PatienceMax <= 0 ? 1 : Math.Clamp(Patience / PatienceMax, 0, 1);

	internal double DrinkingLeft { get; set; }

	/// <summary>The Wirt already emptied this guest's pockets (once per guest).</summary>
	public bool Robbed { get; internal set; }

	/// <summary>Caught the Wirt stealing and stayed: keeps a hand on the pocket from now on.</summary>
	public bool Suspicious { get; internal set; }

	/// <summary>The Wirt already chatted with this guest (once per guest).</summary>
	public bool Chatted { get; internal set; }

	/// <summary>Tags describing this guest for deeds and NPC memory.</summary>
	public List<string> Tags()
	{
		List<string> tags = new List<string> { "gast:" + DisplayName, "spezies:" + (Species?.Id ?? "?") };
		if (!string.IsNullOrEmpty(Faction))
		{
			tags.Add("fraktion:" + Faction);
		}
		if (OnDuty)
		{
			tags.Add("im_dienst");
		}
		return tags;
	}
}

/// <summary>
/// Result of serving a guest. <see cref="Drink"/> is null if the player had nothing to serve.
/// <see cref="Rule"/> is the house rule the drink broke (then the rating has no tip), <see cref="Warnings"/> the warnings of this shift so far,
/// <see cref="Fine"/> the fine that came with a third warning.
/// </summary>
public sealed record ServeResult(ItemStack Drink, DrinkRating Rating, HouseRule Rule = null, int Warnings = 0, int Fine = 0, int SteadyBonus = 0)
{
	public bool Served => Drink != null;
}

/// <summary>Result of refusing an order. <see cref="Justified"/>: no legal drink existed, the refusal was right.</summary>
public sealed record RefuseResult(bool Justified, string Message);

/// <summary>
/// Everything that decides how guests behave during a shift: who arrives and when, how long they wait,
/// what they order, how a served drink is rated and what it does to credits, standing and memory.
/// The frontend only draws the figures, moves them and reports "has sat down".
/// </summary>
public sealed class GuestSimulation
{
	public const double OrderPatience = 75.0;

	public const double DrinkPatience = 160.0;

	public const double DrinkingTime = 8.0;

	private static readonly string[] FactionPool =
	{
		"Silberkiel", "Silberkiel", "GraueHaende", "GraueHaende", "Sternenwacht", "Funkenwerkstatt", "Funkenwerkstatt",
		"Weitwanderer", "Weitwanderer", "Soeldner", "Soeldner", "Imperium", "Rebellen", ""
	};

	private readonly List<GuestModel> _guests = new List<GuestModel>();

	private readonly List<GuestOrder> _openOrders = new List<GuestOrder>();

	private double _spawnTimer;

	/// <summary>What happened at the bar in this shift (reset when the shift starts).</summary>
	public BarShiftStats Stats { get; } = new BarShiftStats();

	/// <summary>Patience shrinks a little every week (down to 60 %): the bar gets busier, the guests less forgiving.</summary>
	public static double PatienceFactor(int week) => Math.Max(0.6, 1.0 - 0.05 * Math.Max(0, week - 1));

	public GuestSimulation()
	{
		_spawnTimer = FirstGuestDelay;
	}

	public int MaxGuests { get; set; } = 4;

	public int MaxGuestsConjunction { get; set; } = 6;

	public double FirstGuestDelay { get; set; } = 4;

	public double SpawnDelayMin { get; set; } = 18;

	public double SpawnDelayMax { get; set; } = 36;

	/// <summary>Number of free-standing seats in the tavern; set by the frontend from the scene.</summary>
	public int SeatCount { get; set; }

	/// <summary>Guests at once right now: the base limit (more in the Conjunction) plus upgrades like extra bar stools.</summary>
	public int GuestLimit => (GameSession.Clock.ConjunctionShift ? MaxGuestsConjunction : MaxGuests) + TavernUpgrades.ExtraGuests;

	/// <summary>Spawn delays are multiplied by this (an upgrade like the neon sign brings guests sooner; never below half).</summary>
	public static double RushFactor => Math.Max(0.5, 1.0 - TavernUpgrades.Bonus(UpgradeDef.EffectRush));

	/// <summary>Patience is multiplied by this (an upgrade like the jukebox makes waiting easier).</summary>
	public static double PatienceBonus => 1.0 + TavernUpgrades.Bonus(UpgradeDef.EffectPatience);

	/// <summary>Guests who are in the tavern (not yet gone).</summary>
	public IReadOnlyList<GuestModel> Guests => _guests;

	/// <summary>Orders taken but not yet served; the bar panel lists them.</summary>
	public IReadOnlyList<GuestOrder> OpenOrders => _openOrders;

	/// <summary>A new guest has come in; the frontend creates the figure and walks it to the seat.</summary>
	public event Action<GuestModel> GuestArrived;

	/// <summary>A guest leaves now (annoyed = waited too long); the frontend lets the figure walk out.</summary>
	public event Action<GuestModel, bool> GuestLeft;

	/// <summary>The state of a guest changed (bubble, prompt). The patience runs down silently; read <see cref="GuestModel.PatienceFraction"/>.</summary>
	public event Action<GuestModel> GuestChanged;

	/// <summary>Starts a new shift: first guest comes after a short while.</summary>
	public void StartShift()
	{
		_spawnTimer = FirstGuestDelay;
		Stats.Reset();
	}

	/// <summary>The shift is over: everyone is gone without any fuss.</summary>
	public void Clear()
	{
		_guests.Clear();
		_openOrders.Clear();
		_caught.Clear();
	}

	/// <summary>Advances time. <paramref name="powerOn"/> is false in a blackout: nobody comes into a dark tavern.</summary>
	public void Update(double delta, bool powerOn)
	{
		foreach (GuestModel guest in _guests.ToList())
		{
			UpdateGuest(guest, delta);
		}

		_spawnTimer -= delta;
		if (_spawnTimer > 0)
		{
			return;
		}

		bool conjunction = GameSession.Clock.ConjunctionShift;
		_spawnTimer = (SpawnDelayMin + (SpawnDelayMax - SpawnDelayMin) * GamePlatform.Random.NextDouble()) * (conjunction ? 0.6 : 1.0) * RushFactor;
		if (_guests.Count < GuestLimit && powerOn)
		{
			Spawn();
		}
	}

	/// <summary>Brings one guest in right away (also used for testing). Null if there is no free seat or no data.</summary>
	public GuestModel Spawn()
	{
		BarLibrary.EnsureLoaded();
		List<int> free = Enumerable.Range(0, SeatCount).Where(i => _guests.All(g => g.SeatIndex != i)).ToList();
		if (free.Count == 0 || BarLibrary.Species.Count == 0 || BarLibrary.Orders.Count == 0)
		{
			return null;
		}

		int seat = free[GamePlatform.Random.Range(0, free.Count - 1)];
		SpeciesDef species = PickSpecies();
		string role = species.Roles.Count > 0 ? species.Roles[GamePlatform.Random.Range(0, species.Roles.Count - 1)] : "Gast";
		string name = UniqueName(role + " (" + species.Name + ")");
		string faction = FactionPool[GamePlatform.Random.Range(0, FactionPool.Length - 1)];
		GuestOrder order = new GuestOrder { Template = PickOrder(species) };
		bool onDuty = GamePlatform.Random.NextDouble() < HouseRules.DutyChance(faction);
		order.OnDuty = onDuty;
		GuestModel guest = new GuestModel { DisplayName = name, Species = species, Faction = faction, Order = order, SeatIndex = seat, OnDuty = onDuty };
		order.GuestId = guest.Id;
		order.GuestName = name;
		order.Species = species;
		order.Faction = faction;
		_guests.Add(guest);
		GuestArrived?.Invoke(guest);
		return guest;
	}

	/// <summary>The guest has reached the seat and wants to order.</summary>
	public void Seated(GuestModel guest)
	{
		if (guest.State == GuestState.Arriving)
		{
			SetState(guest, GuestState.WantsToOrder);
		}
	}

	/// <summary>The player took the order.</summary>
	public void AcceptOrder(GuestModel guest)
	{
		if (guest.State != GuestState.WantsToOrder)
		{
			return;
		}

		_openOrders.Add(guest.Order);
		SetState(guest, GuestState.WaitingForDrink);
		PlayerState.Record("bestellung_aufgenommen", $"Bestellung von {guest.DisplayName} aufgenommen.", guest.Tags());
	}

	/// <summary>
	/// Serves a drink: the selected one, else one made for this guest, else any drink.
	/// Pays the tip, changes the standing of the guest's faction and remembers the deed.
	/// </summary>
	public ServeResult Serve(GuestModel guest)
	{
		if (guest.State != GuestState.WaitingForDrink)
		{
			return new ServeResult(null, null);
		}

		int slot = PickDrinkSlot(guest);
		if (slot < 0)
		{
			return new ServeResult(null, null);
		}

		ItemStack drink = PlayerState.Inventory.TakeSlot(slot);
		DrinkRating rating = DrinkMixer.Rate(guest.Order, drink);
		_openOrders.Remove(guest.Order);
		int week = GameSession.Clock.Week;
		HouseRule broken = HouseRules.Violation(week, guest, drink);
		int fine = 0;
		if (broken != null)
		{
			// Rule broken: the guest pays nothing, a warning, and the guest says so. The third warning of a shift costs a fine.
			rating = new DrinkRating(Math.Min(rating.Score, 20), "schlecht", broken.Complaint, 0, rating.SpeciesProblem, Paid: 0);
			Stats.RuleBreaks++;
			ReputationService.State.ChangeGastrecht(-2, "Verstoß gegen die Hausordnung: " + broken.Title);
			if (EventLibrary.TryFaction(guest.Faction, out Faction offended))
			{
				ReputationService.State.Change(offended, -2, $"{guest.DisplayName}: {broken.Title}", applyRivalry: false);
			}
			if (Stats.RuleBreaks % BarShiftStats.WarningsBeforeFine == 0)
			{
				fine = BarShiftStats.FineAmount;
				Stats.Fines += fine;
				PlayerState.AddCredits(-fine, "Bußgeld der Hafenaufsicht (Hausordnung)", LedgerCategory.Strafen);
				MemoryService.ChangeWanted(5, "Wiederholte Verstöße gegen die Hausordnung");
			}
		}
		else
		{
			Stats.Served++;
			if (rating.Band == "perfekt")
			{
				Stats.Perfect++;
			}
			else if (rating.Band == "schlecht")
			{
				Stats.Bad++;
			}
		}
		if (rating.Paid > 0)
		{
			PlayerState.AddCredits(rating.Paid, $"{drink.DisplayName} an {guest.DisplayName}", LedgerCategory.Verkauf);
			Stats.Sales += rating.Paid;
		}
		// Lamps and decoration: happy guests tip more.
		rating = rating with { Tip = Economy.WithTipBonus(rating.Tip) };
		if (rating.Tip > 0)
		{
			PlayerState.AddCredits(rating.Tip, "Trinkgeld von " + guest.DisplayName, LedgerCategory.Trinkgeld);
			Stats.Tips += rating.Tip;
		}

		// Carried calmly (the tray never wobbled hard): a little extra.
		int steady = broken == null && Tray.CarriedCalmly(drink) ? Tray.SteadyBonus : 0;
		if (steady > 0)
		{
			PlayerState.AddCredits(steady, "Ruhige Hand – " + guest.DisplayName, LedgerCategory.Trinkgeld);
			Stats.Tips += steady;
		}

		if (broken == null && EventLibrary.TryFaction(guest.Faction, out Faction faction))
		{
			if (rating.Score >= 90)
			{
				ReputationService.State.Change(faction, 1, $"{guest.DisplayName} war begeistert ({drink.DisplayName})", applyRivalry: false);
			}
			else if (rating.Score < 40)
			{
				ReputationService.State.Change(faction, -1, $"{guest.DisplayName} war enttäuscht ({drink.DisplayName})", applyRivalry: false);
			}
		}

		List<string> tags = guest.Tags();
		tags.Add("rezept:" + (drink.Get("recipe") is { Length: > 0 } recipe ? recipe : "eigenkreation"));
		tags.Add("bewertung:" + rating.Band);
		foreach (string effect in (drink.Get("effekte") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
		{
			tags.Add("wirkung:" + effect);
		}

		if (broken != null)
		{
			tags.Add("verstoss:" + broken.Id);
			PlayerState.Record("regelverstoss", $"{drink.DisplayName} an {guest.DisplayName} serviert – verstößt gegen: {broken.Title}.", tags, witnessed: true);
		}
		PlayerState.Record("serviert", $"{drink.DisplayName} an {guest.DisplayName} serviert ({rating.Band}).", tags);
		SetState(guest, GuestState.Drinking);
		guest.DrinkingLeft = DrinkingTime;
		return new ServeResult(drink, rating, broken, Stats.RuleBreaks, fine, steady);
	}

	/// <summary>
	/// The player refuses to serve this guest. Right if the order cannot be served without breaking a house rule
	/// (<see cref="HouseRules.MustRefuse"/>): the house is respected. Wrong otherwise: the guest is insulted.
	/// Either way the guest leaves.
	/// </summary>
	public RefuseResult Refuse(GuestModel guest)
	{
		if (guest.State is not (GuestState.WantsToOrder or GuestState.WaitingForDrink))
		{
			return new RefuseResult(false, "");
		}
		bool justified = HouseRules.MustRefuse(GameSession.Clock.Week, guest);
		string tag = justified ? "zu_recht" : "ohne_grund";
		if (justified)
		{
			Stats.RefusedRight++;
			ReputationService.State.ChangeGastrecht(1, "Hausordnung eingehalten: " + guest.DisplayName + " abgewiesen");
			if (EventLibrary.TryFaction(guest.Faction, out Faction respected))
			{
				ReputationService.State.Change(respected, 1, $"{guest.DisplayName}: Hausordnung eingehalten", applyRivalry: false);
			}
			PlayerState.Record("verweigert", $"{guest.DisplayName} zu Recht abgewiesen (Hausordnung).", guest.Tags().Append("verweigert:" + tag).ToList());
		}
		else
		{
			Stats.RefusedWrong++;
			ReputationService.State.ChangeGastrecht(-1, "Gast ohne Grund abgewiesen: " + guest.DisplayName);
			if (EventLibrary.TryFaction(guest.Faction, out Faction insulted))
			{
				ReputationService.State.Change(insulted, -1, $"{guest.DisplayName} wurde ohne Grund abgewiesen", applyRivalry: false);
			}
			PlayerState.Record("verweigert", $"{guest.DisplayName} ohne Grund abgewiesen.", guest.Tags().Append("verweigert:" + tag).ToList(), witnessed: true);
		}
		Leave(guest);
		return new RefuseResult(justified, justified
			? $"{guest.DisplayName} murrt, nickt aber: Hausordnung ist Hausordnung."
			: $"{guest.DisplayName} fühlt sich beleidigt. Es gab keinen Grund, das Getränk zu verweigern.");
	}

	// ---- small talk (phase 5) ----

	/// <summary>Can the Wirt chat with this guest? (seated, not chatted yet, did not just catch him stealing)</summary>
	public bool CanChat(GuestModel guest) =>
		_guests.Contains(guest) && !guest.Chatted && !guest.Suspicious
		&& guest.State is GuestState.WantsToOrder or GuestState.WaitingForDrink or GuestState.Drinking;

	/// <summary>Starts the small talk (once per guest). Call <see cref="GuestChat.Finish"/> when the window closes.</summary>
	public GuestChat StartChat(GuestModel guest)
	{
		if (!CanChat(guest))
		{
			return null;
		}
		guest.Chatted = true;
		return new GuestChat(guest);
	}

	// ---- pickpocketing (phase 5) ----

	private readonly Dictionary<GameEventDef, GuestModel> _caught = new Dictionary<GameEventDef, GuestModel>();

	/// <summary>Can the Wirt try to pick this guest's pocket right now? (seated, not robbed, not warned)</summary>
	public bool CanPickpocket(GuestModel guest) => _guests.Contains(guest) && Pickpocket.CanTry(guest);

	/// <summary>
	/// Starts an attempt. <paramref name="witnesses"/>: other guests close by; <paramref name="watchNearby"/>:
	/// a Sternenwacht guest close by (both counted by the frontend, which knows where the figures are).
	/// </summary>
	public PickpocketAttempt BeginPickpocket(GuestModel guest, int witnesses, bool watchNearby) =>
		CanPickpocket(guest) ? Pickpocket.Begin(guest, witnesses, watchNearby) : null;

	/// <summary>
	/// Call every frame while the attempt runs. <paramref name="holding"/>: the key is held (hand in the pocket).
	/// When <see cref="PickpocketAttempt.Result"/> is set it is over; on "caught" show <see cref="PickpocketResult.CaughtEvent"/>.
	/// </summary>
	public void UpdatePickpocket(PickpocketAttempt attempt, double delta, bool holding)
	{
		if (attempt == null || attempt.Done)
		{
			return;
		}
		Pickpocket.Update(attempt, delta, holding);
		if (attempt.Result?.CaughtEvent != null)
		{
			_caught[attempt.Result.CaughtEvent] = attempt.Guest;
		}
	}

	/// <summary>Loot stage: takes the thing at <paramref name="index"/> from the open pocket (costs its time).</summary>
	public bool TakeFromPocket(PickpocketAttempt attempt, int index)
	{
		if (attempt == null)
		{
			return false;
		}
		bool took = Pickpocket.Take(attempt, index);
		if (attempt.Result?.CaughtEvent != null)
		{
			_caught[attempt.Result.CaughtEvent] = attempt.Guest;
		}
		return took;
	}

	/// <summary>Loot stage: pulls the hand out with what was taken – the loot is paid out.</summary>
	public void LeavePocket(PickpocketAttempt attempt)
	{
		if (attempt != null)
		{
			Pickpocket.Leave(attempt);
		}
	}

	public void AbortPickpocket(PickpocketAttempt attempt)
	{
		if (attempt != null)
		{
			Pickpocket.Abort(attempt);
		}
	}

	/// <summary>
	/// An event conversation ended. If it was the "Erwischt!" talk with a guest, the guest leaves –
	/// unless the Wirt talked his way out ("rausgeredet"), then the guest stays but keeps a hand on the pocket.
	/// </summary>
	internal void OnEventResolved(GameEventDef def, string outcomeId)
	{
		if (def == null || !_caught.Remove(def, out GuestModel guest) || !_guests.Contains(guest))
		{
			return;
		}
		if (outcomeId != "rausgeredet")
		{
			Leave(guest);
		}
	}

	/// <summary>The guest goes now.</summary>
	public void Leave(GuestModel guest, bool annoyed = false)
	{
		if (guest.State == GuestState.Leaving)
		{
			return;
		}

		_openOrders.Remove(guest.Order);
		guest.State = GuestState.Leaving;
		_guests.Remove(guest);
		if (annoyed)
		{
			Stats.Left++;
			if (EventLibrary.TryFaction(guest.Faction, out Faction faction))
			{
				ReputationService.State.Change(faction, -1, $"{guest.DisplayName} hat zu lange gewartet", applyRivalry: false);
			}

			PlayerState.Record("warten_lassen", $"{guest.DisplayName} ist nach langem Warten gegangen.", guest.Tags());
		}

		GuestChanged?.Invoke(guest);
		GuestLeft?.Invoke(guest, annoyed);
	}

	private void UpdateGuest(GuestModel guest, double delta)
	{
		if (guest.State is GuestState.WantsToOrder or GuestState.WaitingForDrink)
		{
			guest.Patience -= delta;
			if (guest.Patience <= 0)
			{
				Leave(guest, annoyed: true);
			}
		}
		else if (guest.State == GuestState.Drinking)
		{
			guest.DrinkingLeft -= delta;
			if (guest.DrinkingLeft <= 0)
			{
				Leave(guest);
			}
		}
	}

	private void SetState(GuestModel guest, GuestState state)
	{
		guest.State = state;
		guest.PatienceMax = (state == GuestState.WantsToOrder ? OrderPatience : DrinkPatience) * PatienceFactor(GameSession.Clock.Week) * PatienceBonus;
		guest.Patience = guest.PatienceMax;
		GuestChanged?.Invoke(guest);
	}

	private static int PickDrinkSlot(GuestModel guest)
	{
		Inventory inventory = PlayerState.Inventory;
		if (inventory.SelectedStack?.ItemId == "getraenk")
		{
			return inventory.Selected;
		}

		var drinks = inventory.All().Where(s => s.Stack.ItemId == "getraenk").ToList();
		var mine = drinks.FirstOrDefault(s => s.Stack.Get("fuer") == guest.Id);
		return mine.Stack != null ? mine.Slot : (drinks.Count > 0 ? drinks[0].Slot : -1);
	}

	private static SpeciesDef PickSpecies()
	{
		int total = BarLibrary.Species.Sum(s => Math.Max(1, s.Weight));
		int roll = GamePlatform.Random.Range(1, total);
		foreach (SpeciesDef species in BarLibrary.Species)
		{
			roll -= Math.Max(1, species.Weight);
			if (roll <= 0)
			{
				return species;
			}
		}

		return BarLibrary.Species[0];
	}

	/// <summary>An order this species can actually be satisfied with.</summary>
	private static OrderTemplate PickOrder(SpeciesDef species)
	{
		List<OrderTemplate> fitting = BarLibrary.Orders.Where(o => DrinkMixer.Compatible(o, species)).ToList();
		if (fitting.Count == 0)
		{
			fitting = BarLibrary.Orders;
		}

		return fitting[GamePlatform.Random.Range(0, fitting.Count - 1)];
	}

	private string UniqueName(string name)
	{
		string candidate = name;
		int n = 2;
		while (_guests.Any(g => g.DisplayName == candidate))
		{
			candidate = $"{name} {n++}";
		}

		return candidate;
	}
}
