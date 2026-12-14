using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core;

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
		GameSession.ShiftStarted += StartEventShift;
		GameSession.ShiftEnded += _ => Guests.Clear();
	}

	/// <summary>The running game. Created on first use, on the platform that is installed by then.</summary>
	public static StarCafeGame Current => _current ??= new StarCafeGame();

	private readonly HashSet<string> _usedThisShift = new HashSet<string>();

	/// <summary>When events come (budget per shift, calm-play clock). See <see cref="EventScheduler"/>.</summary>
	public EventScheduler EventSchedule { get; } = new EventScheduler();

	/// <summary>Guests of the tavern: arrival, patience, orders, serving.</summary>
	public GuestSimulation Guests { get; }

	// ---- state (read) ----

	/// <summary>The house rules in force this week (the rule book on the counter shows them).</summary>
	public IReadOnlyList<HouseRule> ActiveHouseRules => HouseRules.Active(Clock.Week);

	/// <summary>What happened at the bar in the running (or just ended) shift.</summary>
	public BarShiftStats BarStats => Guests.Stats;

	// ---- fame of the tavern (see Domain/Guests/Fame.cs) ----

	/// <summary>How well known the tavern is, 0–100.</summary>
	public int Fame => Domain.Guests.Fame.Value;

	/// <summary>The current fame level ("Geheimtipp": 6 guests an evening, 3 at once).</summary>
	public FameLevel FameLevel => Domain.Guests.Fame.Level;

	/// <summary>The next level up, null at the top.</summary>
	public FameLevel NextFameLevel => Domain.Guests.Fame.NextLevel;

	public IReadOnlyList<FameLevel> FameLevels => Domain.Guests.Fame.Levels;

	/// <summary>Fame at the end of the last weeks (current value last).</summary>
	public IReadOnlyList<int> FameHistory => Domain.Guests.Fame.History;

	/// <summary>Word of mouth of the running shift ("3× Perfekter Drink +6"); counts at the end of the week.</summary>
	public IReadOnlyList<FameNote> FameNotes => Domain.Guests.Fame.Notes;

	/// <summary>Sum of this shift's word of mouth (before the weekly limit).</summary>
	public int FamePending => Domain.Guests.Fame.Pending;

	/// <summary>What the last week end did to the fame (null before the first one).</summary>
	public FameReport LastFameReport => Domain.Guests.Fame.LastReport;

	/// <summary>Tonight's guests: how many, how many at once, when and from which faction.</summary>
	public EveningPlan Evening => Guests.Evening;

	/// <summary>Where the evening stands: arrived, at the door, inside, phase, over.</summary>
	public EveningStatus EveningStatus => Guests.Status;

	public GameClock Clock => GameSession.Clock;

	public ReputationState Reputation => ReputationService.State;

	public WorldState World => WorldService.State;

	public int Credits => PlayerState.Credits;

	public Inventory Inventory => PlayerState.Inventory;

	public IReadOnlyCollection<string> KnownRecipes => PlayerState.KnownRecipes;

	public bool HasAutosave => GameSession.HasAutosave;


	/// <summary>Deeds the world remembers (served, spilled, stolen …), newest last.</summary>
	public IReadOnlyList<Deed> Deeds => PlayerState.Deeds;

	public string DescribeDate() => GameSession.DescribeDate();

	public string DescribeAutosave() => GameSession.DescribeAutosave();

	// ---- prologue and the hero's name ----

	/// <summary>The hero's name typed in the prologue; empty until then (and in old saves).</summary>
	public string PlayerName => HeroName.Current;

	/// <summary>The name to show or say: the hero's name, or "Chef" if there is none.</summary>
	public string PlayerNameOrFallback => HeroName.HasName ? HeroName.Current : HeroName.Fallback;

	public int PlayerNameMaxLength => HeroName.MaxLength;

	/// <summary>Checks and sets the hero's name ("renat" → "Renat"). False with a reason for the player.</summary>
	public bool SetPlayerName(string input, out string problem) => HeroName.TrySet(input, out problem);

	/// <summary>Checks a name without setting it (for the input field while typing).</summary>
	public bool CheckPlayerName(string input, out string name, out string problem) => HeroName.TryNormalize(input, out name, out problem);

	/// <summary>The script of the prologue (Data/Story/prolog.json); texts with {name} via <see cref="PrologueStep.TextWith"/>.</summary>
	public IReadOnlyList<PrologueStep> PrologueSteps => Prologue.Steps;

	/// <summary>What is wrong with the prologue file (empty when all is fine).</summary>
	public IReadOnlyList<string> PrologueProblems => Prologue.Problems;

	/// <summary>A new round of haggling for Floki on Thessk (Data/Story/handel.json).</summary>
	public Haggle StartHaggle() => new Haggle();

	/// <summary>True when the haggling can be a free conversation with the AI (Gemini with a key).</summary>
	public bool HaggleChatAvailable => HaggleChat.Available;

	/// <summary>Haggling as a conversation: the AI plays Schnorr (Data/Story/schnorr_prompt.txt).</summary>
	public HaggleChat StartHaggleChat(string heroName) => new HaggleChat(heroName);

	/// <summary>The AI haggling ended in a deal: what is left becomes the start credits (new game only).</summary>
	public void ApplyHaggleChat(HaggleChat chat)
	{
		if (chat == null || !chat.Done)
		{
			return;
		}
		PlayerState.SetStartCredits(chat.CreditsAfter);
		PlayerState.Record("vorgeschichte", $"Floki auf dem Schwarzmarkt von Thessk für ₡{chat.Price} gekauft – im Gespräch mit Schnorr ausgehandelt.");
		Economy.RaiseChanged();
	}

	/// <summary>
	/// The deal is made: what is left of the money becomes the credits the tavern starts with, and the world
	/// remembers what Floki cost. Only for a new game, not when the intro is watched again.
	/// </summary>
	public void ApplyHaggle(Haggle haggle)
	{
		if (haggle == null || !haggle.Done)
		{
			return;
		}
		PlayerState.SetStartCredits(haggle.CreditsAfter);
		PlayerState.Record("vorgeschichte", $"Floki auf dem Schwarzmarkt von Thessk für ₡{haggle.Price} gekauft.");
		Economy.RaiseChanged();
	}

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

	/// <summary>Plans the events of a new shift (also called when the tavern scene starts).</summary>
	public void StartEventShift()
	{
		_usedThisShift.Clear();
		EventSchedule.StartShift(EventService.EventsPerShift(Clock.ConjunctionShift));
	}

	/// <summary>
	/// Call every frame. Returns the event to show now, or null. <paramref name="uiBusy"/>: a window is open, the game is
	/// paused or the player is in the lift (the frontend knows that); tasks, brawls and other decks are checked here.
	/// The pacing rules are in <see cref="EventScheduler"/>.
	/// </summary>
	public GameEventDef NextEvent(double delta, bool uiBusy)
	{
		if (GamePlatform.Environment.Get("STARCAFE_NO_EVENTS") == "1")
		{
			return null;
		}
		bool busy = uiBusy || IsTaskActive || IsBrawlActive || !GamePlatform.Host.PlayerInTavern;
		if (!EventSchedule.Update(delta, busy))
		{
			return null;
		}
		GameEventDef def = EventService.Pick(ignoreCooldown: false, _usedThisShift);
		if (def == null)
		{
			EventSchedule.GiveBack(); // nothing eligible right now: the shift keeps its event for later
			return null;
		}
		_usedThisShift.Add(def.Id);
		return def;
	}

	/// <summary>Debug (Ctrl+Shift+E): an event right now, ignoring pacing and cooldowns. <c>STARCAFE_EVENT=id</c> picks exactly that one.</summary>
	public GameEventDef DebugEvent()
	{
		string forced = GamePlatform.Environment.Get("STARCAFE_EVENT");
		return string.IsNullOrWhiteSpace(forced)
			? EventService.Pick(ignoreCooldown: true)
			: EventLibrary.Events.FirstOrDefault(e => e.Id == forced.Trim());
	}

	public EventResolution ResolveEvent(GameEventDef def, EventOutcomeDef outcome)
	{
		EventResolution resolution = EventService.Resolve(def, outcome);
		Guests.OnEventResolved(def, outcome?.Id);
		return resolution;
	}

	// ---- player ----

	/// <summary>Books money (may take the credits below zero: debts). The category groups it in the week report.</summary>
	public void AddCredits(int amount, string reason, LedgerCategory category = LedgerCategory.Sonstiges) => PlayerState.AddCredits(amount, reason, category);

	/// <summary>Pays only if the player can afford it.</summary>
	public bool TrySpend(int amount, string reason, LedgerCategory category = LedgerCategory.Sonstiges) => PlayerState.TrySpend(amount, reason, category);

	public bool KnowsRecipe(string id) => PlayerState.KnowsRecipe(id);

	/// <summary>True if the recipe was new.</summary>
	public bool LearnRecipe(RecipeDef recipe) => PlayerState.LearnRecipe(recipe);

	/// <summary>Remembers something the player did.</summary>
	public void Record(string kind, string text, IEnumerable<string> tags = null, bool witnessed = false) => PlayerState.Record(kind, text, tags, witnessed);

	// ---- economy: bottles, supplier, upgrades, debts ----

	public const int PortionsPerBottle = BarStock.PortionsPerBottle;

	/// <summary>A bottle counts as "running low" with this many portions or fewer left.</summary>
	public const int LowPortions = BarStock.LowPortions;

	/// <summary>Shelf space per ingredient, in bottles (on the shelf plus ordered).</summary>
	public const int MaxBottles = BarStock.MaxBottles;

	/// <summary>Bought from the supplier and kept in portions (false for free things and items like Alienschleim).</summary>
	public bool IsStocked(IngredientDef ingredient) => BarStock.IsStocked(ingredient);

	/// <summary>Ingredients bought on the market, in the order of the data file.</summary>
	public IEnumerable<IngredientDef> StockedIngredients => BarStock.StockedIngredients;

	/// <summary>Portions left on the shelf.</summary>
	public int Portions(string ingredientId) => BarStock.Portions(ingredientId);

	/// <summary>Bottles ordered that come with the night delivery.</summary>
	public int PendingBottles(string ingredientId) => BarStock.PendingBottles(ingredientId);

	/// <summary>How many more bottles may be ordered (shelf space).</summary>
	public int FreeShelf(string ingredientId) => BarStock.FreeShelf(ingredientId);

	/// <summary>Everything on its way with the night delivery (good, bottles, trader).</summary>
	public IReadOnlyList<Shipment> Shipments => BarStock.Shipments;

	// ---- market: traders of the factions, supply and demand ----

	/// <summary>All traders at the Kreuzweg (Data/Economy/traders.json).</summary>
	public IReadOnlyList<TraderDef> Traders => Market.Traders;

	public TraderDef Trader(string id) => Market.Trader(id);

	/// <summary>A trader with standing, loyalty, presence and why he does not sell (if so).</summary>
	public TraderStatus TraderStatus(string traderId) => Market.Status(traderId);

	/// <summary>Price of a bottle at a trader, with every factor that makes it (null if he does not sell it).</summary>
	public PriceQuote Quote(string traderId, string ingredientId, bool express = false) => Market.Quote(traderId, ingredientId, express);

	/// <summary>All offers for a good, those the Wirt can take first, then by price.</summary>
	public IReadOnlyList<PriceQuote> QuotesFor(string ingredientId, bool express = false) => Market.QuotesFor(ingredientId, express);

	/// <summary>The cheapest offer that can be taken now, or null.</summary>
	public PriceQuote BestQuote(string ingredientId, bool express = false) => Market.Best(ingredientId, express);

	/// <summary>Supply, demand, price level and price history of a good.</summary>
	public MarketGood MarketGood(string ingredientId) => Market.Good(ingredientId);

	/// <summary>Running market effects (decisions and news), newest first.</summary>
	public IReadOnlyList<ActiveMarketEffect> MarketEffects => Market.Effects;

	/// <summary>Weeks a running effect still lasts.</summary>
	public int MarketWeeksLeft(ActiveMarketEffect effect) => Market.WeeksLeft(effect);

	/// <summary>News of the last week change (for the ticker).</summary>
	public IReadOnlyList<string> MarketNews => Market.News;

	/// <summary>Chance that contraband in the night delivery is seized right now.</summary>
	public double SeizeChance => Market.SeizeChance;

	/// <summary>Buys bottles at a trader: night delivery, or express where offered. Paid now, never on credit.</summary>
	public StockOrderResult BuyBottles(string traderId, string ingredientId, int bottles, bool express) => Market.Order(traderId, ingredientId, bottles, express);

	/// <summary>Price of a bottle at the cheapest trader who sells it now (0 if nobody does).</summary>
	public int BottlePrice(IngredientDef ingredient, bool express = false) => Market.Best(ingredient?.Id, express)?.Price ?? 0;

	/// <summary>Quick reorder: buys at the cheapest trader who sells it now.</summary>
	public StockOrderResult OrderBottles(string ingredientId, int bottles, bool express)
	{
		PriceQuote best = Market.Best(ingredientId, express);
		return best == null
			? new StockOrderResult(false, express ? "Gerade liefert niemand per Express." : "Gerade verkauft dir niemand diese Ware.", 0)
			: Market.Order(best.Trader.Id, ingredientId, bottles, express);
	}

	/// <summary>All upgrades for the tavern (Data/Economy/upgrades.json).</summary>
	public IReadOnlyList<UpgradeDef> Upgrades => TavernUpgrades.All;

	public bool OwnsUpgrade(string id) => TavernUpgrades.Owns(id);

	/// <summary>Why the upgrade cannot be bought now, or null if it can.</summary>
	public string UpgradeBlocker(string id) => TavernUpgrades.Blocker(id);

	public bool BuyUpgrade(string id, out string message) => TavernUpgrades.TryBuy(id, out message);

	/// <summary>Costs at the end of this week: docking fee, energy, upkeep (interest comes on top if in debt).</summary>
	public int WeeklyCosts => Economy.WeeklyCosts;

	public const int DockingFee = Economy.DockingFee;

	public const int EnergyCost = Economy.EnergyCost;

	/// <summary>Weeks in a row in debt; from <see cref="DebtWeeksBeforeConsequences"/> on it costs Gastrecht every week.</summary>
	public int DebtWeeks => Economy.DebtWeeks;

	public const int DebtWeeksBeforeConsequences = Economy.DebtWeeksBeforeConsequences;

	/// <summary>The cash book of the running shift so far (newest last).</summary>
	public IReadOnlyList<LedgerEntry> Ledger => PlayerState.Ledger;

	/// <summary>The cash book of the last shift, grouped, with the night delivery (shift-end screen).</summary>
	public WeekReport LastWeekReport => Economy.LastReport;

	/// <summary>Bottles, orders, upgrades or the market changed.</summary>
	public event Action EconomyChanged
	{
		add => Economy.Changed += value;
		remove => Economy.Changed -= value;
	}

	// ---- tasks (e.g. the blackout) ----

	/// <summary>Registers a task kind that needs scenes (the frontend does this at start-up).</summary>
	public static void RegisterTask(string id, Func<GameTask> factory) => TaskService.Register(id, factory);

	/// <summary>Fired when a task ends and its event outcome has been resolved; the frontend shows the aftermath.</summary>
	public static event Action<GameEventDef, EventOutcomeDef, EventResolution> TaskOutcomeReached
	{
		add => TaskService.OutcomeReached += value;
		remove => TaskService.OutcomeReached -= value;
	}

	public bool IsTaskActive => TaskService.IsActive;

	public GameTask ActiveTask => TaskService.Active;

	public bool StartTask(GameEventDef def, EventTaskDef task) => TaskService.Start(def, task);

	public void UpdateTask(double delta) => TaskService.Update(delta);

	public bool ShouldFlokiComment() => EventService.ShouldFlokiComment();

	// ---- wanted level and memory ----

	/// <summary>Wanted level with the Sternenwacht, 0–100.</summary>
	public int Wanted => MemoryService.Wanted;

	/// <summary>Wanted level from which the Sternenwacht patrols more often.</summary>
	public const int WantedPatrols = MemoryService.Patrols;

	/// <summary>Wanted level from which a search of the tavern can happen.</summary>
	public const int WantedSearch = MemoryService.Search;

	/// <summary>"unauffällig", "beobachtet", "Lizenz in Gefahr" … for a wanted level.</summary>
	public static string WantedStage(int level) => MemoryService.WantedStage(level);

	/// <summary>(old, new, reason) when the wanted level changes (for the HUD).</summary>
	public event Action<int, int, string> WantedChanged
	{
		add => MemoryService.WantedChanged += value;
		remove => MemoryService.WantedChanged -= value;
	}

	/// <summary>Rumours that spread at the last shift end (for the shift-end screen).</summary>
	public IReadOnlyList<string> LastShiftRumors => MemoryService.LastShiftRumors;

	/// <summary>Change of the wanted level over the last shift (deeds and decay).</summary>
	public int LastShiftWantedChange => MemoryService.LastShiftWantedChange;

	/// <summary>What the factions know about the Wirt.</summary>
	public IReadOnlyList<Rumor> Rumors => MemoryService.Known;

	/// <summary>Short message for the player (e.g. the wanted level rose); the frontend shows it as a toast.</summary>
	public static event Action<string> Notice
	{
		add => GameNotices.Raised += value;
		remove => GameNotices.Raised -= value;
	}

	// ---- brawls ----

	/// <summary>A brawl is waiting or running.</summary>
	public bool IsBrawlActive => BrawlService.IsActive;

	/// <summary>A brawl was queued (the player attacked, or an angry speaker did); the frontend starts the fight once no event window is open.</summary>
	public static event Action<GameEventDef, bool> BrawlRequested
	{
		add => BrawlService.FightRequested += value;
		remove => BrawlService.FightRequested -= value;
	}

	/// <summary>A brawl started (true) or ended (false); the text is the main opponent (for a banner).</summary>
	public event Action<bool, string> BrawlChanged
	{
		add => BrawlService.Changed += value;
		remove => BrawlService.Changed -= value;
	}

	/// <summary>The frontend put the fighters on the floor.</summary>
	public void BrawlStarted(GameEventDef def) => BrawlService.Started(def);

	/// <summary>The fight could not be started.</summary>
	public void BrawlCancelled() => BrawlService.Cancel();

	/// <summary>The fight is over (<c>sieg</c>, <c>niederlage</c> or <c>flucht</c>): remembers it and returns the event's outcome.</summary>
	public BrawlEnd FinishBrawl(GameEventDef def, string result, bool startedByPlayer, int witnesses)
	{
		BrawlEnd end = BrawlService.Finish(def, result, startedByPlayer, witnesses);
		Guests.OnEventResolved(def, end.Outcome?.Id);
		return end;
	}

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

	public event Action<RecipeDef> RecipeDiscovered
	{
		add => PlayerState.RecipeDiscovered += value;
		remove => PlayerState.RecipeDiscovered -= value;
	}

	public event Action<int, string> CreditsChanged
	{
		add => PlayerState.CreditsChanged += value;
		remove => PlayerState.CreditsChanged -= value;
	}
}
