using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Domain.Guests;

/// <summary>
/// One step of the tavern's fame: from <see cref="From"/> points on, <see cref="Guests"/> guests come in an evening
/// and at most <see cref="AtOnce"/> stay at the same time.
/// </summary>
public sealed record FameLevel(int Rank, string Name, int From, int Guests, int AtOnce, string Description);

/// <summary>The three parts of an evening: a few early guests, the main rush, the late ones.</summary>
public enum EveningWave
{
	Frueh,
	Andrang,
	Spaet
}

/// <summary>One guest of tonight's plan: when (seconds after the shift starts) and from which faction ("" = none).</summary>
public sealed record PlannedArrival(double At, string Faction, EveningWave Wave);

/// <summary>
/// Tonight's guests, decided when the shift starts: how many, how many at once, when they come and from which faction.
/// <see cref="Reasons"/> explains what changed the number (conjunction, neon sign, Gastrecht).
/// </summary>
public sealed record EveningPlan(FameLevel Level, int Total, int AtOnce, IReadOnlyList<PlannedArrival> Arrivals, IReadOnlyList<string> Reasons);

/// <summary>Where the evening stands right now (for the HUD).</summary>
public sealed record EveningStatus(
	FameLevel Level,
	int Planned,
	int Arrived,
	int AtDoor,
	int Inside,
	int TurnedAway,
	int AtOnce,
	string Phase,
	bool Over)
{
	/// <summary>Guests who have not come yet (still on their way).</summary>
	public int StillToCome => System.Math.Max(0, Planned - Arrived - AtDoor - TurnedAway);
}

/// <summary>
/// Word of mouth from this shift, grouped by kind: "3× Perfekter Drink +6".
/// It is applied to the fame when the week ends.
/// </summary>
public sealed class FameNote
{
	public string Key { get; init; } = "";

	public string Text { get; init; } = "";

	public int Delta { get; internal set; }

	public int Count { get; internal set; }

	public string Line => (Count > 1 ? Count + "× " : "") + Text + " " + FameText.Signed(Delta);
}

/// <summary>What the week did to the fame (shown on the shift-end screen).</summary>
public sealed record FameReport(int Before, int After, FameLevel LevelBefore, FameLevel LevelAfter, IReadOnlyList<string> Lines)
{
	public int Change => After - Before;

	public bool LevelUp => LevelAfter.Rank > LevelBefore.Rank;

	public bool LevelDown => LevelAfter.Rank < LevelBefore.Rank;
}

/// <summary>Fame in the save file.</summary>
public sealed class FameSnapshot
{
	public int Value { get; set; }

	public List<int> History { get; set; } = new List<int>();
}

/// <summary>Texts around fame.</summary>
public static class FameText
{
	/// <summary>"+3", "–2" (en dash: the minus sign is missing in the UI font), "±0".</summary>
	public static string Signed(int value) => value > 0 ? "+" + value : value < 0 ? "–" + -value : "±0";

	/// <summary>"Frühe Gäste", "Hauptandrang", "Späte Gäste".</summary>
	public static string WaveName(EveningWave wave) => wave switch
	{
		EveningWave.Frueh => "Frühe Gäste",
		EveningWave.Andrang => "Hauptandrang",
		_ => "Späte Gäste"
	};

	/// <summary>Stars for a level: ★★☆☆☆.</summary>
	public static string Stars(FameLevel level, int of = 5) =>
		new string('★', System.Math.Clamp(level.Rank + 1, 0, of)) + new string('☆', System.Math.Max(0, of - level.Rank - 1));

	/// <summary>Short summary of a plan: "8 Gäste, höchstens 4 zugleich".</summary>
	public static string Describe(EveningPlan plan) =>
		$"{plan.Total} Gäste, höchstens {plan.AtOnce} zugleich" + (plan.Reasons.Count > 0 ? " (" + string.Join(", ", plan.Reasons) + ")" : "");

	internal static IEnumerable<string> Lines(IEnumerable<FameNote> notes) => notes.Select(n => n.Line);
}
