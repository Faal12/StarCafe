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

	public int SeatIndex { get; init; } = -1;

	public GuestState State { get; internal set; } = GuestState.Arriving;

	public double Patience { get; internal set; }

	public double PatienceMax { get; internal set; }

	/// <summary>1 = just started waiting, 0 = about to leave.</summary>
	public double PatienceFraction => PatienceMax <= 0 ? 1 : Math.Clamp(Patience / PatienceMax, 0, 1);

	internal double DrinkingLeft { get; set; }

	/// <summary>Tags describing this guest for deeds and NPC memory.</summary>
	public List<string> Tags()
	{
		List<string> tags = new List<string> { "gast:" + DisplayName, "spezies:" + (Species?.Id ?? "?") };
		if (!string.IsNullOrEmpty(Faction))
		{
			tags.Add("fraktion:" + Faction);
		}
		return tags;
	}
}

/// <summary>Result of serving a guest. <see cref="Drink"/> is null if the player had nothing to serve.</summary>
public sealed record ServeResult(ItemStack Drink, DrinkRating Rating)
{
	public bool Served => Drink != null;
}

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
	}

	/// <summary>The shift is over: everyone is gone without any fuss.</summary>
	public void Clear()
	{
		_guests.Clear();
		_openOrders.Clear();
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
		_spawnTimer = (SpawnDelayMin + (SpawnDelayMax - SpawnDelayMin) * GamePlatform.Random.NextDouble()) * (conjunction ? 0.6 : 1.0);
		int limit = conjunction ? MaxGuestsConjunction : MaxGuests;
		if (_guests.Count < limit && powerOn)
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
		GuestModel guest = new GuestModel { DisplayName = name, Species = species, Faction = faction, Order = order, SeatIndex = seat };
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
		if (rating.Tip > 0)
		{
			PlayerState.AddCredits(rating.Tip, "Trinkgeld von " + guest.DisplayName);
		}

		if (EventLibrary.TryFaction(guest.Faction, out Faction faction))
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

		PlayerState.Record("serviert", $"{drink.DisplayName} an {guest.DisplayName} serviert ({rating.Band}).", tags);
		SetState(guest, GuestState.Drinking);
		guest.DrinkingLeft = DrinkingTime;
		return new ServeResult(drink, rating);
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
		guest.PatienceMax = state == GuestState.WantsToOrder ? OrderPatience : DrinkPatience;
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
