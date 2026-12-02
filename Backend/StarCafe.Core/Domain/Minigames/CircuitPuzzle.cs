using System;
using System.Collections.Generic;

namespace StarCafe.Core.Domain.Minigames;

/// <summary>A tile of the circuit board.</summary>
public readonly record struct Cell(int X, int Y);

/// <summary>What one click on a tile did.</summary>
public readonly record struct CircuitMove(bool Rotated, int NewSparks, int NewlyPowered, bool Solved);

/// <summary>
/// Rules of the mini-game "Schaltkreis" (generator repair): a grid of conduit tiles. Every tile is a bit mask of its
/// open sides (<see cref="N"/>, <see cref="E"/>, <see cref="S"/>, <see cref="W"/>). The player rotates tiles until the
/// current flows from the input on the left (<see cref="StartRow"/>) to the generator on the right (<see cref="EndRow"/>).
/// Damaged tiles cannot be turned, never conduct and spark when current is led into them.
/// A board is always solvable: a random path is laid first, then everything is scrambled.
/// No Godot here; the frontend (<c>Scripts/Minigames/CircuitGame.cs</c>) only draws and forwards clicks.
/// </summary>
public sealed class CircuitPuzzle
{
	public const int N = 1, E = 2, S = 4, W = 8;

	/// <summary>Seconds for the whole board.</summary>
	public const double TimeLimit = 60.0;

	/// <summary>A hint costs this many seconds.</summary>
	public const double HintCost = 8.0;

	/// <summary>Damage to the Wirt when current hits a damaged tile, and when the time runs out.</summary>
	public const float SparkDamage = 5f, TimeoutDamage = 12f;

	public int Cols { get; }

	public int Rows { get; }

	public int StartRow { get; private set; }

	public int EndRow { get; private set; }

	/// <summary>Clicks that actually turned a tile.</summary>
	public int Moves { get; private set; }

	/// <summary>Clicks needed for the laid path (an upper bound of the best solution): the measure for the stars.</summary>
	public int Par { get; private set; }

	/// <summary>How often current was led into a damaged tile.</summary>
	public int SparksHit { get; private set; }

	public int HintsUsed { get; private set; }

	public double TimeLeft { get; private set; } = TimeLimit;

	public bool Solved { get; private set; }

	public bool TimedOut => !Solved && TimeLeft <= 0;

	/// <summary>Tiles that sparks fly from right now (current runs into them).</summary>
	public IReadOnlyCollection<Cell> Sparking => _sparking;

	private readonly int[,] _mask;

	private readonly int[,] _solution;

	private readonly bool[,] _damaged;

	private readonly int[,] _depth;

	private readonly List<Cell> _path = new List<Cell>();

	private readonly HashSet<Cell> _sparking = new HashSet<Cell>();

	private CircuitPuzzle(int cols, int rows)
	{
		Cols = cols;
		Rows = rows;
		_mask = new int[cols, rows];
		_solution = new int[cols, rows];
		_damaged = new bool[cols, rows];
		_depth = new int[cols, rows];
	}

