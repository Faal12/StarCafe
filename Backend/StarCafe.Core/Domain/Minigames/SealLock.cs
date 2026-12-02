using System;

namespace StarCafe.Core.Domain.Minigames;

/// <summary>What one turn of a ring did.</summary>
public readonly record struct SealLockMove(bool Turned, int CoupledRing, bool RingAligned, bool Solved);

/// <summary>
/// Rules of the mini-game "Schlossknacken" at the sealed door: Varga's lark lock. Concentric rings each carry a piece
/// of the lark emblem; ring 0 is the outermost. Turning a ring by one step (1/<see cref="Steps"/> of a turn) also turns
/// the next ring inwards one step the other way (they are geared together); the innermost ring turns alone. The lock
/// opens when every ring is back at 0 and the lark is whole. No timer and no damage: a calm puzzle, rated by moves.
/// No Godot here; the frontend (<c>Scripts/Minigames/SealLockGame.cs</c>) only draws and forwards turns.
/// </summary>
public sealed class SealLock
{
	/// <summary>Positions per full turn (45° steps).</summary>
	public const int Steps = 8;

	private readonly int[] _position;

	public int Rings => _position.Length;

	/// <summary>Turns that actually moved a ring.</summary>
	public int Moves { get; private set; }

	/// <summary>Fewest turns needed from the start (the measure for the stars).</summary>
	public int Par { get; private set; }

	public bool Solved { get; private set; }

	private SealLock(int rings)
	{
		_position = new int[rings];
	}

	/// <summary>A scrambled lock (default four rings) that is never solved already and needs at least four turns.</summary>
	public static SealLock Generate(IRandom random, int rings = 4)
	{
		if (rings < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(rings));
		}
		SealLock seal = new SealLock(rings);
		for (int attempt = 0; attempt < 100; attempt++)
		{
			for (int i = 0; i < rings; i++)
			{
				seal._position[i] = random.Range(0, Steps - 1);
			}
			seal.Par = seal.FewestTurns();
			if (seal.Par >= 4)
			{
				break;
			}
		}
		seal.Solved = seal.AllAligned();
		return seal;
	}

	/// <summary>A fixed lock (tests, designed levels): positions per ring, ring 0 outermost.</summary>
	public static SealLock FromPositions(params int[] positions)
	{
		SealLock seal = new SealLock(positions.Length);
		for (int i = 0; i < positions.Length; i++)
		{
			seal._position[i] = Mod(positions[i]);
		}
		seal.Par = seal.FewestTurns();
		seal.Solved = seal.AllAligned();
		return seal;
	}

	/// <summary>How far a ring is turned out of place (0 = aligned, 1 … <see cref="Steps"/>-1 steps clockwise).</summary>
	public int Position(int ring) => _position[ring];

	public bool IsAligned(int ring) => _position[ring] == 0;

	/// <summary>The ring a turn of <paramref name="ring"/> drags along (-1 for the innermost).</summary>
	public int CoupledTo(int ring) => ring + 1 < Rings ? ring + 1 : -1;

	/// <summary>Turns one ring a step (and its geared neighbour a step the other way).</summary>
	public SealLockMove Turn(int ring, bool clockwise)
	{
		if (ring < 0 || ring >= Rings || Solved)
		{
			return new SealLockMove(false, -1, false, Solved);
		}
		int step = clockwise ? 1 : -1;
		_position[ring] = Mod(_position[ring] + step);
		int coupled = CoupledTo(ring);
		if (coupled >= 0)
		{
			_position[coupled] = Mod(_position[coupled] - step);
		}
		Moves++;
		Solved = AllAligned();
		return new SealLockMove(true, coupled, _position[ring] == 0, Solved);
	}

	/// <summary>
	/// The ring to work on next: the outermost one out of place (fixing it moves only the rings inside it).
	/// -1 when solved. A free hint – the puzzle has no timer.
	/// </summary>
	public int NextRing()
	{
		for (int i = 0; i < Rings; i++)
		{
			if (_position[i] != 0)
			{
				return i;
			}
		}
		return -1;
	}

	/// <summary>The shorter way to align <paramref name="ring"/> alone: +n clockwise or -n back.</summary>
	public int ShortestTurn(int ring)
	{
		int p = _position[ring];
		return p == 0 ? 0 : p <= Steps / 2 ? -p : Steps - p;
	}

	/// <summary>1–3 stars: close to the fewest turns.</summary>
	public int Stars => !Solved ? 0 : Moves <= Par ? 3 : Moves <= Par * 3 / 2 + 2 ? 2 : 1;

	/// <summary>
	/// Fewest turns: work from the outside in. Aligning ring i by its shorter way shifts ring i+1 by the same amount
	/// modulo a full turn whichever way it goes, so going ring by ring is optimal.
	/// </summary>
	private int FewestTurns()
	{
		int[] p = (int[])_position.Clone();
		int total = 0;
		for (int i = 0; i < p.Length; i++)
		{
			int need = Mod(-p[i]); // clockwise steps to 0
			int turns = Math.Min(need, Steps - need);
			total += turns;
			if (i + 1 < p.Length)
			{
				p[i + 1] = Mod(p[i + 1] - need);
			}
		}
		return total;
	}

	private bool AllAligned()
	{
		foreach (int p in _position)
		{
			if (p != 0)
			{
				return false;
			}
		}
		return true;
	}

	private static int Mod(int value) => ((value % Steps) + Steps) % Steps;
}
