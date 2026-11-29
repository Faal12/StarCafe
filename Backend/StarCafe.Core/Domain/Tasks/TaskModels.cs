using System.Collections.Generic;

namespace StarCafe.Core.Domain.Tasks;

/// <summary>
/// An outcome of a conversation can start a task (JSON "task" in an outcome):
/// { "id": "generator", "title": "Strom wiederherstellen", "timeLimit": 150,
///   "success": "strom_schnell", "late": "strom_spaet", "fail": "strom_ohnmacht" }
/// The task result picks the final outcome of the event (outcomes marked "taskOnly").
/// </summary>
public sealed class EventTaskDef
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	/// <summary>Seconds; finishing later counts as "late". 0 = no limit.</summary>
	public float TimeLimit { get; set; }

	/// <summary>Outcome id when finished in time.</summary>
	public string Success { get; set; } = "";

	/// <summary>Outcome id when finished after the time limit (default: success).</summary>
	public string Late { get; set; }

	/// <summary>Outcome id when the task fails (e.g. you fainted).</summary>
	public string Fail { get; set; } = "";
}

public sealed class TaskStep
{
	public string Text { get; set; } = "";

	public bool Done { get; set; }
}
