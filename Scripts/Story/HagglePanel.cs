using System;
using Godot;

/// <summary>
/// The haggling for Floki in the prologue, in the hologram look of the prologue. On top: the price, what is left of the
/// account, Schnorr's mood and the round. Below, one of two modes:
/// <list type="bullet">
/// <item><b>Chat</b> (<see cref="BeginChat"/>): the player types freely, Schnorr is played by the AI
/// (<see cref="HaggleChat"/>); "Für ₡X einschlagen" takes the price on the table.</item>
/// <item><b>Buttons</b> (<see cref="Begin"/>): one button per tactic, when no AI is reachable (<see cref="Haggle"/>).</item>
/// </list>
/// Rules and numbers come from the backend; the panel only shows them.
/// </summary>
public partial class HagglePanel : PanelContainer
{
	private static readonly string[] AnnoyanceNames = { "ruhig", "misstrauisch", "gereizt", "hat genug" };

	private static readonly Color Calm = new Color(0.55f, 0.85f, 0.55f);
	private static readonly Color Cross = new Color(0.95f, 0.45f, 0.4f);
	private static readonly Color DealerColor = new Color(0.95f, 0.68f, 0.45f);
	private static readonly Color HeroColor = new Color(0.75f, 0.88f, 1f);

	/// <summary>The player picked a tactic (its id).</summary>
	public event Action<string> Chosen;

	/// <summary>The player sent a message to Schnorr.</summary>
	public event Action<string> Said;

	/// <summary>The player takes the price on the table.</summary>
	public event Action Accepted;

	private Label _price;
	private Label _account;
	private Label _round;
	private Label _mood;
	private ColorRect[] _pips;
	private VBoxContainer _buttons;
	private Label _result;
	private int _shownPrice;

	private VBoxContainer _chat;
	private ScrollContainer _logScroll;
	private RichTextLabel _log;
	private LineEdit _input;
	private Button _send;
	private Button _accept;
	private Label _thinking;
	private Tween _thinkingPulse;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		AddThemeStyleboxOverride("panel", Holo.Panel(14f));
		CustomMinimumSize = new Vector2(330, 0);

		var column = new VBoxContainer();
		column.AddThemeConstantOverride("separation", 6);
		AddChild(column);

		column.AddChild(Holo.Caption("HANDEL MIT SCHNORR", 12));

		var priceRow = new HBoxContainer();
		priceRow.AddThemeConstantOverride("separation", 10);
		column.AddChild(priceRow);
		priceRow.AddChild(OneLine(Holo.Text_("Preis", 14, Holo.TextDim)));
		_price = new Label();
		_price.AddThemeFontOverride("font", UiTheme.TitleFont);
		_price.AddThemeFontSizeOverride("font_size", 34);
		_price.AddThemeColorOverride("font_color", UiKit.Amber);
		priceRow.AddChild(_price);

		_account = Holo.Text_("", 13, Holo.Text);
		column.AddChild(_account);

		var moodRow = new HBoxContainer();
		moodRow.AddThemeConstantOverride("separation", 4);
		column.AddChild(moodRow);
		moodRow.AddChild(OneLine(Holo.Text_("Schnorr:", 13, Holo.TextDim)));
		_pips = new ColorRect[3];
		for (int i = 0; i < _pips.Length; i++)
		{
			_pips[i] = new ColorRect { CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter };
			moodRow.AddChild(_pips[i]);
		}
		_mood = OneLine(Holo.Text_("", 13, Holo.Text));
		moodRow.AddChild(_mood);

		_round = Holo.Text_("", 12, Holo.TextDim);
		column.AddChild(_round);

		_buttons = new VBoxContainer { Visible = false };
		_buttons.AddThemeConstantOverride("separation", 6);
		column.AddChild(_buttons);

		BuildChat(column);

