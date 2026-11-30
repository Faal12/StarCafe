using System;
using Godot;

/// <summary>
/// Small talk with a guest (phase 5): a short chat at the guest's table, opened from the action wheel ("Plaudern").
/// The rules (mood, patience, standing, gossip, order hint) are in the backend (<see cref="GuestChat"/>);
/// this window shows the lines, voices them with the guest's voice and reports the result when it closes.
/// Layout: Scenes/Ui/GuestChat.tscn. Pauses the game while open.
/// </summary>
public partial class GuestChatPanel : CanvasLayer
{
	private static GuestChatPanel _instance;

	[Export] private Control _root;

	[Export] private PanelContainer _portrait;

	[Export] private Label _initial;

	[Export] private Label _name;

	[Export] private Label _sub;

	[Export] private RichTextLabel _chat;

	[Export] private Label _status;

	[Export] private LineEdit _input;

	[Export] private Button _send;

	[Export] private Label _turns;

	[Export] private Button _close;

	private Guest _guest;

	private GuestChat _conversation;

	private bool _busy;

	public static bool IsOpen { get; private set; }

	/// <summary>Opens the chat with this guest (loads the window on first use).</summary>
	public static void Open(Guest guest)
	{
		if (_instance == null || !IsInstanceValid(_instance))
		{
			GuestChatPanel panel = GD.Load<PackedScene>("res://Scenes/Ui/GuestChat.tscn").Instantiate<GuestChatPanel>();
			guest.GetTree().CurrentScene.AddChild(panel);
		}
		_instance.Start(guest);
	}

	public override void _Ready()
	{
		_instance = this;
		_root.Visible = false;
		_send.Pressed += OnSend;
		_input.TextSubmitted += _ => OnSend();
		_close.Pressed += Close;
	}

	public override void _ExitTree()
	{
		if (_instance == this)
		{
			_instance = null;
		}
		if (IsOpen)
		{
			IsOpen = false;
			GetTree().Paused = false;
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (IsOpen && @event.IsActionPressed("ui_cancel"))
		{
			Close();
			GetViewport().SetInputAsHandled();
		}
	}

	private void Start(Guest guest)
	{
		GuestChat chat = StarCafeGame.Current.Guests.StartChat(guest.Model);
		if (chat == null || IsOpen)
		{
			return;
		}
		_guest = guest;
		_conversation = chat;
		_busy = false;
		Color color = WorldStage.FactionColor(guest.Faction);
		StyleBoxFlat box = new StyleBoxFlat { BgColor = new Color(color.Darkened(0.4f), 0.9f), BorderColor = color.Lightened(0.3f) };
		box.SetBorderWidthAll(1);
		box.SetCornerRadiusAll(8);
		_portrait.AddThemeStyleboxOverride("panel", box);
		_initial.Text = guest.DisplayName.Substring(0, 1).ToUpperInvariant();
		_name.Text = guest.DisplayName;
		string faction = EventLibrary.TryFaction(guest.Faction, out Faction f) ? FactionInfo.DisplayName(f) : "ohne Fraktion";
		_sub.Text = ($"{guest.Species?.Name ?? "Gast"}  ·  {faction}" + (guest.Model.OnDuty ? "  ·  IM DIENST" : "")).ToUpperInvariant();
		_chat.Clear();
		AppendGuest(chat.Opening);
		VoiceQueue.Clear();
		VoiceQueue.Enqueue(guest.DisplayName, chat.Opening);
		SetStatus(chat.StartNotice);
		_input.Text = "";
		_input.Editable = true;
		_send.Disabled = false;
		_close.Text = "Tschüss";
		UpdateTurns();
		IsOpen = true;
		_root.Visible = true;
		GetTree().Paused = true;
		_input.CallDeferred(Control.MethodName.GrabFocus);
	}

	private async void OnSend()
	{
		string text = _input.Text.Trim();
		if (_busy || _conversation == null || _conversation.IsOver || text.Length == 0)
		{
			return;
		}
		_busy = true;
		_input.Text = "";
		_input.Editable = false;
		_send.Disabled = true;
		AppendPlayer(text);
		SetStatus(_guest.DisplayName + " überlegt …");
		GuestChat conversation = _conversation;
		GuestChatReply reply;
		try
		{
			reply = await conversation.SayAsync(text);
		}
		catch (Exception ex)
		{
			LlmLog.Add("Gast", LlmLogKind.Fehler, "Unerwarteter Fehler: " + ex.Message);
			reply = new GuestChatReply("(zuckt mit den Schultern)", 0, false, null);
		}
		if (!IsOpen || conversation != _conversation)
		{
			return;
		}
		_busy = false;
		SetStatus(reply.Notice);
		if (!string.IsNullOrWhiteSpace(reply.Line))
		{
			AppendGuest(reply.Line);
			VoiceQueue.Enqueue(_guest.DisplayName, reply.Line);
		}
		if (reply.Mood != 0)
		{
			// A small sign how it went down.
			AppendNote(reply.Mood > 0 ? "☺ Das kam gut an." : "☹ Das kam nicht gut an.", reply.Mood > 0 ? Holo.Accent : new Color(1f, 0.55f, 0.5f));
		}
		if (reply.RevealedHint)
		{
			AppendNote("Bestellung erklärt: " + _guest.Order.Template.Hint, Holo.Strong);
		}
		UpdateTurns();
		if (conversation.IsOver)
		{
			_input.Editable = false;
			_send.Disabled = true;
			_close.Text = "Weiter";
			_close.GrabFocus();
			return;
		}
		_input.Editable = true;
		_send.Disabled = false;
		_input.GrabFocus();
	}

	private void Close()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		_root.Visible = false;
		GetTree().Paused = false;
		VoiceQueue.Clear();
		GuestChatSummary summary = _conversation?.Finish();
		_conversation = null;
		if (summary != null && !string.IsNullOrEmpty(summary.Text))
		{
			InventoryHud.Toast(summary.Text, summary.Mood >= 0 ? Holo.Accent : new Color(1f, 0.6f, 0.5f));
		}
	}

	private void UpdateTurns()
	{
		int left = _conversation?.TurnsLeft ?? 0;
		_turns.Text = left > 0 ? $"Noch {left} Sätze – die Arbeit wartet." : "Genug geplaudert.";
	}

	private void SetStatus(string text)
	{
		_status.Text = text ?? "";
		_status.Visible = _status.Text.Length > 0;
	}

	private void AppendGuest(string text)
	{
		Color color = WorldStage.FactionColor(_guest.Faction).Lightened(0.35f);
		_chat.AppendText($"[color=#{color.ToHtml(false)}][b]{Escape(_guest.DisplayName)}:[/b][/color] {Escape(text)}\n");
	}

	private void AppendPlayer(string text)
	{
		_chat.AppendText($"[color=#{UiKit.Amber.ToHtml(false)}][b]Du:[/b][/color] {Escape(text)}\n");
	}

	private void AppendNote(string text, Color color)
	{
		_chat.AppendText($"[color=#{color.ToHtml(false)}][i]{Escape(text)}[/i][/color]\n");
	}

	private static string Escape(string text) => (text ?? "").Replace("[", "[lb]");
}
