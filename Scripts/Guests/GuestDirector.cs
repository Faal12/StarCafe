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

	/// <summary>Where guests enter and leave: the opening bottom left, under the front edge of the hall.</summary>
	public static Vector2 Entrance = new Vector2(300f, 1010f);

	/// <summary>The free strip in front of the tables (bottom of the hall).</summary>
	public const float AisleY = 860f;

	/// <summary>The free aisles between the four columns of tables (x).</summary>
	public static readonly float[] Aisles = { 388f, 905f, 1470f };

	/// <summary>
	/// A seated guest is sorted this far below the seat: just in front of the own table (its chair feet end
	/// ≈ 20–50 px under the seat), so the chair back does not hide the guest, but still behind the next table.
	/// Walking guests are sorted by their feet as usual.
	/// </summary>
	public const float SeatedLift = 50f;

	/// <summary>The aisle closest to a seat.</summary>
	public static float AisleFor(float x)
	{
		float best = Aisles[0];
		foreach (float aisle in Aisles)
		{
			if (Mathf.Abs(aisle - x) < Mathf.Abs(best - x))
			{
				best = aisle;
			}
		}
		return best;
	}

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

	/// <summary>Path from a seat back to the entrance: sideways into the nearest aisle, down, along the front strip, out.</summary>
	public static IReadOnlyList<Vector2> ExitPath(Vector2 from)
	{
		float aisle = AisleFor(from.X);
		return new[] { new Vector2(aisle, from.Y), new Vector2(aisle, AisleY), new Vector2(Entrance.X, AisleY), Entrance };
	}

	/// <summary>Path from the entrance to a seat: along the front strip, up the nearest aisle, sideways onto the chair.</summary>
	public static IReadOnlyList<Vector2> EntryPath(Vector2 seat)
	{
		float aisle = AisleFor(seat.X);
		return new[] { new Vector2(Entrance.X, AisleY), new Vector2(aisle, AisleY), new Vector2(aisle, seat.Y), seat };
	}

	private void OnGuestArrived(GuestModel model)
	{
		Guest guest = new Guest { Position = Entrance };
		guest.Setup(model);
		_figures[model.Id] = guest;
		AddChild(guest);
		Vector2 target = _seats[model.SeatIndex];
		guest.WalkIn(EntryPath(target));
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
