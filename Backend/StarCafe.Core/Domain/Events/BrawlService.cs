using System;
using System.Collections.Generic;

namespace StarCafe.Core.Domain.Events;

/// <summary>What a finished brawl leads to: the event's outcome and what it did to the world.</summary>
public sealed record BrawlEnd(EventOutcomeDef Outcome, EventResolution Resolution);

/// <summary>
/// Tavern brawls that come out of event conversations ("Angreifen", or an angry speaker attacking). The rules live here;
/// the frontend draws the fight. Flow: <see cref="Queue"/> → the frontend starts the fight when the event window is closed
/// and reports <see cref="Started"/> → when it is over it calls <see cref="Finish"/> with <c>sieg</c>, <c>niederlage</c> or
/// <c>flucht</c>, which records the deed and resolves the event outcome. Nobody dies: guests go down k.o., the player faints.
/// </summary>
internal static class BrawlService
{
	private static bool _pending;

	private static bool _running;

	/// <summary>A brawl was queued; the frontend should start it as soon as no event window is open.</summary>
	public static event Action<GameEventDef, bool> FightRequested;

	/// <summary>A brawl started (true) or ended (false); the text is the main opponent.</summary>
	public static event Action<bool, string> Changed;

	/// <summary>A brawl is waiting or running (no new events, no elevator rides meanwhile).</summary>
	public static bool IsActive => _pending || _running;

	/// <summary>Prepares a brawl.</summary>
	public static void Queue(GameEventDef def, bool startedByPlayer)
	{
		_pending = true;
		FightRequested?.Invoke(def, startedByPlayer);
	}

	/// <summary>The frontend put the fighters on the floor.</summary>
	public static void Started(GameEventDef def)
	{
		_pending = false;
		_running = true;
		Changed?.Invoke(true, def.Speaker.Name);
	}

	/// <summary>The frontend could not start the fight (no player, scene changed).</summary>
	public static void Cancel()
	{
		_pending = false;
		_running = false;
	}

	/// <summary>The fight is over: remembers it and works out the event's outcome.</summary>
	public static BrawlEnd Finish(GameEventDef def, string result, bool startedByPlayer, int witnesses)
	{
		_pending = false;
		_running = false;
		EventSpeaker speaker = def.Speaker;
		List<string> tags = new List<string> { result, "gegner:" + speaker.Name, "ereignis:" + def.Id, "angefangen:" + (startedByPlayer ? "wirt" : "gast") };
		if (!string.IsNullOrEmpty(speaker.Faction))
		{
			tags.Add("fraktion:" + speaker.Faction);
		}
		string how = result switch
		{
			ConversationActions.Sieg => $"{speaker.Name} k.o. geschlagen",
			ConversationActions.Flucht => $"{speaker.Name} in die Flucht geschlagen",
			_ => $"gegen {speaker.Name} k.o. gegangen",
		};
		PlayerState.Record("schlaegerei", "Schlägerei im Schankraum: " + how + ".", tags, witnessed: witnesses > 0);
		Changed?.Invoke(false, speaker.Name);
		EventOutcomeDef outcome = ConversationActions.BrawlOutcome(def, result);
		return new BrawlEnd(outcome, EventService.Resolve(def, outcome));
	}
}