	/// <summary>A new random board (default 6 × 4 with 3 damaged tiles), already scrambled and not yet solved.</summary>
	public static CircuitPuzzle Generate(IRandom random, int cols = 6, int rows = 4, int damaged = 3)
	{
		if (cols < 2 || rows < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(cols), "Board too small.");
		}
		CircuitPuzzle puzzle = new CircuitPuzzle(cols, rows);
		for (int attempt = 0; attempt < 200; attempt++)
		{
			if (puzzle.TryLayout(random, damaged))
			{
				return puzzle;
			}
		}
		throw new InvalidOperationException("No circuit board could be laid out.");
	}

	/// <summary>
	/// A fixed board (designed levels, tests). <paramref name="masks"/> is the current state; the path from the input
	/// to the generator is not known, so <see cref="Par"/> is 0 and <see cref="Hint"/> returns null.
	/// </summary>
	public static CircuitPuzzle FromLayout(int[,] masks, bool[,] damaged, int startRow, int endRow)
	{
		CircuitPuzzle puzzle = new CircuitPuzzle(masks.GetLength(0), masks.GetLength(1)) { StartRow = startRow, EndRow = endRow };
		for (int x = 0; x < puzzle.Cols; x++)
		{
			for (int y = 0; y < puzzle.Rows; y++)
			{
				puzzle._mask[x, y] = masks[x, y] & 15;
				puzzle._damaged[x, y] = damaged != null && damaged[x, y];
			}
		}
		puzzle.Recompute(out _, out _);
		return puzzle;
	}

	public int Mask(int x, int y) => _mask[x, y];

	/// <summary>The mask of the laid path (tests only; 0 for boards from <see cref="FromLayout"/>).</summary>
	internal int SolutionMask(int x, int y) => _solution[x, y];

	/// <summary>The laid path from the input to the generator (tests only).</summary>
	internal IReadOnlyList<Cell> SolutionPath => _path;

	public bool IsDamaged(int x, int y) => _damaged[x, y];

	public bool IsPowered(int x, int y) => _depth[x, y] >= 0;

	/// <summary>Steps from the input to this tile along the current (0 = first tile, -1 = no current). For the flow animation.</summary>
	public int PowerDepth(int x, int y) => _depth[x, y];

	public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Cols && y < Rows;

	/// <summary>Turns a tile by 90° (clockwise or back). Damaged tiles and a finished board do not move.</summary>
	public CircuitMove Rotate(int x, int y, bool clockwise)
	{
		if (!Inside(x, y) || Solved || TimedOut || _damaged[x, y])
		{
			return new CircuitMove(false, 0, 0, Solved);
		}
		_mask[x, y] = RotateMask(_mask[x, y], clockwise ? 1 : 3);
		Moves++;
		int poweredBefore = CountPowered();
		Recompute(out int newSparks, out _);
		SparksHit += newSparks;
		return new CircuitMove(true, newSparks, Math.Max(0, CountPowered() - poweredBefore), Solved);
	}

	/// <summary>Runs the clock. Returns true in the frame the time runs out.</summary>
	public bool Tick(double seconds)
	{
		if (Solved || TimeLeft <= 0)
		{
			return false;
		}
		TimeLeft = Math.Max(0, TimeLeft - seconds);
		return TimeLeft <= 0;
	}

	/// <summary>
	/// The next tile on the laid path that is turned wrong (in the order of the current), or null if the path is right
	/// or unknown. Costs <see cref="HintCost"/> seconds.
	/// </summary>
	public Cell? Hint()
	{
		if (Solved || TimedOut)
		{
			return null;
		}
		Cell? cell = NextWrongTile();
		if (cell != null)
		{
			HintsUsed++;
			TimeLeft = Math.Max(0, TimeLeft - HintCost);
		}
		return cell;
	}

	/// <summary>Like <see cref="Hint"/>, but free and not counted: for demos and automated tests only.</summary>
	public Cell? NextWrongTile()
	{
		foreach (Cell cell in _path)
		{
			if (_mask[cell.X, cell.Y] != _solution[cell.X, cell.Y])
			{
				return cell;
			}
		}
		return null;
	}

	/// <summary>1–3 stars: few clicks, no sparks, no hints.</summary>
	public int Stars
	{
		get
		{
			if (!Solved)
			{
				return 0;
			}
			int stars = 3;
			if (Moves > Par + 2 || SparksHit > 0)
			{
				stars--;
			}
			if (Moves > Par * 2 + 4 || HintsUsed > 0)
			{
				stars--;
			}
			return Math.Max(1, stars);
		}
	}

	// ───────────── layout ─────────────

	private bool TryLayout(IRandom random, int damagedCount)
	{
		Array.Clear(_mask);
		Array.Clear(_solution);
		Array.Clear(_damaged);
		_path.Clear();
		StartRow = random.Range(0, Rows - 1);
		HashSet<Cell> seen = new HashSet<Cell>();
		if (!Walk(random, new Cell(0, StartRow), seen) || _path.Count < Cols + 1)
		{
			return false;
		}
		EndRow = _path[^1].Y;
		for (int i = 0; i < _path.Count; i++)
		{
			Cell cell = _path[i];
			int mask = i == 0 ? W : Direction(cell, _path[i - 1]);
			mask |= i == _path.Count - 1 ? E : Direction(cell, _path[i + 1]);
			_mask[cell.X, cell.Y] = mask;
		}
		// Filler tiles: straights, corners and T pieces that look like they could belong to the path.
		int[] shapes = { N | S, N | E, N | E | S, N | E };
		HashSet<Cell> onPath = new HashSet<Cell>(_path);
		List<Cell> free = new List<Cell>();
		for (int x = 0; x < Cols; x++)
		{
			for (int y = 0; y < Rows; y++)
			{
				Cell cell = new Cell(x, y);
				if (!onPath.Contains(cell))
				{
					_mask[x, y] = RotateMask(shapes[random.Range(0, shapes.Length - 1)], random.Range(0, 3));
					free.Add(cell);
				}
			}
		}
		for (int i = 0; i < damagedCount && free.Count > 0; i++)
		{
			int pick = random.Range(0, free.Count - 1);
			_damaged[free[pick].X, free[pick].Y] = true;
			free.RemoveAt(pick);
		}
		Array.Copy(_mask, _solution, _mask.Length);
		// Scramble, and count the clicks back to the laid path.
		Par = 0;
		for (int x = 0; x < Cols; x++)
		{
			for (int y = 0; y < Rows; y++)
			{
				int turns = random.Range(0, 3);
				_mask[x, y] = RotateMask(_mask[x, y], turns);
			}
		}
		foreach (Cell cell in _path)
		{
			Par += ClicksTo(_mask[cell.X, cell.Y], _solution[cell.X, cell.Y]);
		}
		Recompute(out _, out _);
		// Too easy (already solved or one click away) → lay a new board.
		return !Solved && Par >= 3;
	}

	/// <summary>Random depth-first walk from the input to any tile of the last column (prefers going right).</summary>
	private bool Walk(IRandom random, Cell cell, HashSet<Cell> seen)
	{
		_path.Add(cell);
		seen.Add(cell);
		if (cell.X == Cols - 1 && _path.Count >= Cols + 1)
		{
			return true;
		}
		List<Cell> next = new List<Cell> { new Cell(cell.X + 1, cell.Y), new Cell(cell.X, cell.Y + 1), new Cell(cell.X, cell.Y - 1), new Cell(cell.X - 1, cell.Y) };
		for (int i = next.Count - 1; i > 0; i--)
		{
			int j = random.Range(0, i);
			(next[i], next[j]) = (next[j], next[i]);
		}
		if (random.NextDouble() < 0.6)
		{
			Cell right = new Cell(cell.X + 1, cell.Y);
			next.Remove(right);
			next.Insert(0, right);
		}
		foreach (Cell n in next)
		{
			if (!Inside(n.X, n.Y) || seen.Contains(n))
			{
				continue;
			}
			if (Walk(random, n, seen))
			{
				return true;
			}
		}
		_path.RemoveAt(_path.Count - 1);
		return false;
	}

	// ───────────── current ─────────────

	private void Recompute(out int newSparks, out int powered)
	{
		for (int x = 0; x < Cols; x++)
		{
			for (int y = 0; y < Rows; y++)
			{
				_depth[x, y] = -1;
			}
		}
		HashSet<Cell> nowSparking = new HashSet<Cell>();
		Queue<Cell> queue = new Queue<Cell>();
		if ((_mask[0, StartRow] & W) != 0)
		{
			if (_damaged[0, StartRow])
			{
				nowSparking.Add(new Cell(0, StartRow));
			}
			else
			{
				_depth[0, StartRow] = 0;
				queue.Enqueue(new Cell(0, StartRow));
			}
		}
		powered = 0;
		while (queue.Count > 0)
		{
			Cell c = queue.Dequeue();
			powered++;
			foreach (int dir in Directions)
			{
				if ((_mask[c.X, c.Y] & dir) == 0)
				{
					continue;
				}
				Cell n = Step(c, dir);
				if (!Inside(n.X, n.Y) || _depth[n.X, n.Y] >= 0)
				{
					continue;
				}
				if (_damaged[n.X, n.Y])
				{
					nowSparking.Add(n);
					continue;
				}
				if ((_mask[n.X, n.Y] & Opposite(dir)) != 0)
				{
					_depth[n.X, n.Y] = _depth[c.X, c.Y] + 1;
					queue.Enqueue(n);
				}
			}
		}
		newSparks = 0;
		foreach (Cell cell in nowSparking)
		{
			if (!_sparking.Contains(cell))
			{
				newSparks++;
			}
		}
		_sparking.Clear();
		_sparking.UnionWith(nowSparking);
		Solved = _depth[Cols - 1, EndRow] >= 0 && (_mask[Cols - 1, EndRow] & E) != 0;
	}

	private int CountPowered()
	{
		int count = 0;
		foreach (int depth in _depth)
		{
			if (depth >= 0)
			{
				count++;
			}
		}
		return count;
	}

	// ───────────── masks ─────────────

	public static readonly int[] Directions = { N, E, S, W };

	/// <summary>Turns a mask clockwise <paramref name="times"/> × 90°.</summary>
	public static int RotateMask(int mask, int times)
	{
		times = ((times % 4) + 4) % 4;
		for (int i = 0; i < times; i++)
		{
			mask = ((mask << 1) | (mask >> 3)) & 15;
		}
		return mask;
	}

	/// <summary>Fewest clicks (either direction) that turn <paramref name="from"/> into <paramref name="to"/>.</summary>
	public static int ClicksTo(int from, int to)
	{
		for (int clicks = 0; clicks <= 2; clicks++)
		{
			if (RotateMask(from, clicks) == to || RotateMask(from, -clicks) == to)
			{
				return clicks;
			}
		}
		return 0;
	}

	public static int Opposite(int dir) => dir switch { N => S, S => N, E => W, _ => E };

	public static Cell Step(Cell cell, int dir) => dir switch
	{
		N => new Cell(cell.X, cell.Y - 1),
		S => new Cell(cell.X, cell.Y + 1),
		E => new Cell(cell.X + 1, cell.Y),
		_ => new Cell(cell.X - 1, cell.Y),
	};

	private static int Direction(Cell from, Cell to)
	{
		int dx = to.X - from.X, dy = to.Y - from.Y;
		return dx == 1 ? E : dx == -1 ? W : dy == 1 ? S : N;
	}
}
