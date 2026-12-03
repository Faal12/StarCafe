using System;
using Godot;

/// <summary>
/// Small holo card at a guest's table: take the order, ask for details, see the verdict
/// after serving. Lines are voiced with the guest's own voice. Pauses the game while open.
/// The layout lives in Scenes/Ui/OrderPanel.tscn; the buttons are added by code per situation.
/// </summary>
public partial class OrderPanel : CanvasLayer
{
	private static OrderPanel _instance;

	[Export] private Control _root;

	[Export] private PanelContainer _portrait;

	[Export] private Label _initial;

	[Export] private Label _name;

	[Export] private Label _sub;

	[Export] private Label _text;

	[Export] private Label _hint;

	[Export] private Label _extra;

	[Export] private HBoxContainer _buttons;

	public static bool IsOpen { get; private set; }

	public override void _Ready()
	{
		_instance = this;
		_root.Visible = false;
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

	/// <summary>Guest wants to order.</summary>
	public static void ShowOrder(Guest guest, Action onAccept)
	{
		_instance?.OpenOrder(guest, onAccept);
	}

	/// <summary>Guest is still waiting for the drink.</summary>
	public static void ShowWaiting(Guest guest)
	{
		_instance?.OpenWaiting(guest);
	}

	/// <summary>Verdict after serving.</summary>
	public static void ShowRating(Guest guest, string drinkName, DrinkRating rating, ServeResult verdict = null)
	{
		_instance?.OpenRating(guest, drinkName, rating, verdict);
	}

	private void OpenOrder(Guest guest, Action onAccept)
	{
		Fill(guest);
		_text.Text = "„" + guest.Order.Template.Text + "“";
		SetHint(guest);
		_extra.Text = CardNote(guest);
		VoiceQueue.Clear();
		VoiceQueue.Enqueue(guest.DisplayName, guest.Order.Template.Text);
		UiKit.ClearChildren(_buttons);
		AddAskButton(guest);
		Button accept = Holo.Button("Bestellung aufnehmen", primary: true);
		accept.Pressed += () =>
		{
			Close();
			onAccept?.Invoke();
		};
		_buttons.AddChild(accept);
		AddRefuseButton(guest);
		Button later = Holo.Button("Später");
		later.Pressed += Close;
		_buttons.AddChild(later);
		Open(accept);
	}

	private void OpenWaiting(Guest guest)
	{
		Fill(guest);
		_text.Text = "„Ich warte noch auf meinen Drink, Wirt.“";
		SetHint(guest);
		_extra.Text = "Bestellt: " + guest.Order.Template.Text + "\nAn der Bar (E) mixen, dann hierher bringen. Ein Getränk für diesen Gast wählst du in der Schnellleiste aus." + CardNote(guest, "\n");
		UiKit.ClearChildren(_buttons);
		AddAskButton(guest);
		Button ok = Holo.Button("Bin dran", primary: true);
		ok.Pressed += Close;
		_buttons.AddChild(ok);
		AddRefuseButton(guest);
		VoiceQueue.Clear();
		VoiceQueue.Enqueue(guest.DisplayName, "Ich warte noch auf meinen Drink, Wirt.");
		Open(ok);
	}

	private void OpenRating(Guest guest, string drinkName, DrinkRating rating, ServeResult verdict)
	{
		Fill(guest);
		int stars = rating.Band switch
		{
			"perfekt" => 3,
			"gut" => 2,
			"mittel" => 1,
			_ => 0,
		};
		_text.Text = "„" + rating.Reaction + "“";
		_hint.Text = drinkName + "   " + new string('★', stars) + new string('☆', 3 - stars);
		_hint.AddThemeColorOverride("font_color", stars >= 2 ? Holo.Accent : (stars == 1 ? Holo.Strong : new Color(1f, 0.55f, 0.5f)));
		_extra.Text = $"Bezahlt: ₡{rating.Paid}" + (rating.Tip > 0 ? $"  ·  Trinkgeld: ₡{rating.Tip}" : "  ·  kein Trinkgeld")
			+ (stars == 0 && rating.Paid > 0 ? "\nFür so was zahlt hier keiner den vollen Preis." : "");
		// Verdict sound: stamp, then bell for a good drink or the buzzer for a rule break / bad drink.
		BarSfx.Play(this, BarSfx.Kind.Stamp, 0.9f);
		BarSfx.Play(this, verdict?.Rule != null || stars == 0 ? BarSfx.Kind.Buzz : BarSfx.Kind.Ding, 0.7f);
		if (verdict?.Rule != null)
		{
			// The harbour authority is not amused: the screen shakes.
			if (GetTree().GetFirstNodeInGroup("Player") is Player player && player.Camera != null)
			{
				CombatFx.Shake(player.Camera, 5f, 5);
			}
			// A house rule was broken: the stamp of the harbour authority.
			_hint.Text = "VERSTOSS: " + verdict.Rule.Title.ToUpperInvariant();
			_hint.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.4f));
			_extra.Text = $"Verwarnung {verdict.Warnings} von {BarShiftStats.WarningsBeforeFine} in dieser Schicht. Der Gast zahlt nichts."
				+ (verdict.Fine > 0 ? $"\nBußgeld der Hafenaufsicht: ₡{verdict.Fine}." : "");
		}
		UiKit.ClearChildren(_buttons);
		Button ok = Holo.Button("Weiter", primary: true);
		ok.Pressed += Close;
		_buttons.AddChild(ok);
		VoiceQueue.Clear();
		VoiceQueue.Enqueue(guest.DisplayName, rating.Reaction);
		Open(ok);
	}

	private void AddAskButton(Guest guest)
	{
		if (guest.Order.HintRevealed || string.IsNullOrWhiteSpace(guest.Order.Template.Hint))
		{
			return;
		}
		Button ask = Holo.Button("Nachfragen");
		ask.Pressed += () =>
		{
			guest.Order.HintRevealed = true;
			SetHint(guest);
			ask.QueueFree();
			VoiceQueue.Clear();
			VoiceQueue.Enqueue(guest.DisplayName, guest.Order.Template.Hint);
		};
		_buttons.AddChild(ask);
	}

	/// <summary>Guest card: whether the guest is on duty and which house rule that touches (empty if nothing special).</summary>
	private static string CardNote(Guest guest, string prefix = "")
	{
		string note = HouseRules.CardHint(StarCafeGame.Current.Clock.Week, guest.Model);
		return note == null ? "" : prefix + "Gastkarte: IM DIENST – " + note;
	}

	private void AddRefuseButton(Guest guest)
	{
		if (StarCafeGame.Current.ActiveHouseRules.Count == 0)
		{
			return; // week 1: no rules yet, nothing to refuse for
		}
		Button refuse = Holo.Button("Verweigern");
		refuse.TooltipText = "Den Gast nicht bedienen. Richtig, wenn die Hausordnung die Bestellung verbietet – sonst beleidigt es ihn.";
		refuse.Pressed += () =>
		{
			Close();
			RefuseResult result = StarCafeGame.Current.Guests.Refuse(guest.Model);
			InventoryHud.Toast(result.Message, result.Justified ? Holo.Accent : new Color(1f, 0.6f, 0.5f));
		};
		_buttons.AddChild(refuse);
	}

	private void SetHint(Guest guest)
	{
		_hint.AddThemeColorOverride("font_color", Holo.Accent);
		_hint.Text = guest.Order.HintRevealed ? "Nachgefragt: " + guest.Order.Template.Hint : "";
	}

	private void Fill(Guest guest)
	{
		Color color = WorldStage.FactionColor(guest.Faction);
		StyleBoxFlat box = new StyleBoxFlat { BgColor = new Color(color.Darkened(0.4f), 0.9f), BorderColor = color.Lightened(0.3f) };
		box.SetBorderWidthAll(1);
		box.SetCornerRadiusAll(8);
		_portrait.AddThemeStyleboxOverride("panel", box);
		_initial.Text = guest.DisplayName.Substring(0, 1).ToUpperInvariant();
		_name.Text = guest.DisplayName;
		string faction = EventLibrary.TryFaction(guest.Faction, out Faction f) ? FactionInfo.DisplayName(f) : "ohne Fraktion";
		_sub.Text = ($"{guest.Species?.Name ?? "Gast"}  ·  {faction}" + (guest.Model.OnDuty ? "  ·  IM DIENST" : "")).ToUpperInvariant();
	}

	private void Open(Button focus)
	{
		IsOpen = true;
		_root.Visible = true;
		GetTree().Paused = true;
		focus.CallDeferred(Control.MethodName.GrabFocus);
	}

	private void Close()
	{
		IsOpen = false;
		_root.Visible = false;
		GetTree().Paused = false;
	}
}
