using System;
using Godot;

/// <summary>
/// Shows one event as a conversation: placeholder portrait, possible outcomes, situation,
/// chat with the speaker and an input field. The player has to talk the situation to an
/// outcome; "Gehen lassen" ends it with the default outcome. Pauses the game while open.
/// Everything is voiced in order: narrator (situation, result), speaker, Floki.
/// Floki chimes in on his own now and then and gives a hint when asked ("Floki fragen").
/// The layout lives in Scenes/Ui/EventPanel.tscn; the texts and the outcome list are filled by code.
/// </summary>
public partial class EventPanel : CanvasLayer
{
	private const int FlokiHintsPerEvent = 2;

	[Export] private Control _root;

	[Export] private PanelContainer _portrait;

	[Export] private Label _portraitInitial;

	[Export] private Label _portraitTag;

	[Export] private VBoxContainer _outcomeList;

	[Export] private Label _kind;

	[Export] private Label _title;

	[Export] private Label _speaker;

	[Export] private Label _situation;

	[Export] private RichTextLabel _chat;

	[Export] private Label _status;

	[Export] private HBoxContainer _inputRow;

	[Export] private LineEdit _input;

	[Export] private Button _send;

	/// <summary>Täuschen · Einschüchtern · Bestehlen · Angreifen (the buttons are named like <see cref="ConversationAction"/>).</summary>
	[Export] private HBoxContainer _actionRow;

	private readonly System.Collections.Generic.List<(ConversationAction Action, Button Button)> _actionButtons = new();

	[Export] private HBoxContainer _footer;

	[Export] private Label _turns;

	[Export] private Button _askFloki;

	[Export] private Button _walkAway;

	[Export] private Label _effects;

	[Export] private Label _world;

	[Export] private Label _radioHint;

	[Export] private Button _continue;

	private EventConversation _conversation;

	private Color _speakerColor;

	private bool _busy;

	private bool _flokiBusy;

	private int _flokiHintsLeft;

	private Action _onClosed;

	/// <summary>Task to start when the panel is closed ("Los!").</summary>
	private (GameEventDef Def, EventTaskDef Task)? _pendingTask;

	private static EventPanel _instance;

	public static bool IsOpen { get; private set; }

	/// <summary>Shows the final result of an event after its task (no conversation).</summary>
	public static void ShowAftermath(GameEventDef def, EventOutcomeDef outcome, EventResolution resolution)
	{
		_instance?.OpenAftermath(def, outcome, resolution);
	}

	/// <summary>"Erwischt!": a guest caught the Wirt stealing – the conversation with that guest starts right away.</summary>
	public static void ShowCaught(GameEventDef def)
	{
		if (_instance != null && !IsOpen)
		{
			_instance.ShowEvent(def);
		}
	}

	public override void _Ready()
	{
		_instance = this;
		_input.TextSubmitted += _ => OnSend();
		_send.Pressed += OnSend;
		_askFloki.Pressed += OnAskFloki;
		_walkAway.Pressed += OnWalkAway;
		foreach (ConversationAction action in Enum.GetValues<ConversationAction>())
		{
			Button button = _actionRow.GetNode<Button>(action.ToString());
			ConversationAction captured = action;
			button.Pressed += () => OnAction(captured);
			_actionButtons.Add((action, button));
		}
		_continue.Pressed += Close;
		_root.Visible = false;
	}

	public override void _ExitTree()
	{
		if (IsOpen)
		{
			IsOpen = false;
			VoiceQueue.Clear();
			GetTree().Paused = false;
		}
	}

