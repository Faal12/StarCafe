using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Frontend for the guest simulation (<see cref="GuestSimulation"/> in the backend): it draws a figure for every
/// guest who arrives, lets it walk through the airlock and along the middle aisle to a free seat
/// (Marker2D children of "GuestSeats") and out again. Who comes, when and what they want is decided by the backend.
/// </summary>
public partial class GuestDirector : Node2D
{
	[Export]
	public NodePath SeatsPath { get; set; } = new NodePath("../GuestSeats");

	[Export]
	public int MaxGuests { get; set; } = 4;

	[Export]
	public int MaxGuestsConjunction { get; set; } = 6;

	[Export]
	public float FirstGuestDelay { get; set; } = 4f;

	[Export]
	public float SpawnDelayMin { get; set; } = 18f;

	[Export]
	public float SpawnDelayMax { get; set; } = 36f;

	/// <summary>Where guests enter and leave.</summary>
	public static Vector2 Entrance = new Vector2(1060f, 1060f);

	/// <summary>The free aisle between the table rows.</summary>
	public const float AisleY = 640f;

	private readonly List<Vector2> _seats = new List<Vector2>();

	private readonly Dictionary<string, Guest> _figures = new Dictionary<string, Guest>();

	private static GuestSimulation Simulation => StarCafeGame.Current.Guests;

	public IEnumerable<Guest> Guests => _figures.Values;

	public override void _Ready()
	{
		BarLibrary.EnsureLoaded();
		Node seats = GetNodeOrNull(SeatsPath);
		if (seats != null)
		{
			foreach (Node child in seats.GetChildren())
			{
				if (child is Node2D marker)
				{
					_seats.Add(marker.GlobalPosition);
				}
			}
		}
		if (_seats.Count == 0)
		{
			GD.PushWarning("Gäste: keine Sitzplätze (Knoten GuestSeats) gefunden.");
		}

		GuestSimulation simulation = Simulation;
		simulation.SeatCount = _seats.Count;
		simulation.MaxGuests = MaxGuests;
		simulation.MaxGuestsConjunction = MaxGuestsConjunction;
		simulation.FirstGuestDelay = FirstGuestDelay;
		simulation.SpawnDelayMin = SpawnDelayMin;
		simulation.SpawnDelayMax = SpawnDelayMax;
		simulation.Clear();
		simulation.StartShift();
	}

	public override void _EnterTree()
	{
		Simulation.GuestArrived += OnGuestArrived;
		Simulation.GuestLeft += OnGuestLeft;
		Simulation.GuestChanged += OnGuestChanged;
		StarCafeGame.Current.ShiftEnded += OnShiftEnded;
		StarCafeGame.BrawlRequested += OnBrawlRequested;
	}

	public override void _ExitTree()
	{
		Simulation.GuestArrived -= OnGuestArrived;
		Simulation.GuestLeft -= OnGuestLeft;
		Simulation.GuestChanged -= OnGuestChanged;
		StarCafeGame.Current.ShiftEnded -= OnShiftEnded;
		StarCafeGame.BrawlRequested -= OnBrawlRequested;
		Simulation.Clear();
	}

	/// <summary>
	/// A guest who caught the Wirt stealing goes for him ("Erwischt!" → brawl): the fighter takes the guest's place,
	/// so the figure at the table disappears (the backend lets the guest leave when the brawl is over).
	/// </summary>
	private void OnBrawlRequested(GameEventDef def, bool startedByPlayer)
	{
		Guest figure = _figures.Values.FirstOrDefault(g => g.DisplayName == def?.Speaker?.Name);
		if (figure != null)
		{
			figure.Visible = false;
		}
	}

	public override void _Process(double delta)
	{
		// Nobody comes into a dark tavern.
		Simulation.Update(delta, DeckManager.PowerOn);
	}

	/// <summary>Spawns one guest right away (also used for testing).</summary>
	public Guest SpawnGuest()
	{
		GuestModel model = Simulation.Spawn();
		return model != null && _figures.TryGetValue(model.Id, out Guest figure) ? figure : null;
	}

	/// <summary>Path from a seat back to the airlock.</summary>
	public static IReadOnlyList<Vector2> ExitPath(Vector2 from)
	{
		return new[] { new Vector2(from.X, AisleY), new Vector2(Entrance.X, AisleY), Entrance };
	}

	private void OnGuestArrived(GuestModel model)
	{
		Guest guest = new Guest { Position = Entrance };
		guest.Setup(model);
		_figures[model.Id] = guest;
		AddChild(guest);
		Vector2 target = _seats[model.SeatIndex];
		guest.WalkIn(new[] { new Vector2(Entrance.X, AisleY), new Vector2(target.X, AisleY), target });
	}

	private void OnGuestLeft(GuestModel model, bool annoyed)
	{
		if (_figures.Remove(model.Id, out Guest guest))
		{
			guest.WalkOut(annoyed);
		}
	}

	private void OnGuestChanged(GuestModel model)
	{
		if (_figures.TryGetValue(model.Id, out Guest guest))
		{
			guest.Refresh();
		}
	}

	private void OnShiftEnded(ShiftSummary summary)
	{
		foreach (Guest guest in _figures.Values.ToList())
		{
			guest.QueueFree();
		}
		_figures.Clear();
	}
}
