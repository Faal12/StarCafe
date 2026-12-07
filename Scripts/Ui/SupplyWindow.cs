using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The supply terminal's window (holo glass, built in code): a market ticker and four tabs.
/// "Markt" – the traders of the factions, prices, supply and demand (<see cref="MarketView"/>);
/// "Vorrat" – bottles on the shelf with the best offer, and what comes with the night delivery;
/// "Ausbau" – upgrades for the tavern; "Wochenbuch" – the cash book of the running week and the last one.
/// All rules (prices, shelf space, no buying on credit, effects) are in the backend (<see cref="StarCafeGame"/>);
/// this window only shows them and passes the clicks on. Pauses the game while open.
/// </summary>
public partial class SupplyWindow : CanvasLayer
{
	public enum Tab
	{
		Markt,
		Vorrat,
		Ausbau,
		Wochenbuch
	}

	private static SupplyWindow _instance;

	public static bool IsOpen { get; private set; }

	private Tab _tab;

	private Control _root;

	private Label _credits;

	private Label _info;

	private Label _message;

	private VBoxContainer _content;

	private ScrollContainer _scroll;

	private HBoxContainer _market;

	private MarketTicker _ticker;

	/// <summary>The week report the player has seen in the terminal (the lamp blinks for new market news).</summary>
	public static WeekReport SeenReport { get; private set; }

	private readonly Dictionary<Tab, Button> _tabButtons = new Dictionary<Tab, Button>();

	private static StarCafeGame Game => StarCafeGame.Current;

	/// <summary>Opens the window on this tab (creates it on first use).</summary>
	public static void Open(Node host, Tab tab)
	{
		if (_instance == null || !IsInstanceValid(_instance))
		{
			host.GetTree().CurrentScene.AddChild(new SupplyWindow());
		}
		_instance.ShowTab(tab);
	}

	/// <summary>Opens the market on a good (and a trader who sells it).</summary>
	public static void OpenMarket(Node host, string traderId, string goodId)
	{
		MarketView.Select(traderId, goodId);
		Open(host, Tab.Markt);
	}

	public override void _Ready()
	{
		_instance = this;
		Layer = 29;
		ProcessMode = ProcessModeEnum.Always;
		Build();
		_root.Visible = false;
	}

	public override void _EnterTree()
	{
		StarCafeGame.Current.EconomyChanged += OnChanged;
		StarCafeGame.Current.CreditsChanged += OnCredits;
	}

