using System;
using System.Collections.Generic;

/// <summary>
/// The one door into the backend for the frontend (Godot scenes, a console test client, a server …).
/// It owns the parts that live per game (the guests) and hands out the rest of the game state.
/// The frontend should talk to this class and not reach into the services behind it.
/// </summary>
public sealed class StarCafeGame
{
	private static StarCafeGame _current;

	private StarCafeGame()
	{
		Guests = new GuestSimulation();
		GameSession.ShiftStarted += Guests.StartShift;
		GameSession.ShiftEnded += _ => Guests.Clear();
	}

	/// <summary>The running game. Created on first use, on the platform that is installed by then.</summary>
	public static StarCafeGame Current => _current ??= new StarCafeGame();

	/// <summary>Guests of the tavern: arrival, patience, orders, serving.</summary>
	public GuestSimulation Guests { get; }

	// ---- state (read) ----

	public GameClock Clock => GameSession.Clock;

	public ReputationState Reputation => ReputationService.State;

	public WorldState World => WorldService.State;

	public int Credits => PlayerState.Credits;

	public Inventory Inventory => PlayerState.Inventory;

	public IReadOnlyCollection<string> KnownRecipes => PlayerState.KnownRecipes;

	public bool HasAutosave => GameSession.HasAutosave;

	public string DescribeDate() => GameSession.DescribeDate();

	public string DescribeAutosave() => GameSession.DescribeAutosave();

	public IReadOnlyList<RadioNews> LastShiftRadio => GameSession.LastShiftRadio;

	public IReadOnlyList<LedgerEntry> LastShiftLedger => GameSession.LastShiftLedger;

	// ---- commands ----

	public void NewGame() => GameSession.NewGame();

	public bool Load(out string problem) => GameSession.LoadAutosave(out problem);

	public bool Save() => GameSession.Save();

	/// <summary>The new shift starts (after the shift-end screen).</summary>
	public void BeginShift() => GameSession.BeginShift();

	/// <summary>The week passes, the game is saved and <see cref="ShiftEnded"/> fires.</summary>
	public ShiftSummary EndShift() => GameSession.EndShift();

	/// <summary>Picks an event for the running shift, or null. <paramref name="exclude"/> holds events already used this shift.</summary>
	public GameEventDef PickEvent(bool ignoreCooldown = false, ISet<string> exclude = null) => EventService.Pick(ignoreCooldown, exclude);

	public int EventsPerShift() => EventService.EventsPerShift(Clock.ConjunctionShift);

	public EventResolution ResolveEvent(GameEventDef def, EventOutcomeDef outcome) => EventService.Resolve(def, outcome);

	// ---- notifications ----

	public event Action ShiftStarted
	{
		add => GameSession.ShiftStarted += value;
		remove => GameSession.ShiftStarted -= value;
	}

	public event Action<ShiftSummary> ShiftEnded
	{
		add => GameSession.ShiftEnded += value;
		remove => GameSession.ShiftEnded -= value;
	}

	public event Action<int, string> CreditsChanged
	{
		add => PlayerState.CreditsChanged += value;
		remove => PlayerState.CreditsChanged -= value;
	}
}