		_result = Holo.Text_("", 15, Holo.Strong);
		_result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_result.Visible = false;
		column.AddChild(_result);
	}

	private void BuildChat(VBoxContainer column)
	{
		_chat = new VBoxContainer { Visible = false };
		_chat.AddThemeConstantOverride("separation", 6);
		column.AddChild(_chat);

		// Fixed height and a reserved scroll bar: the panel never changes its size while the log grows.
		_logScroll = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(0, 170),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Reserve
		};
		_chat.AddChild(_logScroll);
		_log = new RichTextLabel
		{
			BbcodeEnabled = true,
			FitContent = true,
			ScrollActive = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		_log.AddThemeFontSizeOverride("normal_font_size", 13);
		_log.AddThemeFontSizeOverride("bold_font_size", 13);
		_log.AddThemeColorOverride("default_color", Holo.Text);
		_logScroll.AddChild(_log);

		_thinking = Holo.Text_("Schnorr überlegt …", 12, Holo.TextDim);
		_thinking.Modulate = new Color(1, 1, 1, 0);
		_chat.AddChild(_thinking);

		var row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 6);
		_chat.AddChild(row);
		_input = new LineEdit
		{
			PlaceholderText = "Was sagst du Schnorr?",
			MaxLength = HaggleChat.MaxPlayerText,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CaretBlink = true
		};
		_input.AddThemeFontSizeOverride("font_size", 14);
		_input.TextSubmitted += _ => Send();
		row.AddChild(_input);
		_send = new Button { Text = "Senden", ThemeTypeVariation = UiTheme.HoloButton };
		_send.Pressed += Send;
		row.AddChild(_send);

		_accept = new Button { ThemeTypeVariation = UiTheme.HoloPrimaryButton, TooltipText = "Den Preis auf dem Tisch annehmen und einschlagen." };
		_accept.Pressed += () => Accepted?.Invoke();
		_chat.AddChild(_accept);
	}

	// ---------- buttons (no AI)

	public void Begin(Haggle haggle)
	{
		foreach (Node child in _buttons.GetChildren())
		{
			child.QueueFree();
		}
		foreach (HaggleTactic tactic in haggle.Tactics)
		{
			var button = new Button
			{
				Text = tactic.Label,
				TooltipText = tactic.Hint,
				ThemeTypeVariation = UiTheme.HoloButton,
				Alignment = HorizontalAlignment.Left,
				Disabled = true
			};
			string id = tactic.Id;
			button.Pressed += () => Chosen?.Invoke(id);
			_buttons.AddChild(button);
		}
		_chat.Visible = false;
		_result.Visible = false;
		_buttons.Visible = true;
		_shownPrice = haggle.Price;
		Refresh(haggle);
	}

	/// <summary>Buttons on (the player's turn) or off (someone is talking).</summary>
	public void EnableChoices(bool enabled)
	{
		foreach (Node child in _buttons.GetChildren())
		{
			if (child is Button button)
			{
				button.Disabled = !enabled;
			}
		}
		if (enabled && _buttons.GetChildCount() > 0)
		{
			_buttons.GetChild<Button>(0).GrabFocus();
		}
	}

	public void Refresh(Haggle haggle) => ShowNumbers(haggle.Price, haggle.Budget, haggle.CreditsAfter, haggle.Annoyance,
		haggle.Done ? "Handel abgeschlossen" : $"Runde {haggle.Round + 1} von {haggle.Rounds}");

	/// <summary>The handshake: no more buttons, the final price and what is left.</summary>
	public void ShowDeal(Haggle haggle)
	{
		Refresh(haggle);
		ShowDeal(haggle.Price, haggle.CreditsAfter);
	}

	// ---------- chat (AI)

	public void BeginChat(HaggleChat chat)
	{
		_buttons.Visible = false;
		_result.Visible = false;
		_chat.Visible = true;
		_log.Clear();
		foreach ((string who, string text) in chat.History)
		{
			AddLine(who, text, who == "Schnorr");
		}
		_shownPrice = chat.Price;
		Refresh(chat);
	}

	public void Refresh(HaggleChat chat)
	{
		int annoyance = chat.Mood switch { "gierig" => 0, "genervt" => 2, _ => 1 };
		ShowNumbers(chat.Price, chat.Budget, chat.CreditsAfter, annoyance,
			chat.Done ? "Handel abgeschlossen" : chat.TurnsLeft == 1 ? "Letzte Nachricht – danach gilt sein Preis" : $"Noch {chat.TurnsLeft} Nachrichten");
		_mood.Text = chat.Mood switch { "gierig" => "gut gelaunt", "genervt" => "gereizt", _ => "abwartend" };
		_accept.Text = $"Für ₡{chat.Price} einschlagen";
	}

	public void AddLine(string who, string text, bool dealer)
	{
		Color color = dealer ? DealerColor : HeroColor;
		_log.AppendText($"[b][color=#{color.ToHtml(false)}]{Escape(who)}:[/color][/b] {Escape(text)}\n");
		// Scroll to the newest line once the label has its new height.
		Callable.From(() => _logScroll.ScrollVertical = (int)_logScroll.GetVScrollBar().MaxValue).CallDeferred();
	}

	/// <summary>Input on (the player's turn) or off (Schnorr thinks or talks). While he thinks, "Schnorr überlegt …" pulses.</summary>
	public void EnableChat(bool enabled, bool thinking = false)
	{
		_input.Editable = enabled;
		_send.Disabled = !enabled;
		_accept.Disabled = !enabled;
		_thinkingPulse?.Kill();
		if (thinking)
		{
			_thinkingPulse = CreateTween().SetLoops();
			_thinkingPulse.TweenProperty(_thinking, "modulate:a", 1f, 0.5f);
			_thinkingPulse.TweenProperty(_thinking, "modulate:a", 0.3f, 0.5f);
		}
		else
		{
			_thinking.Modulate = new Color(1, 1, 1, 0);
		}
		if (enabled)
		{
			_input.GrabFocus();
		}
	}

	public void ShowDeal(HaggleChat chat)
	{
		Refresh(chat);
		_input.Editable = false;
		_send.Disabled = true;
		_accept.Visible = false;
		_thinking.Modulate = new Color(1, 1, 1, 0);
		ShowDeal(chat.Price, chat.CreditsAfter);
	}

	private void Send()
	{
		string text = _input.Text.Trim();
		if (text.Length == 0 || !_input.Editable)
		{
			return;
		}
		_input.Text = "";
		Said?.Invoke(text);
	}

	// ---------- shared

	private void ShowNumbers(int price, int budget, int left, int annoyance, string round)
	{
		int from = _shownPrice;
		_shownPrice = price;
		if (from != price)
		{
			Tween count = CreateTween();
			count.TweenMethod(Callable.From<int>(v => _price.Text = $"₡{v}"), from, price, 0.7f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			count.Parallel().TweenProperty(_price, "modulate", price < from ? Calm : Cross, 0.12f);
			count.TweenProperty(_price, "modulate", Colors.White, 0.5f);
		}
		else
		{
			_price.Text = $"₡{price}";
		}
		_account.Text = $"Konto ₡{budget}  ·  dir bleiben ₡{left}";
		_round.Text = round;
		annoyance = Math.Clamp(annoyance, 0, AnnoyanceNames.Length - 1);
		_mood.Text = AnnoyanceNames[annoyance];
		for (int i = 0; i < _pips.Length; i++)
		{
			_pips[i].Color = i < annoyance ? Cross : new Color(1, 1, 1, 0.15f);
		}
		_mood.AddThemeColorOverride("font_color", annoyance == 0 ? Calm : annoyance >= 2 ? Cross : Holo.Text);
	}

	private void ShowDeal(int price, int left)
	{
		_buttons.Visible = false;
		_result.Text = $"Abgemacht: ₡{price}. Dir bleiben ₡{left} für den Start.";
		_result.Visible = true;
	}

	private static Label OneLine(Label label)
	{
		label.AutowrapMode = TextServer.AutowrapMode.Off;
		label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		return label;
	}

	private static string Escape(string text) => (text ?? "").Replace("[", "[lb]");
}