	public override void _ExitTree()
	{
		StarCafeGame.Current.EconomyChanged -= OnChanged;
		StarCafeGame.Current.CreditsChanged -= OnCredits;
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

	private void OnChanged()
	{
		if (IsOpen)
		{
			Refresh();
		}
	}

	private void OnCredits(int amount, string reason) => OnChanged();

	private void ShowTab(Tab tab)
	{
		_tab = tab;
		_message.Text = "";
		IsOpen = true;
		SeenReport = Game.LastWeekReport;
		_root.Visible = true;
		GetTree().Paused = true;
		Refresh();
		BarSfx.Play(this, BarSfx.Kind.Page, 0.6f);
		_tabButtons[tab].CallDeferred(Control.MethodName.GrabFocus);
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
	}

	// ---- layout ----

	private void Build()
	{
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);
		ColorRect dim = new ColorRect { Color = new Color(0f, 0.01f, 0.02f, 0.6f) };
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(dim);
		CenterContainer center = new CenterContainer();
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(center);

		PanelContainer panel = new PanelContainer { CustomMinimumSize = new Vector2(1088f, 608f) };
		panel.AddThemeStyleboxOverride("panel", Holo.Panel(14f));
		center.AddChild(panel);
		VBoxContainer column = new VBoxContainer();
		column.AddThemeConstantOverride("separation", 8);
		panel.AddChild(column);

		// Title, credits, close
		HBoxContainer head = new HBoxContainer();
		head.AddThemeConstantOverride("separation", 12);
		column.AddChild(head);
		VBoxContainer titles = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		titles.AddThemeConstantOverride("separation", 0);
		head.AddChild(titles);
		titles.AddChild(Holo.Caption("Lieferterminal · Markt am Kreuzweg", 11));
		titles.AddChild(Holo.Text_("Händler, Vorrat, Ausbau und Kasse der Taverne", 18, Holo.Accent));
		_credits = Holo.Text_("", 20, Holo.Text);
		_credits.AutowrapMode = TextServer.AutowrapMode.Off;
		_credits.VerticalAlignment = VerticalAlignment.Center;
		head.AddChild(_credits);
		Button close = Holo.Button("✕");
		close.TooltipText = "Schließen (Esc)";
		close.Pressed += Close;
		head.AddChild(close);

		// Tabs
		HBoxContainer tabs = new HBoxContainer();
		tabs.AddThemeConstantOverride("separation", 6);
		column.AddChild(tabs);
		foreach ((Tab tab, string label) in new[] { (Tab.Markt, "Markt & Händler"), (Tab.Vorrat, "Vorrat"), (Tab.Ausbau, "Ausbau"), (Tab.Wochenbuch, "Wochenbuch") })
		{
			Button button = Holo.Button(label);
			button.Pressed += () =>
			{
				_tab = tab;
				_message.Text = "";
				BarSfx.Play(this, BarSfx.Kind.Page, 0.5f);
				Refresh();
			};
			tabs.AddChild(button);
			_tabButtons[tab] = button;
		}

		_ticker = new MarketTicker { CustomMinimumSize = new Vector2(0f, 24f) };
		column.AddChild(_ticker);

		_info = UiKit.Hint("");
		_info.AddThemeColorOverride("font_color", Holo.TextDim);
		column.AddChild(_info);

		_content = new VBoxContainer();
		_content.AddThemeConstantOverride("separation", 6);
		_scroll = UiKit.Scroll(_content);
		column.AddChild(_scroll);

		_market = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_market.AddThemeConstantOverride("separation", 12);
		column.AddChild(_market);

		_message = Holo.Text_("", 14, Holo.Accent);
		_message.CustomMinimumSize = new Vector2(0f, 22f);
		column.AddChild(_message);
	}

