using System.Collections.Generic;

namespace StarCafe.Core.Domain.Tasks;

// EventTaskDef and TaskStep live in Backend/StarCafe.Core/Domain/Tasks/TaskModels.cs.

/// <summary>A running task: steps, timer, success/failure.</summary>
public abstract class GameTask
{
	public string Title { get; set; } = "";

	public List<TaskStep> Steps { get; } = new List<TaskStep>();

	public float TimeLimit { get; set; }

	public double Elapsed { get; private set; }

	public bool Finished { get; private set; }

	/// <summary>Set by the service: called once with success/failure.</summary>
	public System.Action<bool> OnFinished;

	public abstract void Start();

	/// <summary>Called every frame while the game is not paused.</summary>
	public virtual void Tick(double delta)
	{
	}

	/// <summary>Removes monsters, restores power etc. Called after finishing.</summary>
	public virtual void Cleanup(bool success)
	{
	}

	public void Advance(double delta)
	{
		if (Finished)
		{
			return;
		}
		Elapsed += delta;
		Tick(delta);
	}

	protected TaskStep Step(string text)
	{
		TaskStep step = new TaskStep { Text = text };
		Steps.Add(step);
		return step;
	}

	protected void Complete(bool success)
	{
		if (Finished)
		{
			return;
		}
		Finished = true;
		Cleanup(success);
		OnFinished?.Invoke(success);
	}

	/// <summary>Ends the task as failed (e.g. the shift ends).</summary>
	public void Abort() => Complete(false);
}

/// <summary>Runs at most one task at a time and turns its result into the event's final outcome.</summary>
internal static class TaskService
{
	public static GameTask Active { get; private set; }

	/// <summary>Fired when a task ends and its event outcome has been resolved; the frontend shows the aftermath.</summary>
	public static event System.Action<GameEventDef, EventOutcomeDef, EventResolution> OutcomeReached;

	private static readonly Dictionary<string, System.Func<GameTask>> Factories = new Dictionary<string, System.Func<GameTask>>();

	/// <summary>Registers a task kind (the frontend adds the ones that need scenes, e.g. "generator").</summary>
	public static void Register(string id, System.Func<GameTask> factory) => Factories[id] = factory;

	public static bool IsActive => Active != null && !Active.Finished;

	/// <summary>Starts the task of an event outcome. False if the task id is unknown.</summary>
	public static bool Start(GameEventDef def, EventTaskDef taskDef)
	{
		GameTask task = Create(taskDef.Id);
		if (task == null || IsActive)
		{
			GamePlatform.Log.Warn($"Aufgaben: unbekannte Aufgabe \"{taskDef.Id}\" oder schon eine aktiv.");
			return false;
		}
		task.Title = string.IsNullOrWhiteSpace(taskDef.Title) ? task.Title : taskDef.Title;
		task.TimeLimit = taskDef.TimeLimit;
		task.OnFinished = success =>
		{
			string outcomeId = !success ? taskDef.Fail : (task.TimeLimit > 0 && task.Elapsed > task.TimeLimit ? (taskDef.Late ?? taskDef.Success) : taskDef.Success);
			EventOutcomeDef outcome = def.FindOutcome(outcomeId);
			Active = null;
			if (outcome != null)
			{
				EventResolution resolution = EventService.Resolve(def, outcome);
				OutcomeReached?.Invoke(def, outcome, resolution);
			}
			PlayerState.Record(success ? "aufgabe_geschafft" : "aufgabe_gescheitert", task.Title + (success ? " geschafft." : " gescheitert."), new[] { "aufgabe:" + taskDef.Id, "ereignis:" + def.Id });
		};
		Active = task;
		task.Start();
		return true;
	}

	public static void Update(double delta)
	{
		if (IsActive && delta > 0)
		{
			Active.Advance(delta);
		}
	}

	private static GameTask Create(string id) => Factories.TryGetValue(id, out System.Func<GameTask> factory) ? factory() : null;

	public static bool IsKnown(string id) => Create(id) != null;
}
