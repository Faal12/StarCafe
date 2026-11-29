using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Frontend of a tavern brawl: waits until the event window is closed, then puts the fighters on the floor
/// (<see cref="BrawlFight"/>). The rules (outcome, standing, deeds) are in <c>BrawlService</c> in the backend.
/// </summary>
public static class BrawlLauncher
{
	/// <summary>The backend queued a brawl: start it as soon as no event window is open.</summary>
	public static void OnRequested(GameEventDef def, bool startedByPlayer)
	{
		if (Engine.GetMainLoop() is not SceneTree tree)
		{
			StarCafeGame.Current.BrawlCancelled();
			return;
		}
		if (EventPanel.IsOpen)
		{
			// The window unpauses the game when it closes; look again shortly.
			tree.CreateTimer(0.2, processAlways: true).Timeout += () => OnRequested(def, startedByPlayer);
			return;
		}
		if (tree.GetFirstNodeInGroup("Player") is not Player player || player.GetParent() == null)
		{
			StarCafeGame.Current.BrawlCancelled();
			return;
		}
		player.GetParent().AddChild(new BrawlFight(def, startedByPlayer));
	}
}

/// <summary>One running brawl: spawns the opponents, watches who is still standing, ends with an outcome.</summary>
public partial class BrawlFight : Node2D
{
	private readonly GameEventDef _def;

	private readonly bool _startedByPlayer;

	private readonly List<Brawler> _opponents = new List<Brawler>();

	private Brawler _main;

	private int _witnesses;

	private bool _done;

	public IReadOnlyList<Brawler> Opponents => _opponents.Where(b => GodotObject.IsInstanceValid(b) && !b.OutOfFight).ToList();

	public BrawlFight()
	{
	}

	public BrawlFight(GameEventDef def, bool startedByPlayer)
	{
		_def = def;
		_startedByPlayer = startedByPlayer;
	}

	public override void _Ready()
	{
		Name = "Schlaegerei";
		if (_def == null || GetTree().GetFirstNodeInGroup("Player") is not Player player)
		{
			StarCafeGame.Current.BrawlCancelled();
			QueueFree();
			return;
		}
		EventSpeaker speaker = _def.Speaker;
		Vector2 at = player.GlobalPosition + new Vector2(player.GlobalPosition.X > 936f ? -120f : 120f, -10f);
		_main = Spawn(speaker.Name, speaker.Faction, speaker.Strength, ally: false, at);

		// Friends of the same faction jump in: strong speakers have one, mercenaries always bring one more.
		GuestDirector director = GetParent().GetNodeOrNull<GuestDirector>("Guests");
		List<Guest> guests = director?.Guests.Where(g => GodotObject.IsInstanceValid(g) && g.Current != GuestState.Leaving).ToList() ?? new List<Guest>();
		int allies = (speaker.Strength >= 2 ? 1 : 0) + (speaker.Faction == "Soeldner" ? 1 : 0);
		foreach (Guest friend in guests.Where(g => !string.IsNullOrEmpty(speaker.Faction) && g.Faction == speaker.Faction).Take(allies).ToList())
		{
			Vector2 position = friend.GlobalPosition;
			string name = friend.DisplayName;
			guests.Remove(friend);
			StarCafeGame.Current.Guests.Leave(friend.Model);
			friend.QueueFree();
			Spawn(name, speaker.Faction, 1, ally: true, position);
		}
		_witnesses = guests.Count;

		if (PlayerCombat.Instance != null)
		{
			PlayerCombat.Instance.Fainted += OnPlayerFainted;
		}
		CombatFx.Shake(player.Camera, 5f, 6);
		StarCafeGame.Current.BrawlStarted(_def);
		InventoryHud.Toast(_startedByPlayer ? $"Schlägerei mit {speaker.Name}! (Linksklick/Leertaste)" : $"{speaker.Name} geht auf dich los! (Linksklick/Leertaste)", new Color(1f, 0.6f, 0.4f));
		VoiceQueue.Enqueue(FlokiAdvisor.Name, _startedByPlayer ? "Chef! Nicht die guten Stühle!" : "Chef, Deckung! Und dann – na ja – zurückhauen.");
	}

	private Brawler Spawn(string name, string faction, int strength, bool ally, Vector2 at)
	{
		Brawler brawler = Brawler.Create(name, faction, strength, ally);
		brawler.GlobalPosition = at;
		GetParent().AddChild(brawler);
		_opponents.Add(brawler);
		return brawler;
	}

	public override void _Process(double delta)
	{
		if (_done || _main == null)
		{
			return;
		}
		bool mainGone = !GodotObject.IsInstanceValid(_main);
		if (_main.KnockedOut || (mainGone && !_main.Fled))
		{
			Finish(ConversationActions.Sieg);
		}
		else if (_main.Fled)
		{
			Finish(ConversationActions.Flucht);
		}
	}

	private void OnPlayerFainted()
	{
		Finish(ConversationActions.Niederlage);
	}

	private void Finish(string result)
	{
		if (_done)
		{
			return;
		}
		_done = true;
		if (PlayerCombat.Instance != null)
		{
			PlayerCombat.Instance.Fainted -= OnPlayerFainted;
		}
		// Without their leader the others give up.
		foreach (Brawler other in _opponents.Where(b => GodotObject.IsInstanceValid(b) && !b.OutOfFight))
		{
			other.Escape();
		}
		BrawlEnd end = StarCafeGame.Current.FinishBrawl(_def, result, _startedByPlayer, _witnesses);
		// After fainting the player is carried to bed first.
		double wait = result == ConversationActions.Niederlage ? 3.4 : 1.6;
		GetTree().CreateTimer(wait).Timeout += () =>
		{
			EventPanel.ShowAftermath(_def, end.Outcome, end.Resolution);
			QueueFree();
		};
	}

	public override void _ExitTree()
	{
		if (PlayerCombat.Instance != null)
		{
			PlayerCombat.Instance.Fainted -= OnPlayerFainted;
		}
		if (!_done)
		{
			// The scene went away in the middle of the fight: the backend must not wait for it any longer.
			StarCafeGame.Current.BrawlCancelled();
		}
	}
}