	private void Refresh()
	{
		int credits = Game.Credits;
		_credits.Text = GameHud.Money(credits, sign: false);
		_credits.AddThemeColorOverride("font_color", credits < 0 ? UiKit.Bad : Holo.Text);
		foreach ((Tab tab, Button button) in _tabButtons)
		{
			Holo.MarkTab(button, tab == _tab);
		}
		_ticker.SetItems(TickerItems());
		bool market = _tab == Tab.Markt;
		_market.Visible = market;
		_scroll.Visible = !market;
		_info.Visible = !market;
		if (market)
		{
			UiKit.ClearChildren(_market);
			MarketView.Build(_market, Say, Refresh);
			return;
		}
		float scroll = _scroll.ScrollVertical;
		UiKit.ClearChildren(_content);
		switch (_tab)
		{
		case Tab.Vorrat:
			BuildStock();
			break;
		case Tab.Ausbau:
			BuildUpgrades();
			break;
		default:
			BuildBook();
			break;
		}
		_scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scroll);
	}

	/// <summary>News of the week and running market effects for the ticker.</summary>
	private static IEnumerable<string> TickerItems()
	{
		List<string> items = Game.MarketNews.Select(n => n.ToUpperInvariant()).ToList();
		foreach (ActiveMarketEffect effect in Game.MarketEffects)
		{
			int left = Game.MarketWeeksLeft(effect);
			items.Add((effect.FromEvent ? "Folge deiner Entscheidung: " : "") + effect.Text + (left > 1 ? $" (noch {left} Wochen)" : " (letzte Woche)"));
		}
		if (items.Count == 0)
		{
			items.Add("Ruhige Woche am Kreuzweg – keine besonderen Meldungen");
		}
		foreach (IngredientDef ingredient in Game.StockedIngredients)
		{
			MarketGood good = Game.MarketGood(ingredient.Id);
			if (good != null && good.History.Count >= 2)
			{
				int change = good.ReferencePrice - good.LastReferencePrice;
				items.Add($"{ingredient.Name} ₡{good.ReferencePrice} {(change > 0 ? "▲" : change < 0 ? "▼" : "=")}");
			}
		}
		return items;
	}

	/// <summary>A row or card: holo slot with room inside.</summary>
	private static StyleBoxFlat Card(bool highlighted)
	{
		StyleBoxFlat box = Holo.Slot(highlighted);
		box.SetContentMarginAll(8);
		box.ContentMarginLeft = 10;
		box.ContentMarginRight = 10;
		return box;
	}

	private void Say(string text, bool ok)
	{
		_message.Text = text;
		_message.AddThemeColorOverride("font_color", ok ? Holo.Accent : new Color(1f, 0.6f, 0.5f));
		BarSfx.Play(this, ok ? BarSfx.Kind.Ding : BarSfx.Kind.Buzz, 0.6f);
	}

	// ---- Vorrat ----

	private void BuildStock()
	{
		_info.Text = $"Eine Flasche = {StarCafeGame.PortionsPerBottle} Portionen, höchstens {StarCafeGame.MaxBottles} Flaschen je Sorte im Regal (Bestellungen zählen mit). "
			+ "„+1“ kauft beim günstigsten Händler, der dir gerade verkauft – „Markt ›“ zeigt alle Angebote. Bezahlt wird gleich, Kredit gibt keiner.";
		foreach (IngredientDef ingredient in Game.StockedIngredients)
		{
			_content.AddChild(StockRow(ingredient));
		}
		_content.AddChild(UiKit.Hint("Eiswasser gibt es umsonst aus dem Kometeneis-Tank; Alienschleim kommt aus dem Technikdeck."));

		IReadOnlyList<Shipment> shipments = Game.Shipments;
		_content.AddChild(Holo.Caption("Heute Nacht kommt", 11));
		if (shipments.Count == 0)
		{
			_content.AddChild(Holo.Text_("Nichts bestellt.", 13, Holo.TextDim));
			return;
		}
		foreach (Shipment shipment in shipments)
		{
			_content.AddChild(ShipmentLine(shipment));
		}
	}

	private Control ShipmentLine(Shipment shipment)
	{
		TraderDef trader = Game.Trader(shipment.Trader);
		IngredientDef ingredient = BarLibrary.Ingredient(shipment.Ingredient);
		HBoxContainer line = new HBoxContainer();
		line.AddThemeConstantOverride("separation", 8);
		if (trader != null)
		{
			line.AddChild(new TraderEmblem { Trader = trader, CustomMinimumSize = new Vector2(20f, 22f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
		}
		Label what = MarketView.L($"{shipment.Bottles}× {ingredient?.Name ?? shipment.Ingredient}" + (trader != null ? "  ·  " + trader.Name : ""), 13, Holo.Text);
		what.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		line.AddChild(what);
		if (trader != null && trader.Illegal)
		{
			line.AddChild(MarketView.Chip($"Schmuggel · Beschlagnahme {(int)Math.Round(Game.SeizeChance * 100)} %", Holo.Strong));
		}
		return line;
	}

	private Control StockRow(IngredientDef ingredient)
	{
		int portions = Game.Portions(ingredient.Id);
		int coming = Game.PendingBottles(ingredient.Id);
		int free = Game.FreeShelf(ingredient.Id);
		PriceQuote best = Game.BestQuote(ingredient.Id);
		MarketGood market = Game.MarketGood(ingredient.Id);

		PanelContainer row = new PanelContainer();
		row.AddThemeStyleboxOverride("panel", Card(false));
		HBoxContainer line = new HBoxContainer();
		line.AddThemeConstantOverride("separation", 12);
		row.AddChild(line);

		line.AddChild(Holo.Icon(ingredient.Color, ingredient.Name.Substring(0, Math.Min(2, ingredient.Name.Length)), 34f));
		VBoxContainer name = new VBoxContainer { CustomMinimumSize = new Vector2(170f, 0f) };
		name.AddThemeConstantOverride("separation", 0);
		name.AddChild(MarketView.L(ingredient.Name, 15, Holo.Text, heading: true));
		name.AddChild(Holo.Caption((ingredient.Alcohol ? "mit Alkohol" : "alkoholfrei") + $" · Liste ₡{ingredient.Price * StarCafeGame.PortionsPerBottle}/Fl.", 10));
		line.AddChild(name);

		line.AddChild(new ShelfGauge { Portions = portions, Coming = coming, CustomMinimumSize = new Vector2(150f, 34f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });

		Color color = portions <= 0 ? new Color(1f, 0.55f, 0.5f) : portions <= StarCafeGame.LowPortions ? Holo.Strong : Holo.Text;
		Label amount = Holo.Text_((portions <= 0 ? "leer" : $"{portions} Port.") + (coming > 0 ? $"\n+{coming} Fl. heute Nacht" : ""), 12, color);
		amount.CustomMinimumSize = new Vector2(110f, 0f);
		amount.VerticalAlignment = VerticalAlignment.Center;
		line.AddChild(amount);

		line.AddChild(new Sparkline { Points = market?.History ?? new List<int>(), CustomMinimumSize = new Vector2(64f, 28f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });

		HBoxContainer offer = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End };
		offer.AddThemeConstantOverride("separation", 6);
		line.AddChild(offer);
		if (best != null)
		{
			offer.AddChild(new TraderEmblem { Trader = best.Trader, CustomMinimumSize = new Vector2(24f, 26f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
			VBoxContainer where = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			where.AddThemeConstantOverride("separation", -2);
			where.AddChild(MarketView.L("₡" + best.Price, 16, best.Ratio <= 0.92 ? MarketView.Good : best.Ratio >= 1.12 ? Holo.Strong : Holo.Text, heading: true));
			where.AddChild(MarketView.L(best.Trader.Name, 10, Holo.TextDim));
			offer.AddChild(where);
		}
		else
		{
			offer.AddChild(MarketView.L("niemand verkauft", 12, MarketView.Bad));
		}

		Button order = Holo.Button("+1", primary: best != null && free > 0 && Game.Credits >= best.Price);
		order.CustomMinimumSize = new Vector2(44f, 0f);
		order.Disabled = best == null || free <= 0 || Game.Credits < best.Price;
		order.TooltipText = best == null ? "Gerade verkauft dir niemand diese Ware." : free <= 0 ? "Das Regal ist voll." : Game.Credits < best.Price ? $"Zu wenig Credits (₡{best.Price})." : $"1 Flasche bei {best.Trader.Name} – kommt mit der Nachtlieferung.";
		order.Pressed += () => Order(ingredient);
		line.AddChild(order);

		Button market_ = Holo.Button("Markt ›");
		market_.TooltipText = "Alle Angebote, Preisverlauf, Angebot und Nachfrage";
		market_.Pressed += () =>
		{
			MarketView.Select(best?.Trader.Id ?? Game.Traders.FirstOrDefault(t => t.Sells(ingredient.Id))?.Id, ingredient.Id);
			_tab = Tab.Markt;
			_message.Text = "";
			BarSfx.Play(this, BarSfx.Kind.Page, 0.5f);
			Refresh();
		};
		line.AddChild(market_);
		return row;
	}

	private void Order(IngredientDef ingredient)
	{
		StockOrderResult result = Game.OrderBottles(ingredient.Id, 1, express: false);
		Say(result.Message, result.Ok);
		Refresh();
	}
	// ---- Ausbau ----

	private void BuildUpgrades()
	{
		_info.Text = $"Einmal bezahlt, wirkt für immer – manches kostet Unterhalt (wird am Schichtende abgebucht). Wochenkosten jetzt: ₡{Game.WeeklyCosts}.";
		foreach (UpgradeDef upgrade in Game.Upgrades)
		{
			_content.AddChild(UpgradeCard(upgrade));
		}
	}

	/// <summary>"+1 Gast gleichzeitig", "Flaschen 15 % billiger" …</summary>
	public static string EffectText(UpgradeDef upgrade)
	{
		int percent = (int)Math.Round(upgrade.Value * 100);
		return upgrade.Effect switch
		{
			UpgradeDef.EffectGuests => $"+{(int)Math.Round(upgrade.Value)} Gast gleichzeitig",
			UpgradeDef.EffectPatience => $"Gäste warten {percent} % länger",
			UpgradeDef.EffectRush => $"Gäste kommen {percent} % öfter",
			UpgradeDef.EffectSupplier => $"Flaschen {percent} % billiger",
			UpgradeDef.EffectTips => $"+{percent} % Trinkgeld",
			_ => upgrade.Effect
		};
	}

	private Control UpgradeCard(UpgradeDef upgrade)
	{
		bool owned = Game.OwnsUpgrade(upgrade.Id);
		PanelContainer card = new PanelContainer();
		card.AddThemeStyleboxOverride("panel", Card(owned));
		HBoxContainer line = new HBoxContainer();
		line.AddThemeConstantOverride("separation", 14);
		card.AddChild(line);

		VBoxContainer text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		text.AddThemeConstantOverride("separation", 2);
		line.AddChild(text);
		text.AddChild(Holo.Text_(upgrade.Name, 16, owned ? Holo.Accent : Holo.Text));
		Label description = Holo.Text_(upgrade.Description, 12, Holo.TextDim);
		text.AddChild(description);
		text.AddChild(Holo.Text_("Wirkung: " + EffectText(upgrade) + (upgrade.Upkeep > 0 ? $"  ·  Unterhalt ₡{upgrade.Upkeep}/Woche" : "  ·  kein Unterhalt"), 12, Holo.Strong));

		VBoxContainer buy = new VBoxContainer { CustomMinimumSize = new Vector2(170f, 0f), Alignment = BoxContainer.AlignmentMode.Center };
		line.AddChild(buy);
		if (owned)
		{
			Label done = Holo.Text_("✓ eingebaut", 14, Holo.Accent);
			done.HorizontalAlignment = HorizontalAlignment.Center;
			buy.AddChild(done);
			return card;
		}
		string blocker = Game.UpgradeBlocker(upgrade.Id);
		Button button = Holo.Button($"Kaufen  ₡{upgrade.Price}", primary: blocker == null);
		button.Disabled = blocker != null;
		button.TooltipText = blocker ?? "";
		button.Pressed += () =>
		{
			bool ok = Game.BuyUpgrade(upgrade.Id, out string message);
			Say(message, ok);
			if (ok)
			{
				VoiceQueue.Enqueue(FlokiAdvisor.Name, FlokiOn(upgrade.Id));
			}
			Refresh();
		};
		buy.AddChild(button);
		if (blocker != null)
		{
			Label why = Holo.Text_(blocker, 11, new Color(1f, 0.6f, 0.5f));
			why.HorizontalAlignment = HorizontalAlignment.Center;
			buy.AddChild(why);
		}
		return card;
	}

	/// <summary>Floki's comment on a new upgrade.</summary>
	private static string FlokiOn(string id) => id switch
	{
		"barhocker" => "Zwei Hocker mehr. Zwei Gäste mehr, die sich bei mir über dich beschweren.",
		"musikbox" => "Eine Musikbox. Wenn sie das Lied vom einsamen Frachter spielt, schalte ich mich ab.",
		"leuchtreklame" => "Unser Name in Neon. Jetzt findet uns jeder. Auch die, die uns nicht finden sollten.",
		"kuehllager" => "Ein Kühllager. Endlich ein Raum, der so kühl ist wie ich.",
		"deko" => "Lampen und ein ausgestopfter Krebs. Geschmack kann man nicht kaufen. Aber Lampen.",
		_ => "Eingebaut. Ich trage es in die Bücher ein."
	};

	// ---- Wochenbuch ----

	private void BuildBook()
	{
		int credits = Game.Credits;
		_info.Text = $"Am Schichtende fällig: Liegegebühr ₡{StarCafeGame.DockingFee} · Energie ₡{StarCafeGame.EnergyCost}"
			+ (Game.WeeklyCosts > StarCafeGame.DockingFee + StarCafeGame.EnergyCost ? $" · Unterhalt ₡{Game.WeeklyCosts - StarCafeGame.DockingFee - StarCafeGame.EnergyCost}" : "")
			+ $"  =  ₡{Game.WeeklyCosts}.";

		if (credits < 0 || Game.DebtWeeks > 0)
		{
			int weeks = Game.DebtWeeks;
			string warning = credits < 0
				? $"Die Kasse ist im Minus ({GameHud.Money(credits, sign: false)}). Am Schichtende kommen 10 % Zinsen dazu"
					+ (weeks + 1 >= StarCafeGame.DebtWeeksBeforeConsequences ? " – und die Hafenverwaltung kürzt das Gastrecht." : ".")
				: $"Letzte Woche endete im Minus. Bleibt die Kasse im Plus, ist die Sache erledigt.";
			_content.AddChild(Holo.Text_("⚠ " + warning, 14, UiKit.Bad));
		}

		WeekReport now = new WeekReport(Game.Ledger.ToList(), credits, Game.DebtWeeks, new List<string>());
		_content.AddChild(Holo.Caption("Diese Woche bisher", 11));
		AddGroups(now);
		_content.AddChild(Holo.Text_($"Ergebnis bisher {GameHud.Money(now.Result)} – vor den Wochenkosten.", 13, now.Result >= 0 ? Holo.Accent : Holo.Strong));

		IReadOnlyList<LedgerEntry> lines = Game.Ledger;
		if (lines.Count > 0)
		{
			_content.AddChild(Holo.Caption("Letzte Buchungen", 11));
			foreach (LedgerEntry entry in lines.Reverse().Take(10))
			{
				_content.AddChild(BookLine(entry.Text, entry.Amount, 12));
			}
		}

		WeekReport last = Game.LastWeekReport;
		if (last.Lines.Count > 0)
		{
			_content.AddChild(Holo.Caption("Letzte Woche", 11));
			AddGroups(last);
			_content.AddChild(Holo.Text_($"Ergebnis {GameHud.Money(last.Result)}  ·  Kasse danach {GameHud.Money(last.Balance, sign: false)}", 13, Holo.TextDim));
		}
	}

	private void AddGroups(WeekReport report)
	{
		bool any = false;
		foreach ((LedgerCategory category, int amount) in report.Groups())
		{
			if (amount != 0)
			{
				_content.AddChild(BookLine(GameHud.CategoryName(category), amount, 14));
				any = true;
			}
		}
		if (!any)
		{
			_content.AddChild(Holo.Text_("Noch keine Buchungen.", 13, Holo.TextDim));
		}
	}

	private static Control BookLine(string text, int amount, int size)
	{
		HBoxContainer line = new HBoxContainer();
		Label name = Holo.Text_(text, size);
		name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		line.AddChild(name);
		Label money = Holo.Text_(GameHud.Money(amount), size, amount >= 0 ? new Color(0.55f, 1f, 0.7f) : new Color(1f, 0.6f, 0.5f));
		money.AutowrapMode = TextServer.AutowrapMode.Off;
		money.HorizontalAlignment = HorizontalAlignment.Right;
		line.AddChild(money);
		return line;
	}
}

/// <summary>Six bottle slots on a shelf: full bottles, the started one, ordered ones (outline).</summary>
public partial class ShelfGauge : Control
{
	public int Portions { get; set; }

	public int Coming { get; set; }

	public override void _Draw()
	{
		int per = StarCafeGame.PortionsPerBottle;
		int full = Portions / per;
		int part = Portions % per;
		float w = 18f, gap = 6f, h = Size.Y - 4f;
		for (int i = 0; i < StarCafeGame.MaxBottles; i++)
		{
			float x = i * (w + gap);
			Rect2 body = new Rect2(x, 8f, w, h - 8f);
			Rect2 neck = new Rect2(x + w * 0.32f, 1f, w * 0.36f, 8f);
			float fill = i < full ? 1f : (i == full && part > 0 ? part / (float)per : -1f);
			int pending = i - (full + (part > 0 ? 1 : 0));
			if (fill > 0f)
			{
				DrawRect(body, new Color(0.08f, 0.2f, 0.24f, 0.9f));
				float fh = (body.Size.Y - 2f) * fill;
				DrawRect(new Rect2(x + 1f, body.End.Y - 1f - fh, w - 2f, fh), new Color(Holo.Accent, 0.65f));
				DrawRect(body, Holo.Line, false, 1f);
				DrawRect(neck, Holo.Line, false, 1f);
			}
			else if (pending >= 0 && pending < Coming)
			{
				// Ordered: a dashed outline, it comes tonight.
				Color c = new Color(Holo.Strong, 0.8f);
				for (float y = body.Position.Y; y < body.End.Y; y += 5f)
				{
					DrawLine(new Vector2(x, y), new Vector2(x, Mathf.Min(y + 2.5f, body.End.Y)), c, 1f);
					DrawLine(new Vector2(x + w, y), new Vector2(x + w, Mathf.Min(y + 2.5f, body.End.Y)), c, 1f);
				}
				DrawLine(new Vector2(x, body.End.Y), new Vector2(x + w, body.End.Y), c, 1f);
				DrawRect(neck, new Color(c, 0.5f), false, 1f);
			}
			else
			{
				DrawRect(body, new Color(1f, 1f, 1f, 0.06f), false, 1f);
			}
		}
	}
}
