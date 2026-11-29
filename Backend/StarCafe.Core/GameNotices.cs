using System;

namespace StarCafe.Core;

/// <summary>
/// Short messages from the game logic to the player ("Fahndung: unter Beobachtung"). Kept in its own tiny class on purpose:
/// the Godot project subscribes while the game library loads, and that must not start any game service
/// (they read data files, which the engine cannot do that early).
/// </summary>
internal static class GameNotices
{
	public static event Action<string> Raised;

	public static void Raise(string text) => Raised?.Invoke(text);
}