	public void ShowEvent(GameEventDef def, Action onClosed = null)
	{
		_conversation = new EventConversation(def);
		_onClosed = onClosed;
		_busy = false;
		_flokiBusy = false;
		_flokiHintsLeft = FlokiHintsPerEvent;
		IsOpen = true;
		VoiceQueue.Clear();

		_speakerColor = SpeakerColor(def.Speaker.Faction);
		_portrait.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(_speakerColor, 0.28f), _speakerColor, 2, 10, 8, 8));
		_portraitInitial.Text = Initial(def.Speaker.Name);
		_portraitInitial.AddThemeColorOverride("font_color", _speakerColor.Lightened(0.35f));
		_portraitTag.Visible = def.Speaker.Placeholder;

		_kind.Text = def.IsConflict ? "KONFLIKT" : "EREIGNIS";
		_kind.AddThemeColorOverride("font_color", def.IsConflict ? UiKit.Bad : UiTheme.Cyan);
		_title.Text = def.Title;
		string faction = EventLibrary.TryFaction(def.Speaker.Faction, out Faction f) ? "  ·  " + FactionInfo.DisplayName(f) : "";
		_speaker.Text = def.Speaker.Name + faction;
		_situation.Text = def.Text;

		UiKit.ClearChildren(_outcomeList);
		foreach (EventOutcomeDef outcome in def.TalkOutcomes)
		{
			// ★ = hidden outcome the player unlocked (item, deed, flag …).
			Label label = new Label
			{
				Text = (outcome.IsSecret ? "★ " : "• ") + outcome.Label + (outcome.Default ? "  (wenn du dich heraushältst)" : ""),
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(220f, 0f),
				TooltipText = outcome.IsSecret ? "Erschlossen: " + outcome.Requires.Reason : "",
				MouseFilter = outcome.IsSecret ? Control.MouseFilterEnum.Pass : Control.MouseFilterEnum.Ignore
			};
			label.AddThemeFontSizeOverride("font_size", 14);
			label.AddThemeColorOverride("font_color", outcome.IsSecret ? UiTheme.Cyan : UiTheme.Text);
			label.SetMeta("outcome", outcome.Id);
			_outcomeList.AddChild(label);
		}
		// Hidden outcomes the player cannot reach yet.
		foreach (EventOutcomeDef outcome in def.LockedOutcomes)
		{
			Label label = new Label
			{
				Text = "• ??? (verborgen)" + (string.IsNullOrWhiteSpace(outcome.Requires.Hint) ? "" : " – " + outcome.Requires.Hint),
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(220f, 0f)
			};
			label.AddThemeFontSizeOverride("font_size", 13);
			label.AddThemeColorOverride("font_color", UiTheme.TextDim);
			label.SetMeta("outcome", outcome.Id);
			_outcomeList.AddChild(label);
		}

		// Outcomes this event has for actions (deceive, threaten, steal, attack).
		foreach (EventOutcomeDef outcome in def.ActionOutcomes)
		{
			Label label = new Label
			{
				Text = "• " + outcome.Label + "  (" + ActionName(outcome.Action) + ")",
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(220f, 0f)
			};
			label.AddThemeFontSizeOverride("font_size", 14);
			label.AddThemeColorOverride("font_color", UiKit.Warn);
			label.SetMeta("outcome", outcome.Id);
			_outcomeList.AddChild(label);
		}

		// Narrator sets the scene, the speaker opens, Floki may add his two cents – in this order.
		_chat.Clear();
		VoiceQueue.Enqueue(LauncherConfig.NarratorSlot, def.Text);
		AppendSpeaker(def.Opening);
		VoiceQueue.Enqueue(def.Speaker.Name, def.Opening);
		if (!string.IsNullOrWhiteSpace(def.Floki) && StarCafeGame.Current.ShouldFlokiComment())
		{
			SayFloki(def.Floki);
		}

		SetStatus(_conversation.StartNotice);
		_walkAway.TooltipText = "Du hältst dich heraus: " + def.DefaultOutcome.Label;
		UpdateTurns();
		UpdateFlokiButton();

		_inputRow.Visible = true;
		_actionRow.Visible = true;
		_footer.Visible = true;
		_input.Text = "";
		_input.Editable = true;
		_send.Disabled = false;
		_walkAway.Disabled = false;
		UpdateActions();
		_effects.Visible = false;
		_world.Visible = false;
		_radioHint.Visible = false;
		_continue.Visible = false;
		_root.Visible = true;
		GetTree().Paused = true;
		_input.CallDeferred(Control.MethodName.GrabFocus);
	}

	private async void OnSend()
	{
		string text = _input.Text.Trim();
		if (_busy || _conversation == null || _conversation.IsFinished || text.Length == 0)
		{
			return;
		}
		_busy = true;
		VoiceQueue.Clear();
		_input.Text = "";
		_input.Editable = false;
		_send.Disabled = true;
		_walkAway.Disabled = true;
		UpdateFlokiButton();
		UpdateActions();
		AppendPlayer(text);
		SetStatus(_conversation.Def.Speaker.Name + " überlegt …");
		EventConversation conversation = _conversation;
		ConversationStep step;
		try
		{
			step = await conversation.SayAsync(text);
		}
		catch (Exception ex)
		{
			LlmLog.Add("Ereignis", LlmLogKind.Fehler, "Unerwarteter Fehler: " + ex.Message);
			step = conversation.WalkAway();
		}
		if (!IsOpen || conversation != _conversation)
		{
			return;
		}
		SetStatus(step.Notice);
		if (!string.IsNullOrWhiteSpace(step.SpeakerLine))
		{
			AppendSpeaker(step.SpeakerLine);
			VoiceQueue.Enqueue(conversation.Def.Speaker.Name, step.SpeakerLine);
		}
		_busy = false;
		if (step.Outcome != null)
		{
			ShowResolution(step.Outcome);
			return;
		}
		ReadyForInput();
	}

	/// <summary>Back to the player after a reply: input, buttons, maybe a remark from Floki.</summary>
	private void ReadyForInput()
	{
		UpdateTurns();
		_input.Editable = true;
		_send.Disabled = false;
		_walkAway.Disabled = false;
		UpdateFlokiButton();
		UpdateActions();
		_input.GrabFocus();
		if (FlokiAdvisor.ShouldInterject())
		{
			FlokiSpeaks(hint: false);
		}
	}

	/// <summary>Deceive, threaten, steal, attack – the logic is in <see cref="ConversationActions"/>.</summary>
	private async void OnAction(ConversationAction action)
	{
		if (_busy || _conversation == null || _conversation.IsFinished || !ConversationActions.CanUse(_conversation, action, out _))
		{
			return;
		}
		string text = _input.Text.Trim();
		if (ConversationActions.NeedsText(action) && text.Length == 0)
		{
			SetStatus(action == ConversationAction.Taeuschen
				? "Schreib zuerst deine Lüge ins Feld – dann „Täuschen“."
				: "Schreib zuerst deine Drohung ins Feld – dann „Einschüchtern“.");
			_input.GrabFocus();
			return;
		}
		_busy = true;
		VoiceQueue.Clear();
		_input.Text = "";
		_input.Editable = false;
		_send.Disabled = true;
		_walkAway.Disabled = true;
		UpdateFlokiButton();
		UpdateActions();
		if (text.Length > 0 && ConversationActions.NeedsText(action))
		{
			AppendPlayer(text, ConversationActions.Label(action));
		}
		EventConversation conversation = _conversation;
		SetStatus(action == ConversationAction.Angreifen ? null : conversation.Def.Speaker.Name + " reagiert …");
		ActionReport report;
		try
		{
			report = action switch
			{
				ConversationAction.Taeuschen => await ConversationActions.DeceiveAsync(conversation, text),
				ConversationAction.Einschuechtern => await ConversationActions.IntimidateAsync(conversation, text),
				ConversationAction.Bestehlen => ConversationActions.Steal(conversation),
				_ => ConversationActions.Attack(conversation),
			};
		}
		catch (Exception ex)
		{
			LlmLog.Add("Ereignis", LlmLogKind.Fehler, "Handlung fehlgeschlagen: " + ex.Message);
			_busy = false;
			SetStatus("Das hat nicht geklappt – versuch etwas anderes.");
			ReadyForInput();
			return;
		}
		if (!IsOpen || conversation != _conversation)
		{
			return;
		}
		_busy = false;
		AppendAction(report.Narration, report.Success);
		VoiceQueue.Enqueue(LauncherConfig.NarratorSlot, StripChance(report.Narration));
		SetStatus(report.Step?.Notice);
		if (!string.IsNullOrWhiteSpace(report.Step?.SpeakerLine))
		{
			AppendSpeaker(report.Step.SpeakerLine);
			VoiceQueue.Enqueue(conversation.Def.Speaker.Name, report.Step.SpeakerLine);
		}
		if (report.StartsBrawl)
		{
			ShowBrawlStart();
			return;
		}
		if (report.Outcome != null)
		{
			ShowResolution(report.Outcome);
			return;
		}
		ReadyForInput();
	}

	/// <summary>The conversation turned into a fight: only "Kämpfen!" is left; the brawl starts when the window closes.</summary>
	private void ShowBrawlStart()
	{
		_inputRow.Visible = false;
		_actionRow.Visible = false;
		_footer.Visible = false;
		SetStatus(null);
		_effects.Text = "Schlägerei! Schlag mit Linksklick oder Leertaste zu, weich den Schlägen aus. Getränke heilen (Rechtsklick/F).";
		_effects.Visible = true;
		_pendingTask = null;
		_continue.Text = "Kämpfen!";
		_continue.Visible = true;
		_continue.GrabFocus();
	}

	private void UpdateActions()
	{
		foreach ((ConversationAction action, Button button) in _actionButtons)
		{
			bool usable = ConversationActions.CanUse(_conversation, action, out string reason);
			button.Disabled = _busy || !usable;
			button.TooltipText = ConversationActions.Hint(action) + (string.IsNullOrEmpty(reason) ? "" : "\n\n" + reason);
		}
	}

	private static string ActionName(string id)
	{
		foreach (ConversationAction action in Enum.GetValues<ConversationAction>())
		{
			if (ConversationActions.Id(action) == id)
			{
				return ConversationActions.Label(action);
			}
		}
		return id;
	}

	/// <summary>"Täuschen (55 %): …" → "…" for the narrator voice.</summary>
	private static string StripChance(string narration)
	{
		int i = (narration ?? "").IndexOf("): ", StringComparison.Ordinal);
		return i > 0 ? narration.Substring(i + 3) : narration;
	}

	private void OnAskFloki()
	{
		if (_flokiHintsLeft <= 0 || _flokiBusy || _busy || _conversation == null || _conversation.IsFinished)
		{
			return;
		}
		_flokiHintsLeft--;
		FlokiSpeaks(hint: true);
	}

	/// <summary>Floki comments (hint=false) or gives advice (hint=true) over the headset.</summary>
	private async void FlokiSpeaks(bool hint)
	{
		if (_flokiBusy)
		{
			return;
		}
		_flokiBusy = true;
		UpdateFlokiButton();
		EventConversation conversation = _conversation;
		if (hint)
		{
			SetStatus("Floki überlegt …");
		}
		string line = null;
		try
		{
			line = await FlokiAdvisor.SpeakAsync(conversation, hint);
		}
		catch (Exception ex)
		{
			LlmLog.Add("Floki", LlmLogKind.Fehler, "Unerwarteter Fehler: " + ex.Message);
		}
		_flokiBusy = false;
		if (!IsOpen || conversation != _conversation || conversation.IsFinished)
		{
			return;
		}
		if (hint)
		{
			SetStatus(null);
		}
		if (!string.IsNullOrWhiteSpace(line))
		{
			SayFloki(line);
		}
		UpdateFlokiButton();
	}

	private void OnWalkAway()
	{
		if (_busy || _conversation == null || _conversation.IsFinished)
		{
			return;
		}
		VoiceQueue.Clear();
		AppendNarration("Du wendest dich ab und lässt die Sache laufen.");
		ShowResolution(_conversation.WalkAway().Outcome);
	}

	private void ShowResolution(EventOutcomeDef outcome)
	{
		EventResolution resolution = StarCafeGame.Current.ResolveEvent(_conversation.Def, outcome);
		foreach (Node child in _outcomeList.GetChildren())
		{
			if (child is Label label)
			{
				bool reached = (string)label.GetMeta("outcome") == outcome.Id;
				label.AddThemeColorOverride("font_color", reached ? UiKit.Good : UiTheme.TextDim);
				if (reached)
				{
					label.Text = "✓ " + outcome.Label;
				}
			}
		}
		if (!string.IsNullOrWhiteSpace(resolution.Result))
		{
			AppendNarration(resolution.Result);
			VoiceQueue.Enqueue(LauncherConfig.NarratorSlot, resolution.Result);
		}
		if (!string.IsNullOrWhiteSpace(resolution.Floki))
		{
			SayFloki(resolution.Floki);
		}
		_inputRow.Visible = false;
		_actionRow.Visible = false;
		_footer.Visible = false;
		SetStatus(null);
		_effects.Text = "Ausgang: " + outcome.Label + "\n" + resolution.EffectsLine;
		_effects.Visible = true;
		_world.Text = resolution.WorldLine ?? "";
		_world.Visible = !string.IsNullOrEmpty(resolution.WorldLine);
		_radioHint.Visible = resolution.HasRadio && GameSettings.RadioEnabled;
		_pendingTask = outcome.Task != null ? (_conversation.Def, outcome.Task) : null;
		_continue.Text = outcome.Task != null ? "Los!" : "Weiter";
		if (outcome.Task != null)
		{
			_effects.Text += "\nAufgabe: " + (string.IsNullOrWhiteSpace(outcome.Task.Title) ? outcome.Task.Id : outcome.Task.Title)
				+ (outcome.Task.TimeLimit > 0 ? $" – du hast etwa {Mathf.RoundToInt(outcome.Task.TimeLimit)} Sekunden." : ".");
		}
		_continue.Visible = true;
		_continue.GrabFocus();
	}

	private void OpenAftermath(GameEventDef def, EventOutcomeDef outcome, EventResolution resolution)
	{
		VoiceQueue.Clear();
		_conversation = null;
		_pendingTask = null;
		IsOpen = true;
		_speakerColor = SpeakerColor(def.Speaker.Faction);
		_portrait.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(_speakerColor, 0.28f), _speakerColor, 2, 10, 8, 8));
		_portraitInitial.Text = Initial(def.Speaker.Name);
		_kind.Text = "FOLGEN";
		_kind.AddThemeColorOverride("font_color", UiKit.Warn);
		_title.Text = def.Title;
		_speaker.Text = def.Speaker.Name;
		_situation.Text = "";
		UiKit.ClearChildren(_outcomeList);
		Label reached = new Label { Text = "✓ " + outcome.Label, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(220f, 0f) };
		reached.AddThemeColorOverride("font_color", UiKit.Good);
		_outcomeList.AddChild(reached);
		_chat.Clear();
		if (!string.IsNullOrWhiteSpace(resolution.Result))
		{
			AppendNarration(resolution.Result);
			VoiceQueue.Enqueue(LauncherConfig.NarratorSlot, resolution.Result);
		}
		if (!string.IsNullOrWhiteSpace(resolution.Floki))
		{
			SayFloki(resolution.Floki);
		}
		_inputRow.Visible = false;
		_actionRow.Visible = false;
		_footer.Visible = false;
		SetStatus(null);
		_effects.Text = "Ausgang: " + outcome.Label + "\n" + resolution.EffectsLine;
		_effects.Visible = true;
		_world.Text = resolution.WorldLine ?? "";
		_world.Visible = !string.IsNullOrEmpty(resolution.WorldLine);
		_radioHint.Visible = resolution.HasRadio && GameSettings.RadioEnabled;
		_continue.Text = "Weiter";
		_continue.Visible = true;
		_root.Visible = true;
		GetTree().Paused = true;
		_continue.CallDeferred(Control.MethodName.GrabFocus);
	}

	private void Close()
	{
		VoiceQueue.Clear();
		_root.Visible = false;
		IsOpen = false;
		_conversation = null;
		GetTree().Paused = false;
		var task = _pendingTask;
		_pendingTask = null;
		if (task.HasValue)
		{
			StarCafeGame.Current.StartTask(task.Value.Def, task.Value.Task);
		}
		Action onClosed = _onClosed;
		_onClosed = null;
		onClosed?.Invoke();
	}

	private void UpdateTurns()
	{
		int left = _conversation.TurnsLeft;
		_turns.Text = left == 1 ? "Letzte Antwort – danach entscheidet sich die Sache." : $"Noch {left} Antworten, bis sich die Sache entscheidet.";
		_turns.AddThemeColorOverride("font_color", left <= 1 ? UiKit.Warn : UiTheme.TextDim);
	}

	private void UpdateFlokiButton()
	{
		_askFloki.Text = $"Floki fragen ({_flokiHintsLeft})";
		_askFloki.Disabled = _flokiHintsLeft <= 0 || _flokiBusy || _busy || _conversation == null || _conversation.IsFinished;
	}

	private void SetStatus(string text)
	{
		_status.Text = text ?? "";
		_status.Visible = _status.Text.Length > 0;
	}

	private void SayFloki(string line)
	{
		string clean = line.Trim().Trim('*').Trim();
		_chat.AppendText($"[color=#{UiTheme.Cyan.ToHtml(false)}][i]*Floki: {Escape(clean)}*[/i][/color]\n");
		VoiceQueue.Enqueue(FlokiAdvisor.Name, clean);
	}

	private void AppendSpeaker(string text)
	{
		string name = _conversation.Def.Speaker.Name;
		_chat.AppendText($"[color=#{_speakerColor.Lightened(0.35f).ToHtml(false)}][b]{Escape(name)}:[/b][/color] {Escape(text)}\n");
	}

	private void AppendPlayer(string text, string actionTag = null)
	{
		string tag = string.IsNullOrEmpty(actionTag) ? "" : $" [color=#{UiKit.Warn.ToHtml(false)}]({Escape(actionTag)})[/color]";
		_chat.AppendText($"[color=#{UiKit.Amber.ToHtml(false)}][b]Du:[/b][/color]{tag} {Escape(text)}\n");
	}

	/// <summary>Result of an action: green when it worked, red when it went wrong.</summary>
	private void AppendAction(string text, bool success)
	{
		Color color = success ? UiKit.Good : UiKit.Bad;
		_chat.AppendText($"[color=#{color.ToHtml(false)}][i]▸ {Escape(text)}[/i][/color]\n");
	}

	private void AppendNarration(string text)
	{
		_chat.AppendText($"[color=#{UiTheme.TextDim.ToHtml(false)}][i]{Escape(text)}[/i][/color]\n");
	}

	private static string Escape(string text)
	{
		return (text ?? "").Replace("[", "[lb]");
	}

	private static string Initial(string name)
	{
		string trimmed = (name ?? "").Trim();
		return trimmed.Length > 0 ? trimmed.Substring(0, 1).ToUpperInvariant() : "?";
	}

	/// <summary>Placeholder colours per faction until real portraits exist.</summary>
	private static Color SpeakerColor(string factionName)
	{
		if (!EventLibrary.TryFaction(factionName, out Faction faction))
		{
			return new Color(0.6f, 0.6f, 0.65f);
		}
		return faction switch
		{
			Faction.Imperium => new Color(0.78f, 0.25f, 0.25f),
			Faction.Rebellen => new Color(0.95f, 0.6f, 0.2f),
			Faction.Soeldner => new Color(0.55f, 0.5f, 0.42f),
			Faction.Silberkiel => new Color(0.75f, 0.8f, 0.88f),
			Faction.GraueHaende => new Color(0.5f, 0.52f, 0.55f),
			Faction.Sternenwacht => new Color(0.3f, 0.5f, 0.9f),
			Faction.Funkenwerkstatt => new Color(0.95f, 0.85f, 0.3f),
			Faction.Weitwanderer => new Color(0.4f, 0.75f, 0.55f),
			_ => new Color(0.6f, 0.6f, 0.65f),
		};
	}
}
