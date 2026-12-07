using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The "Markt" tab of the supply terminal: three columns built in code.
///   left   – the traders at the Kreuzweg (emblem in faction colour, standing bar, price tendency, status);
///   middle – the chosen trader: greeting, standing, loyalty, delivery, running effects, his goods with price,
///            trend, hold and buy buttons;
///   right  – the chosen good on the market: 12-week price chart with all offers, supply and demand,
///            every offer side by side and how the price at the chosen trader comes about.
/// All numbers come from the backend (<see cref="StarCafeGame"/>: TraderStatus, Quote, QuotesFor, MarketGood).
/// </summary>
public static class MarketView
{
	public static string SelectedTrader { get; private set; } = "silberkiel_kontor";

	public static string SelectedGood { get; private set; } = "";

	/// <summary>Stays while the tab is rebuilt (sounds must not hang on nodes that are freed).</summary>
	private static Node _sfxHost;

	private static float _leftScroll;

	private static float _midScroll;

	private static float _rightScroll;

	private static StarCafeGame Game => StarCafeGame.Current;

	public static readonly Color Good = new Color(0.55f, 1f, 0.7f);

	public static readonly Color Bad = new Color(1f, 0.6f, 0.5f);

	/// <summary>Chooses what the tab shows (e.g. "Markt ›" from the shelf): a good, and a trader who sells it.</summary>
	public static void Select(string traderId, string goodId)
	{
		if (!string.IsNullOrEmpty(traderId))
		{
			SelectedTrader = traderId;
		}
		if (!string.IsNullOrEmpty(goodId))
		{
			SelectedGood = goodId;
		}
		_midScroll = 0f;
		_rightScroll = 0f;
	}

	public static Color FactionColor(TraderDef trader) => WorldStage.FactionColor(trader?.Faction ?? "");

	/// <summary>Fills the market tab. <paramref name="say"/> shows a message, <paramref name="refresh"/> rebuilds the window.</summary>
	public static void Build(HBoxContainer host, Action<string, bool> say, Action refresh)
	{
		_sfxHost = host;
		TraderDef trader = Game.Trader(SelectedTrader) ?? Game.Traders.FirstOrDefault();
		if (trader == null)
		{
			host.AddChild(Holo.Text_("Keine Händler (Data/Economy/traders.json fehlt).", 14, Bad));
			return;
		}
		SelectedTrader = trader.Id;
		if (string.IsNullOrEmpty(SelectedGood) || Game.MarketGood(SelectedGood) == null)
		{
			SelectedGood = trader.Goods.Keys.FirstOrDefault() ?? "";
		}

		host.AddChild(TraderColumn(refresh));
		host.AddChild(TraderDetail(trader, say, refresh));
		host.AddChild(GoodColumn(refresh));
	}

	// ---------------------------------------------------------------- left: traders

	private static Control TraderColumn(Action refresh)
	{
		VBoxContainer column = new VBoxContainer { CustomMinimumSize = new Vector2(236f, 0f) };
		column.AddThemeConstantOverride("separation", 6);
		column.AddChild(Holo.Caption("Händler am Kreuzweg", 11));
		VBoxContainer list = new VBoxContainer();
		list.AddThemeConstantOverride("separation", 5);
		ScrollContainer scroll = Scroll(list, () => _leftScroll, v => _leftScroll = v);
		column.AddChild(scroll);
		foreach (TraderDef trader in Game.Traders)
		{
			TraderStatus status = Game.TraderStatus(trader.Id);
			string id = trader.Id;
			list.AddChild(TraderCard(status, trader.Id == SelectedTrader, () =>
			{
				if (SelectedTrader == id)
				{
					return;
				}
				SelectedTrader = id;
				if (!trader.Sells(SelectedGood))
				{
					SelectedGood = trader.Goods.Keys.FirstOrDefault() ?? SelectedGood;
				}
				_midScroll = 0f;
				BarSfx.Play(_sfxHost, BarSfx.Kind.Page, 0.4f);
				refresh();
			}));
		}
		return column;
	}

	/// <summary>Standing, loyalty, a dead key figure and trader-wide price effects together (1.0 = list).</summary>
	public static double PriceTendency(TraderStatus status)
	{
		double factor = status.StandingFactor * status.LoyaltyFactor;
		if (status.Weakened)
		{
			factor *= 1.2;
		}
		foreach (ActiveMarketEffect effect in status.Effects.Where(e => string.IsNullOrWhiteSpace(e.Good)))
		{
			factor *= Math.Max(0.1, 1.0 + effect.Price);
		}
		return factor;
	}

	private static Control TraderCard(TraderStatus status, bool selected, Action onClick)
	{
		TraderDef trader = status.Trader;
		Color faction = FactionColor(trader);
		PanelContainer card = Clickable(CardBox(selected, faction, false), CardBox(selected, faction, true), onClick);
		card.TooltipText = trader.Description;

		HBoxContainer row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 9);
		card.AddChild(row);
		row.AddChild(new TraderEmblem { Trader = trader, Closed = !status.Open, Selected = selected, CustomMinimumSize = new Vector2(38f, 42f) });

		VBoxContainer text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		text.AddThemeConstantOverride("separation", 1);
		row.AddChild(text);
		text.AddChild(L(trader.Name, 13, selected ? Colors.White : Holo.Text, heading: true));
		text.AddChild(L(FactionInfo.DisplayName(status.Trader.FactionValue), 10, faction.Lightened(0.25f)));

		HBoxContainer chips = new HBoxContainer();
		chips.AddThemeConstantOverride("separation", 4);
		text.AddChild(chips);
		if (!status.Open)
		{
			string why = status.Blocker.StartsWith("Embargo") ? "Embargo" : !status.Present ? "nicht da" : "gesperrt";
			chips.AddChild(Chip(why, !status.Present && !status.Blocker.StartsWith("Embargo") ? Holo.TextDim : Bad));
		}
		else
		{
			double tendency = PriceTendency(status) - 1.0;
			chips.AddChild(Math.Abs(tendency) < 0.005 ? Chip("Preise ±0", Holo.TextDim) : Chip("Preise " + MarketText.Percent(tendency), tendency < 0 ? Good : Bad));
		}
		if (trader.Illegal)
		{
			chips.AddChild(Chip("Schmuggel", Holo.Strong));
		}
		else if (trader.Presence < 1.0 && status.Present)
		{
			chips.AddChild(Chip("im Hafen", Good));
		}
		text.AddChild(new StandingBar { Value = status.Standing, Minimum = trader.MinStanding, CustomMinimumSize = new Vector2(0f, 6f), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
		return card;
	}

	// ---------------------------------------------------------------- middle: one trader

	private static Control TraderDetail(TraderDef trader, Action<string, bool> say, Action refresh)
	{
		TraderStatus status = Game.TraderStatus(trader.Id);
		Color faction = FactionColor(trader);
		VBoxContainer column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		column.AddThemeConstantOverride("separation", 6);

		// Header: emblem, name, who, greeting
		PanelContainer head = new PanelContainer();
		StyleBoxFlat headBox = new StyleBoxFlat
		{
			BgColor = new Color(faction.Darkened(0.78f), 0.75f),
			BorderColor = new Color(faction, 0.55f),
			ShadowColor = new Color(faction, 0.12f),
			ShadowSize = 6
		};
		headBox.SetBorderWidthAll(1);
		headBox.BorderWidthLeft = 3;
		headBox.SetCornerRadiusAll(5);
		headBox.SetContentMarginAll(8);
		headBox.ContentMarginLeft = 10;
		head.AddThemeStyleboxOverride("panel", headBox);
		column.AddChild(head);
		HBoxContainer headRow = new HBoxContainer();
		headRow.AddThemeConstantOverride("separation", 12);
		head.AddChild(headRow);
		headRow.AddChild(new TraderEmblem { Trader = trader, Closed = !status.Open, Selected = true, Big = true, CustomMinimumSize = new Vector2(56f, 62f) });
		VBoxContainer who = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		who.AddThemeConstantOverride("separation", 2);
		headRow.AddChild(who);
		who.AddChild(L(trader.Name, 18, faction.Lightened(0.45f), heading: true));
		who.AddChild(L(trader.Owner + "  ·  " + FactionInfo.DisplayName(trader.FactionValue), 11, Holo.TextDim));
		string greeting = status.Greeting;
		if (!string.IsNullOrWhiteSpace(greeting))
		{
			Label quote = Holo.Text_(greeting, 12, new Color(0.8f, 0.88f, 0.9f));
			quote.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			who.AddChild(quote);
		}

		// Facts as chips: standing, loyalty, delivery, contraband
		HFlowContainer facts = new HFlowContainer();
		facts.AddThemeConstantOverride("h_separation", 5);
		facts.AddThemeConstantOverride("v_separation", 4);
		column.AddChild(facts);
		double standingPct = status.StandingFactor - 1.0;
		facts.AddChild(Fact("Ansehen", $"{ReputationText.LevelName(status.Level)} {Signed(status.Standing)}", Math.Abs(standingPct) < 0.005 ? null : MarketText.Percent(standingPct), standingPct <= 0));
		double loyaltyPct = status.LoyaltyFactor - 1.0;
		facts.AddChild(Fact("Kunde", $"{status.LoyaltyName} {status.Loyalty}/100", Math.Abs(loyaltyPct) < 0.005 ? null : MarketText.Percent(loyaltyPct), true));
		facts.AddChild(Fact("Lieferung", trader.HasExpress ? "Nacht · Express " + MarketText.Percent(trader.Express.Value) : "Nachtlieferung, kein Express", null, true));
		if (trader.Presence < 1.0)
		{
			facts.AddChild(Fact("Am Kreuzweg", $"{(int)Math.Round(trader.Presence * 100)} % der Wochen", null, true));
		}
		if (trader.Illegal)
		{
			facts.AddChild(Fact("Schmuggel", $"Fahndung +{trader.Wanted} · Beschlagnahme {(int)Math.Round(Game.SeizeChance * 100)} %", null, false, Holo.Strong));
		}
		if (status.Weakened)
		{
			facts.AddChild(Fact("Geschwächt", FactionInfo.KeyFigure(trader.FactionValue) + " ist tot", "+20 %", false, Bad));
		}

		if (!status.Open)
		{
			column.AddChild(Banner("⚠ " + status.Blocker, Bad));
		}
		foreach (ActiveMarketEffect effect in status.Effects.Where(e => string.IsNullOrWhiteSpace(e.Good) || trader.Sells(e.Good)))
		{
			column.AddChild(EffectLine(effect));
		}

		HBoxContainer goodsHead = new HBoxContainer();
		column.AddChild(goodsHead);
		Label caption = Holo.Caption("Waren · eine Zeile wählen für die Marktlage", 11);
		caption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		goodsHead.AddChild(caption);
		goodsHead.AddChild(Holo.Caption("Laderaum   Verlauf     Preis/Fl.", 10));

		VBoxContainer goods = new VBoxContainer();
		goods.AddThemeConstantOverride("separation", 4);
		column.AddChild(Scroll(goods, () => _midScroll, v => _midScroll = v));
		foreach (IngredientDef ingredient in Game.StockedIngredients.Where(i => trader.Sells(i.Id)))
		{
			goods.AddChild(GoodRow(trader, ingredient, say, refresh));
		}
		return column;
	}

	private static Control GoodRow(TraderDef trader, IngredientDef ingredient, Action<string, bool> say, Action refresh)
	{
		PriceQuote quote = Game.Quote(trader.Id, ingredient.Id);
		PriceQuote express = trader.HasExpress ? Game.Quote(trader.Id, ingredient.Id, express: true) : null;
		MarketGood market = Game.MarketGood(ingredient.Id);
		bool selected = ingredient.Id == SelectedGood;
		string id = ingredient.Id;
		PanelContainer row = Clickable(RowBox(selected, false), RowBox(selected, true), () =>
		{
			if (SelectedGood == id)
			{
				return;
			}
			SelectedGood = id;
			_rightScroll = 0f;
			refresh();
		});
		row.TooltipText = Breakdown(quote);

		HBoxContainer line = new HBoxContainer();
		line.AddThemeConstantOverride("separation", 6);
		row.AddChild(line);
		line.AddChild(Holo.Icon(ingredient.Color, ingredient.Name.Substring(0, Math.Min(2, ingredient.Name.Length)), 30f));

		VBoxContainer name = new VBoxContainer { CustomMinimumSize = new Vector2(100f, 0f), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		name.AddThemeConstantOverride("separation", 0);
		line.AddChild(name);
		// long names are cut with "…" instead of widening the whole window
		Label title = L(ingredient.Name, 13, Holo.Text, heading: true);
		title.ClipText = true;
		title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		title.TooltipText = ingredient.Name;
		name.AddChild(title);
		PriceQuote best = Game.BestQuote(ingredient.Id);
		bool cheapest = best != null && quote.CanBuy && quote.Price <= best.Price;
		int shelf = (Game.Portions(ingredient.Id) + StarCafeGame.PortionsPerBottle - 1) / StarCafeGame.PortionsPerBottle + Game.PendingBottles(ingredient.Id);
		name.AddChild(L(cheapest ? "★ bester Preis" : $"Regal {shelf}/{StarCafeGame.MaxBottles}", 10, cheapest ? Good : Holo.TextDim));

		line.AddChild(new HoldPips { Capacity = trader.Capacity, Stock = quote.Stock, Color = FactionColor(trader), CustomMinimumSize = new Vector2(52f, 16f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
		line.AddChild(new Sparkline { Points = market?.History ?? new List<int>(), CustomMinimumSize = new Vector2(52f, 26f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });

		VBoxContainer price = new VBoxContainer { CustomMinimumSize = new Vector2(58f, 0f), Alignment = BoxContainer.AlignmentMode.Center };
		price.AddThemeConstantOverride("separation", -2);
		line.AddChild(price);
		Color priceColor = quote.Ratio <= 0.92 ? Good : quote.Ratio >= 1.12 ? Holo.Strong : Holo.Text;
		Label amount = L("₡" + quote.Price, 18, quote.CanBuy ? priceColor : Holo.TextDim, heading: true);
		amount.HorizontalAlignment = HorizontalAlignment.Right;
		price.AddChild(amount);
		Label change = L(ChangeText(quote.Change), 10, quote.Change > 0 ? Bad : quote.Change < 0 ? Good : Holo.TextDim);
		change.HorizontalAlignment = HorizontalAlignment.Right;
		price.AddChild(change);

		int free = Game.FreeShelf(ingredient.Id);
		Button buy = Holo.Button("+1", primary: quote.CanBuy && free > 0 && Game.Credits >= quote.Price);
		buy.CustomMinimumSize = new Vector2(40f, 0f);
		buy.Disabled = !quote.CanBuy || free <= 0 || Game.Credits < quote.Price;
		buy.TooltipText = !quote.CanBuy ? quote.Blocker : free <= 0 ? "Das Regal ist voll." : Game.Credits < quote.Price ? $"Zu wenig Credits (₡{quote.Price})." : "1 Flasche – kommt mit der Nachtlieferung.";
		buy.Pressed += () => Buy(trader, ingredient, false, say, refresh);
		line.AddChild(buy);

		if (express != null)
		{
			Button now = Holo.Button("Express ₡" + express.Price);
			now.AddThemeFontSizeOverride("font_size", 12);
			now.CustomMinimumSize = new Vector2(86f, 0f);
			now.Disabled = !express.CanBuy || free <= 0 || Game.Credits < express.Price;
			now.TooltipText = !express.CanBuy ? express.Blocker : free <= 0 ? "Das Regal ist voll." : Game.Credits < express.Price ? $"Zu wenig Credits (₡{express.Price})." : "Sofort im Regal.";
			now.Pressed += () => Buy(trader, ingredient, true, say, refresh);
			line.AddChild(now);
		}
		else
		{
			line.AddChild(new Control { CustomMinimumSize = new Vector2(86f, 0f) });
		}
		return row;
	}

	private static void Buy(TraderDef trader, IngredientDef ingredient, bool express, Action<string, bool> say, Action refresh)
	{
		SelectedGood = ingredient.Id;
		StockOrderResult result = Game.BuyBottles(trader.Id, ingredient.Id, 1, express);
		say(result.Message, result.Ok);
		refresh();
	}

	// ---------------------------------------------------------------- right: one good on the market

	private static Control GoodColumn(Action refresh)
	{
		VBoxContainer content = new VBoxContainer();
		content.AddThemeConstantOverride("separation", 6);
		ScrollContainer scroll = Scroll(content, () => _rightScroll, v => _rightScroll = v);
		scroll.CustomMinimumSize = new Vector2(306f, 0f);
		scroll.SizeFlagsHorizontal = Control.SizeFlags.Fill;

		MarketGood good = Game.MarketGood(SelectedGood);
		if (good == null)
		{
			content.AddChild(Holo.Text_("Wähle eine Ware.", 13, Holo.TextDim));
			return scroll;
		}
		IngredientDef ingredient = good.Ingredient;
		List<PriceQuote> offers = Game.QuotesFor(ingredient.Id).ToList();

		HBoxContainer title = new HBoxContainer();
		title.AddThemeConstantOverride("separation", 8);
		content.AddChild(title);
		title.AddChild(Holo.Icon(ingredient.Color, ingredient.Name.Substring(0, Math.Min(2, ingredient.Name.Length)), 26f));
		VBoxContainer titleText = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		titleText.AddThemeConstantOverride("separation", 0);
		title.AddChild(titleText);
		titleText.AddChild(L(ingredient.Name, 16, Holo.Accent, heading: true));
		titleText.AddChild(L($"Marktlage · Liste ₡{StarCafeGame.PortionsPerBottle * ingredient.Price} je Flasche", 10, Holo.TextDim));
		double indexPct = good.Index - 1.0;
		title.AddChild(Chip(Math.Abs(indexPct) < 0.005 ? "normal" : MarketText.Percent(indexPct), Math.Abs(indexPct) < 0.005 ? Holo.TextDim : indexPct > 0 ? Bad : Good));

		content.AddChild(new PriceChart
		{
			Points = good.History,
			ListPrice = StarCafeGame.PortionsPerBottle * ingredient.Price,
			Offers = offers.Select(q => (q.Price, FactionColor(q.Trader), q.CanBuy, q.Trader.Id == SelectedTrader)).ToList(),
			Animate = PriceChart.LastGood != ingredient.Id,
			CustomMinimumSize = new Vector2(0f, 134f)
		});
		PriceChart.LastGood = ingredient.Id;

		content.AddChild(new SupplyDemandGauge { Supply = good.Supply, Demand = good.Demand, CustomMinimumSize = new Vector2(0f, 40f) });
		foreach (ActiveMarketEffect cause in good.Causes)
		{
			content.AddChild(EffectLine(cause));
		}

		content.AddChild(Holo.Caption("Angebote am Kreuzweg", 11));
		int top = Math.Max(1, offers.Max(o => o.Price));
		PriceQuote cheapest = offers.Where(o => o.CanBuy).OrderBy(o => o.Price).FirstOrDefault();
		foreach (PriceQuote offer in offers)
		{
			content.AddChild(OfferRow(offer, top, offer == cheapest, refresh));
		}

		PriceQuote here = offers.FirstOrDefault(o => o.Trader.Id == SelectedTrader);
		if (here != null)
		{
			Label how = Holo.Caption("Preisaufbau · " + here.Trader.Name, 11);
			how.ClipText = true;
			how.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			how.TooltipText = "So entsteht der Preis bei " + here.Trader.Name;
			content.AddChild(how);
			content.AddChild(FactorRow("Listenpreis (" + StarCafeGame.PortionsPerBottle + " Portionen)", "₡" + here.ListPrice, Holo.Text));
			foreach (PriceFactor factor in here.Factors)
			{
				double pct = factor.Multiplier - 1.0;
				if (Math.Abs(pct) < 0.005)
				{
					continue;
				}
				content.AddChild(FactorRow(factor.Label, MarketText.Percent(pct), pct < 0 ? Good : Bad));
			}
			HBoxContainer sum = FactorRow("= je Flasche", "₡" + here.Price, Holo.Accent);
			sum.GetChild<Label>(0).AddThemeColorOverride("font_color", Holo.Accent);
			sum.GetChild<Label>(1).AddThemeFontSizeOverride("font_size", 15);
			content.AddChild(sum);
		}
		else
		{
			content.AddChild(Holo.Text_($"{Game.Trader(SelectedTrader)?.Name} führt {ingredient.Name} nicht.", 12, Holo.TextDim));
		}
		return scroll;
	}

	private static Control OfferRow(PriceQuote offer, int top, bool cheapest, Action refresh)
	{
		bool selected = offer.Trader.Id == SelectedTrader;
		string id = offer.Trader.Id;
		PanelContainer row = Clickable(RowBox(selected, false, compact: true), RowBox(selected, true, compact: true), () =>
		{
			if (SelectedTrader == id)
			{
				return;
			}
			SelectedTrader = id;
			_midScroll = 0f;
			refresh();
		});
		row.TooltipText = offer.CanBuy ? Breakdown(offer) : offer.Blocker;
		HBoxContainer line = new HBoxContainer();
		line.AddThemeConstantOverride("separation", 6);
		row.AddChild(line);
		line.AddChild(new TraderEmblem { Trader = offer.Trader, Closed = !offer.CanBuy, CustomMinimumSize = new Vector2(18f, 20f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
		Label name = L(offer.Trader.Name, 11, offer.CanBuy ? Holo.Text : Holo.TextDim);
		name.CustomMinimumSize = new Vector2(118f, 0f);
		name.ClipText = true;
		name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		line.AddChild(name);
		line.AddChild(new OfferBar
		{
			Fraction = offer.Price / (float)top,
			Color = FactionColor(offer.Trader),
			Dim = !offer.CanBuy,
			Best = cheapest,
			CustomMinimumSize = new Vector2(60f, 12f),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
		});
		Label price = L(offer.CanBuy ? "₡" + offer.Price : "–", 12, cheapest ? Good : offer.CanBuy ? Holo.Text : Holo.TextDim, heading: true);
		price.CustomMinimumSize = new Vector2(34f, 0f);
		price.HorizontalAlignment = HorizontalAlignment.Right;
		line.AddChild(price);
		return row;
	}

	private static HBoxContainer FactorRow(string label, string value, Color color)
	{
		HBoxContainer row = new HBoxContainer();
		Label name = L(label, 11, Holo.TextDim);
		name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		name.ClipText = true;
		row.AddChild(name);
		Label amount = L(value, 12, color, heading: true);
		amount.HorizontalAlignment = HorizontalAlignment.Right;
		row.AddChild(amount);
		return row;
	}

	// ---------------------------------------------------------------- pieces

	/// <summary>Tooltip text: how the price comes about.</summary>
	public static string Breakdown(PriceQuote quote)
	{
		if (quote == null)
		{
			return "";
		}
		List<string> lines = new List<string> { $"Listenpreis ₡{quote.ListPrice}" };
		foreach (PriceFactor factor in quote.Factors)
		{
			double pct = factor.Multiplier - 1.0;
			if (Math.Abs(pct) >= 0.005)
			{
				lines.Add($"{MarketText.Percent(pct),7}  {factor.Label}");
			}
		}
		lines.Add($"= ₡{quote.Price} je Flasche");
		if (!quote.CanBuy)
		{
			lines.Add(quote.Blocker);
		}
		return string.Join("\n", lines);
	}

	private static string ChangeText(int change) => change > 0 ? "▲ +" + change : change < 0 ? "▼ –" + -change : "= Vorwoche";

	private static string Signed(int value) => value > 0 ? "+" + value : value < 0 ? "–" + -value : "±0";

	/// <summary>A label that never wraps.</summary>
	public static Label L(string text, int size, Color color, bool heading = false)
	{
		Label label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.Off, VerticalAlignment = VerticalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", color);
		if (heading)
		{
			label.AddThemeFontOverride("font", UiTheme.HeadingFont);
		}
		return label;
	}

	/// <summary>Small rounded tag: "Preise –9 %", "Schmuggel".</summary>
	public static Control Chip(string text, Color color)
	{
		PanelContainer chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
		StyleBoxFlat box = new StyleBoxFlat { BgColor = new Color(color, 0.14f), BorderColor = new Color(color, 0.55f) };
		box.SetBorderWidthAll(1);
		box.SetCornerRadiusAll(3);
		box.ContentMarginLeft = 5;
		box.ContentMarginRight = 5;
		box.ContentMarginTop = 0;
		box.ContentMarginBottom = 1;
		chip.AddThemeStyleboxOverride("panel", box);
		chip.AddChild(L(text, 10, color.Lightened(0.15f)));
		return chip;
	}

	private static Control Fact(string caption, string value, string effect, bool goodWhenNegative, Color? tint = null)
	{
		Color color = tint ?? Holo.Line;
		PanelContainer fact = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		StyleBoxFlat box = new StyleBoxFlat { BgColor = new Color(0.03f, 0.07f, 0.1f, 0.8f), BorderColor = new Color(color, 0.35f) };
		box.SetBorderWidthAll(1);
		box.SetCornerRadiusAll(4);
		box.ContentMarginLeft = 7;
		box.ContentMarginRight = 7;
		box.ContentMarginTop = 2;
		box.ContentMarginBottom = 3;
		fact.AddThemeStyleboxOverride("panel", box);
		HBoxContainer row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 6);
		fact.AddChild(row);
		row.AddChild(L(caption.ToUpperInvariant(), 9, tint ?? Holo.TextDim));
		row.AddChild(L(value, 11, Holo.Text));
		if (effect != null)
		{
			bool negative = effect.StartsWith("–");
			row.AddChild(L(effect, 11, negative == goodWhenNegative ? Good : Bad, heading: true));
		}
		return fact;
	}

	private static Control Banner(string text, Color color)
	{
		PanelContainer banner = new PanelContainer();
		StyleBoxFlat box = new StyleBoxFlat { BgColor = new Color(color.Darkened(0.7f), 0.6f), BorderColor = new Color(color, 0.7f) };
		box.SetBorderWidthAll(1);
		box.SetCornerRadiusAll(4);
		box.SetContentMarginAll(6);
		box.ContentMarginLeft = 10;
		banner.AddThemeStyleboxOverride("panel", box);
		Label label = Holo.Text_(text, 12, color.Lightened(0.2f));
		banner.AddChild(label);
		return banner;
	}

	/// <summary>"◆ Lagerpartner der Grauen Hände: –20 % · noch 4 Wo." – decisions ◆, market news ◇.</summary>
	public static Control EffectLine(ActiveMarketEffect effect)
	{
		HBoxContainer row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 6);
		Color color = effect.Embargo ? Bad : effect.Price < 0 || effect.Supply > 0 ? Good : Holo.Strong;
		row.AddChild(L(effect.FromEvent ? "◆" : "◇", 11, color));
		Label text = Holo.Text_(effect.Text, 11, color.Lightened(0.1f));
		text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		text.TooltipText = (effect.FromEvent ? "Folge deiner Entscheidung: " : "Marktmeldung: ") + effect.Title;
		text.MouseFilter = Control.MouseFilterEnum.Stop;
		row.AddChild(text);
		int left = Game.MarketWeeksLeft(effect);
		row.AddChild(L(left <= 1 ? "letzte Woche" : $"noch {left} Wo.", 10, Holo.TextDim));
		return row;
	}

	private static StyleBoxFlat CardBox(bool selected, Color faction, bool hover)
	{
		StyleBoxFlat box = new StyleBoxFlat
		{
			BgColor = selected ? new Color(faction.Darkened(0.72f), 0.85f) : hover ? Holo.GlassLight : new Color(0.03f, 0.06f, 0.09f, 0.7f),
			BorderColor = selected ? faction.Lightened(0.2f) : new Color(0.35f, 0.85f, 0.95f, hover ? 0.55f : 0.22f),
			ShadowColor = new Color(faction, selected ? 0.35f : 0f),
			ShadowSize = selected ? 7 : 0
		};
		box.SetBorderWidthAll(selected ? 2 : 1);
		box.SetCornerRadiusAll(5);
		box.SetContentMarginAll(6);
		box.ContentMarginRight = 8;
		return box;
	}

	private static StyleBoxFlat RowBox(bool selected, bool hover, bool compact = false)
	{
		StyleBoxFlat box = Holo.Slot(selected, hover);
		box.SetContentMarginAll(compact ? 3 : 5);
		box.ContentMarginLeft = compact ? 5 : 8;
		box.ContentMarginRight = compact ? 6 : 8;
		if (selected)
		{
			box.ShadowSize = 4;
		}
		return box;
	}

	/// <summary>A panel that reacts to hover and left click (children let the mouse through).</summary>
	private static PanelContainer Clickable(StyleBoxFlat normal, StyleBoxFlat hover, Action onClick)
	{
		PanelContainer panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
		panel.AddThemeStyleboxOverride("panel", normal);
		panel.MouseEntered += () => panel.AddThemeStyleboxOverride("panel", hover);
		panel.MouseExited += () => panel.AddThemeStyleboxOverride("panel", normal);
		panel.GuiInput += e =>
		{
			if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
			{
				panel.AcceptEvent();
				onClick();
			}
		};
		return panel;
	}

	/// <summary>A vertical scroll that keeps its position when the tab is rebuilt.</summary>
	private static ScrollContainer Scroll(Control content, Func<float> get, Action<float> set)
	{
		ScrollContainer scroll = UiKit.Scroll(content);
		// keep the room for the scroll bar even while it is hidden: a bar that comes and goes changes the width,
		// the wrapped texts reflow, the height changes and the bar flips again – every frame
		scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Reserve;
		scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, get());
		scroll.GetVScrollBar().ValueChanged += v => set((float)v);
		return scroll;
	}
}

// ==================================================================== drawn controls

/// <summary>A trader's crest: a hexagon in the faction colour with his letters; dimmed with a bar when closed.</summary>
public partial class TraderEmblem : Control
{
	public TraderDef Trader { get; set; }

	public bool Closed { get; set; }

	public bool Selected { get; set; }

	public bool Big { get; set; }

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		if (Selected)
		{
			// the pulse is a glow behind the crest that only changes its modulate – the crest itself is drawn once
			Glow glow = new Glow { Color = new Color(MarketView.FactionColor(Trader), 0.22f), Low = 0.35f, Swell = 0.08f, Speed = 3f, ShowBehindParent = true };
			glow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			glow.OffsetLeft = glow.OffsetTop = -4f;
			glow.OffsetRight = glow.OffsetBottom = 4f;
			AddChild(glow);
		}
	}

	public override void _Draw()
	{
		Color faction = MarketView.FactionColor(Trader);
		Vector2 c = Size / 2f;
		float r = Mathf.Min(Size.X, Size.Y) / 2f - 1f;
		Vector2[] hex = new Vector2[6];
		Vector2[] inner = new Vector2[6];
		for (int i = 0; i < 6; i++)
		{
			float a = Mathf.Pi / 3f * i - Mathf.Pi / 2f;
			hex[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
			inner[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r * 0.78f);
		}
		DrawColoredPolygon(hex, new Color(faction.Darkened(Closed ? 0.8f : 0.55f), 0.95f));
		DrawColoredPolygon(inner, new Color(faction.Darkened(Closed ? 0.85f : 0.7f), 1f));
		Vector2[] outline = hex.Append(hex[0]).ToArray();
		DrawPolyline(outline, Closed ? new Color(faction, 0.35f) : faction.Lightened(0.3f), Big ? 2f : 1.5f, true);
		DrawPolyline(inner.Append(inner[0]).ToArray(), new Color(faction.Lightened(0.2f), Closed ? 0.15f : 0.4f), 1f, true);
		// a little sheen on the upper left
		DrawLine(hex[5].Lerp(hex[0], 0.25f), hex[5].Lerp(hex[0], 0.75f), new Color(1f, 1f, 1f, Closed ? 0.06f : 0.22f), 1.5f, true);

		Font font = UiTheme.HeadingFont;
		int size = Mathf.Max(8, (int)(r * 0.72f));
		string letters = Trader?.Emblem ?? "?";
		Vector2 textSize = font.GetStringSize(letters, HorizontalAlignment.Left, -1, size);
		Vector2 pos = new Vector2(c.X - textSize.X / 2f, c.Y + size * 0.36f);
		DrawString(font, pos + new Vector2(1f, 1f), letters, HorizontalAlignment.Left, -1, size, new Color(0f, 0f, 0f, 0.6f));
		DrawString(font, pos, letters, HorizontalAlignment.Left, -1, size, Closed ? new Color(1f, 1f, 1f, 0.35f) : Colors.White);
		if (Closed && r > 12f)
		{
			DrawLine(c + new Vector2(-r * 0.55f, r * 0.55f), c + new Vector2(r * 0.55f, -r * 0.55f), new Color(1f, 0.45f, 0.4f, 0.8f), 2f, true);
		}
	}
}

/// <summary>Standing −100 … +100 as a thin bar from the middle, with a tick where the trader stops selling.</summary>
public partial class StandingBar : Control
{
	public int Value { get; set; }

	public int Minimum { get; set; }

	public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

	public override void _Draw()
	{
		float w = Size.X, h = Size.Y, mid = w / 2f;
		DrawRect(new Rect2(0f, h / 2f - 1.5f, w, 3f), new Color(1f, 1f, 1f, 0.07f));
		float x = mid + mid * Mathf.Clamp(Value / 100f, -1f, 1f);
		ReputationLevel level = ReputationState.LevelFor(Value);
		Color color = level switch
		{
			ReputationLevel.Feind => new Color(1f, 0.35f, 0.3f),
			ReputationLevel.Misstrauisch => new Color(1f, 0.65f, 0.35f),
			ReputationLevel.Wohlwollend => new Color(0.5f, 1f, 0.65f),
			ReputationLevel.Verbuendet => new Color(0.4f, 1f, 0.9f),
			_ => new Color(0.6f, 0.75f, 0.8f)
		};
		DrawRect(new Rect2(Mathf.Min(mid, x), h / 2f - 1.5f, Mathf.Abs(x - mid), 3f), color);
		DrawLine(new Vector2(mid, 0f), new Vector2(mid, h), new Color(1f, 1f, 1f, 0.25f), 1f);
		float min = mid + mid * Mathf.Clamp(Minimum / 100f, -1f, 1f);
		DrawLine(new Vector2(min, 0f), new Vector2(min, h), new Color(1f, 0.4f, 0.35f, 0.7f), 1f);
		DrawCircle(new Vector2(x, h / 2f), 2.5f, color.Lightened(0.3f));
	}
}

/// <summary>The trader's hold: one pip per bottle he can carry, lit for those he has.</summary>
public partial class HoldPips : Control
{
	public int Capacity { get; set; }

	public int Stock { get; set; }

	public Color Color { get; set; } = Holo.Accent;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		TooltipText = $"Laderaum: {Stock} von {Capacity} Flaschen";
	}

	public override void _Draw()
	{
		int perRow = Capacity > 6 ? (Capacity + 1) / 2 : Capacity;
		int rows = Capacity > 6 ? 2 : 1;
		float gap = 2f;
		float w = Mathf.Min(7f, (Size.X - gap * (perRow - 1)) / Mathf.Max(1, perRow));
		float h = rows == 2 ? (Size.Y - gap) / 2f : Size.Y * 0.7f;
		float top = rows == 2 ? 0f : (Size.Y - h) / 2f;
		Color lit = Stock <= Capacity / 4 ? new Color(1f, 0.7f, 0.3f) : Color.Lightened(0.25f);
		for (int i = 0; i < Capacity; i++)
		{
			int row = i / perRow, col = i % perRow;
			Rect2 pip = new Rect2(col * (w + gap), top + row * (h + gap), w, h);
			if (i < Stock)
			{
				DrawRect(pip, new Color(lit, 0.85f));
				DrawRect(new Rect2(pip.Position, new Vector2(pip.Size.X, 1f)), new Color(1f, 1f, 1f, 0.35f));
			}
			else
			{
				DrawRect(pip, new Color(1f, 1f, 1f, 0.08f), false, 1f);
			}
		}
		if (Stock <= 0)
		{
			Font font = UiTheme.BodyFont;
			DrawString(font, new Vector2(0f, Size.Y - 2f), "leer", HorizontalAlignment.Center, Size.X, 10, new Color(1f, 0.55f, 0.5f));
		}
	}
}

/// <summary>Tiny price curve of the last weeks, red when rising, green when falling.</summary>
public partial class Sparkline : Control
{
	public IReadOnlyList<int> Points { get; set; } = new List<int>();

	public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

	public override void _Draw()
	{
		if (Points.Count < 2)
		{
			return;
		}
		int min = Points.Min(), max = Points.Max();
		float span = Mathf.Max(1, max - min);
		Vector2[] line = new Vector2[Points.Count];
		for (int i = 0; i < Points.Count; i++)
		{
			float x = i / (float)(Points.Count - 1) * (Size.X - 4f) + 2f;
			float y = Size.Y - 3f - (Points[i] - min) / span * (Size.Y - 6f);
			line[i] = new Vector2(x, y);
		}
		int last = Points[^1], before = Points[^2];
		Color color = last > before ? MarketView.Bad : last < before ? MarketView.Good : Holo.Accent;
		Vector2[] area = line.Append(new Vector2(line[^1].X, Size.Y)).Append(new Vector2(line[0].X, Size.Y)).ToArray();
		if (Geometry2D.TriangulatePolygon(area).Length > 0)
		{
			DrawColoredPolygon(area, new Color(color, 0.1f));
		}
		DrawPolyline(line, new Color(color, 0.9f), 1.5f, true);
		DrawCircle(line[^1], 2.2f, color.Lightened(0.3f));
	}
}

/// <summary>
/// Price chart of a good: the reference price of the last weeks, the list price as a dashed line,
/// and on the right edge every trader's offer as a dot in his colour.
/// Everything is drawn once; the curve is revealed by widening a clip and the end point pulses
/// through modulate only, so no geometry is rebuilt per frame.
/// </summary>
public partial class PriceChart : Control
{
	public static string LastGood { get; set; } = "";

	public IReadOnlyList<int> Points { get; set; } = new List<int>();

	public int ListPrice { get; set; }

	public List<(int Price, Color Color, bool Open, bool Selected)> Offers { get; set; } = new List<(int, Color, bool, bool)>();

	public bool Animate { get; set; } = true;

	private const float Left = 30f, Right = 26f, Top = 12f, Bottom = 18f;

	private float _progress;

	private Control _clip;

	private ChartCurve _curve;

	private Glow _pulse;

	public Rect2 Plot => new Rect2(Left, Top, Size.X - Left - Right, Size.Y - Top - Bottom);

	public bool HasCurve => Points.Count >= 2;

	public Color CurveColor => !HasCurve ? Holo.Accent : Points[^1] > Points[^2] ? MarketView.Bad : Points[^1] < Points[^2] ? MarketView.Good : Holo.Accent;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_progress = Animate ? 0f : 1f;
		_clip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
		AddChild(_clip);
		_curve = new ChartCurve { Chart = this, MouseFilter = MouseFilterEnum.Ignore };
		_clip.AddChild(_curve);
		_pulse = new Glow { Color = new Color(CurveColor, 0.35f), Radius = 5f, Low = 0.15f, Swell = 0.7f, Speed = 4f, Size = new Vector2(24f, 24f), Visible = false };
		AddChild(_pulse);
		Resized += Layout;
		SetProcess(HasCurve && _progress < 1f);
		Layout();
	}

	public override void _Process(double delta)
	{
		_progress = Mathf.Min(1f, _progress + (float)delta * 2.6f);
		Reveal();
		if (_progress >= 1f)
		{
			SetProcess(false);
			_pulse.Visible = HasCurve;
			QueueRedraw();
		}
	}

	private void Layout()
	{
		_curve.Position = Vector2.Zero;
		_curve.Size = Size;
		_curve.QueueRedraw();
		Reveal();
		if (HasCurve)
		{
			_pulse.Position = PointAt(Points.Count - 1) - _pulse.Size / 2f;
			_pulse.Visible = _progress >= 1f;
		}
	}

	private void Reveal()
	{
		Rect2 plot = Plot;
		_clip.Position = Vector2.Zero;
		_clip.Size = new Vector2(_progress >= 1f ? Size.X : plot.Position.X + _progress * plot.Size.X + 4f, Size.Y);
	}

	public (float Min, float Max) Range()
	{
		List<int> all = Points.Concat(Offers.Select(o => o.Price)).Append(ListPrice).ToList();
		float min = all.Min(), max = all.Max();
		float pad = Mathf.Max(1f, (max - min) * 0.15f);
		return (Mathf.Max(0f, min - pad), max + pad);
	}

	public float Y(float price)
	{
		(float min, float max) = Range();
		Rect2 plot = Plot;
		return plot.End.Y - (price - min) / Mathf.Max(1f, max - min) * plot.Size.Y;
	}

	public Vector2 PointAt(int i)
	{
		Rect2 plot = Plot;
		return new Vector2(plot.Position.X + i / (float)Mathf.Max(1, Points.Count - 1) * plot.Size.X, Y(Points[i]));
	}

	public override void _Draw()
	{
		Font font = UiTheme.BodyFont;
		Rect2 frame = new Rect2(Vector2.Zero, Size);
		DrawRect(frame, new Color(0.02f, 0.05f, 0.07f, 0.85f));
		DrawRect(frame, new Color(0.35f, 0.85f, 0.95f, 0.25f), false, 1f);
		if (!HasCurve)
		{
			return;
		}
		Rect2 plot = Plot;
		(float min, float max) = Range();

		// grid with prices
		for (int i = 0; i <= 3; i++)
		{
			float price = min + (max - min) * i / 3f;
			float y = Y(price);
			DrawLine(new Vector2(plot.Position.X, y), new Vector2(plot.End.X, y), new Color(1f, 1f, 1f, 0.05f), 1f);
			DrawString(font, new Vector2(2f, y + 4f), "₡" + Mathf.RoundToInt(price), HorizontalAlignment.Left, Left - 4f, 9, Holo.TextDim);
		}
		// list price
		float listY = Y(ListPrice);
		DrawDashedLine(new Vector2(plot.Position.X, listY), new Vector2(plot.End.X, listY), new Color(0.95f, 0.85f, 0.35f, 0.45f), 1f, 4f);
		DrawString(font, new Vector2(plot.Position.X + 2f, listY + (listY < plot.Position.Y + 12f ? 10f : -3f)), "Liste", HorizontalAlignment.Left, -1, 8, new Color(0.95f, 0.85f, 0.35f, 0.7f));

		// offers of the traders on the right edge
		float ox = plot.End.X + 13f;
		DrawLine(new Vector2(ox, plot.Position.Y), new Vector2(ox, plot.End.Y), new Color(1f, 1f, 1f, 0.08f), 1f);
		foreach ((int price, Color color, bool open, bool selected) in Offers.OrderBy(o => o.Selected))
		{
			Vector2 p = new Vector2(ox, Y(price));
			if (selected)
			{
				DrawCircle(p, 6f, new Color(color, 0.3f));
				DrawDashedLine(new Vector2(plot.Position.X, p.Y), new Vector2(ox - 6f, p.Y), new Color(color, 0.4f), 1f, 3f);
			}
			DrawCircle(p, open ? 3.5f : 2.5f, open ? color.Lightened(0.2f) : new Color(color, 0.3f));
			DrawArc(p, open ? 3.5f : 2.5f, 0f, Mathf.Tau, 12, new Color(0f, 0f, 0f, 0.6f), 1f);
		}

		// the current reference price, once the curve has arrived
		if (_progress >= 1f)
		{
			Vector2 end = PointAt(Points.Count - 1);
			bool above = end.Y > plot.Position.Y + 16f;
			Vector2 at = new Vector2(end.X - 64f, above ? end.Y - 8f : end.Y + 16f);
			DrawString(UiTheme.HeadingFont, at, "₡" + Points[^1], HorizontalAlignment.Right, 58f, 12, CurveColor.Lightened(0.3f));
		}

		// weeks
		DrawString(font, new Vector2(plot.Position.X, Size.Y - 4f), $"vor {Points.Count - 1} Wo.", HorizontalAlignment.Left, -1, 9, Holo.TextDim);
		DrawString(font, new Vector2(plot.End.X - 40f, Size.Y - 4f), "jetzt", HorizontalAlignment.Right, 40f, 9, Holo.TextDim);
	}
}

/// <summary>The curve layer of <see cref="PriceChart"/>: gradient area, line and week dots, drawn once.</summary>
public partial class ChartCurve : Control
{
	public PriceChart Chart { get; set; }

	public override void _Draw()
	{
		if (Chart == null || !Chart.HasCurve)
		{
			return;
		}
		Rect2 plot = Chart.Plot;
		int n = Chart.Points.Count;
		Vector2[] line = new Vector2[n];
		for (int i = 0; i < n; i++)
		{
			line[i] = Chart.PointAt(i);
		}
		Color curve = Chart.CurveColor;
		Vector2[] area = line.Append(new Vector2(line[^1].X, plot.End.Y)).Append(new Vector2(line[0].X, plot.End.Y)).ToArray();
		Color[] colors = area.Select(p => new Color(curve, Mathf.Lerp(0.28f, 0.02f, Mathf.Clamp((p.Y - plot.Position.Y) / plot.Size.Y, 0f, 1f)))).ToArray();
		if (Geometry2D.TriangulatePolygon(area).Length > 0)
		{
			DrawPolygon(area, colors);
		}
		DrawPolyline(line, new Color(curve, 0.22f), 5f);
		DrawPolyline(line, curve, 2f, true);
		for (int i = 0; i < n - 1; i++)
		{
			DrawRect(new Rect2(line[i] - new Vector2(1.5f, 1.5f), new Vector2(3f, 3f)), new Color(curve, 0.6f));
		}
		DrawCircle(line[^1], 3.2f, curve.Lightened(0.35f));
	}
}

/// <summary>Supply and demand of a good as two bars around "normal" (1.0), with the resulting pull on the price.</summary>
public partial class SupplyDemandGauge : Control
{
	public double Supply { get; set; } = 1.0;

	public double Demand { get; set; } = 1.0;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		TooltipText = "Angebot und Nachfrage am Kreuzweg (Mitte = normal).\nWenig Angebot oder viel Nachfrage machen die Ware teurer – für alle Händler.";
	}

	public override void _Draw()
	{
		Font font = UiTheme.BodyFont;
		DrawGauge(0f, "ANGEBOT", Supply, true, font);
		DrawGauge(Size.Y / 2f + 1f, "NACHFRAGE", Demand, false, font);
	}

	private void DrawGauge(float y, string name, double value, bool supply, Font font)
	{
		const float label = 70f;
		float h = Size.Y / 2f - 3f;
		DrawString(font, new Vector2(0f, y + h - 3f), name, HorizontalAlignment.Left, label, 9, Holo.TextDim);
		Rect2 track = new Rect2(label, y + h / 2f - 3f, Size.X - label - 46f, 6f);
		DrawRect(track, new Color(1f, 1f, 1f, 0.06f));
		float mid = track.Position.X + track.Size.X / 2f;
		// 0.4 … 1.6 mapped onto the track
		float x = track.Position.X + Mathf.Clamp(((float)value - 0.4f) / 1.2f, 0f, 1f) * track.Size.X;
		bool pricey = supply ? value < 0.97 : value > 1.03;
		bool cheap = supply ? value > 1.03 : value < 0.97;
		Color color = pricey ? MarketView.Bad : cheap ? MarketView.Good : Holo.Accent;
		DrawRect(new Rect2(Mathf.Min(mid, x), track.Position.Y, Mathf.Abs(x - mid), track.Size.Y), new Color(color, 0.8f));
		DrawLine(new Vector2(mid, track.Position.Y - 3f), new Vector2(mid, track.End.Y + 3f), new Color(1f, 1f, 1f, 0.35f), 1f);
		DrawCircle(new Vector2(x, track.Position.Y + 3f), 3.5f, color.Lightened(0.3f));
		string word = value < 0.8 ? "knapp" : value < 0.95 ? "gering" : value <= 1.05 ? "normal" : value <= 1.25 ? "hoch" : "sehr hoch";
		if (!supply)
		{
			word = value < 0.8 ? "schwach" : value < 0.95 ? "gering" : value <= 1.05 ? "normal" : value <= 1.25 ? "hoch" : "riesig";
		}
		DrawString(font, new Vector2(track.End.X + 6f, y + h - 3f), word, HorizontalAlignment.Left, 44f, 9, color);
	}
}

/// <summary>One offer as a bar in the trader's colour (longer = dearer); the best one glows.</summary>
public partial class OfferBar : Control
{
	public float Fraction { get; set; }

	public Color Color { get; set; }

	public bool Dim { get; set; }

	public bool Best { get; set; }

	public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

	public override void _Draw()
	{
		DrawRect(new Rect2(0f, 0f, Size.X, Size.Y), new Color(1f, 1f, 1f, 0.04f));
		float w = Mathf.Clamp(Fraction, 0.05f, 1f) * Size.X;
		Color c = Dim ? new Color(Color, 0.2f) : new Color(Color, 0.75f);
		if (Best)
		{
			DrawRect(new Rect2(-1f, -1f, w + 2f, Size.Y + 2f), new Color(MarketView.Good, 0.35f));
		}
		DrawRect(new Rect2(0f, 0f, w, Size.Y), c);
		DrawRect(new Rect2(0f, 0f, w, 2f), new Color(1f, 1f, 1f, Dim ? 0.05f : 0.25f));
		if (Dim)
		{
			for (float x = 2f; x < w; x += 6f)
			{
				DrawLine(new Vector2(x, Size.Y), new Vector2(x + Size.Y, 0f), new Color(0f, 0f, 0f, 0.35f), 1f);
			}
		}
	}
}

/// <summary>
/// The market ticker under the tabs: news and running effects scroll by, with a blinking LIVE lamp.
/// The text runs as labels that are only moved; the lamp blinks through modulate – nothing is redrawn per frame.
/// </summary>
public partial class MarketTicker : Control
{
	private const float Badge = 104f;

	private const float Gap = 120f;

	private const float Speed = 42f;

	private const int FontSize = 13;

	public static readonly Color Amber = new Color(0.95f, 0.78f, 0.35f);

	private string _text = "";

	private float _offset;

	private float _width;

	private Control _lane;

	private readonly List<Label> _labels = new List<Label>();

	public void SetItems(IEnumerable<string> items)
	{
		string text = string.Join("      ✦      ", items.Where(i => !string.IsNullOrWhiteSpace(i)));
		if (text == _text)
		{
			return;
		}
		_text = text;
		_offset = 0f;
		if (_lane != null)
		{
			Rebuild();
		}
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		ClipContents = true;
		_lane = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
		AddChild(_lane);
		AddChild(new MarketTickerBadge { Width = Badge });
		Glow lamp = new Glow { Color = new Color(1f, 0.3f, 0.25f), Radius = 4f, Halo = true, Blink = true, Size = new Vector2(20f, 20f) };
		AddChild(lamp);
		Resized += () =>
		{
			lamp.Position = new Vector2(12f, Size.Y / 2f) - lamp.Size / 2f;
			Rebuild();
		};
		Rebuild();
	}

	/// <summary>Enough copies of the text to fill the lane, spaced one text width apart.</summary>
	private void Rebuild()
	{
		_lane.Position = new Vector2(Badge, 0f);
		_lane.Size = new Vector2(Mathf.Max(0f, Size.X - Badge), Size.Y);
		foreach (Label label in _labels)
		{
			label.QueueFree();
		}
		_labels.Clear();
		SetProcess(_text.Length > 0 && Size.X > Badge);
		if (_text.Length == 0)
		{
			return;
		}
		// measured on a real label, so the spacing matches the font the label actually uses
		Label first = TextLabel();
		_width = first.GetMinimumSize().X + Gap;
		int copies = Mathf.Clamp(Mathf.CeilToInt(_lane.Size.X / Mathf.Max(1f, _width)) + 1, 2, 8);
		for (int i = 0; i < copies; i++)
		{
			Label label = i == 0 ? first : TextLabel();
			label.Size = new Vector2(_width - Gap, Size.Y);
			_lane.AddChild(label);
			_labels.Add(label);
		}
		Place();
	}

	private Label TextLabel()
	{
		Label label = MarketView.L(_text, FontSize, Amber.Lightened(0.15f));
		label.MouseFilter = MouseFilterEnum.Ignore;
		return label;
	}

	public override void _Process(double delta)
	{
		_offset += (float)delta * Speed;
		Place();
	}

	private void Place()
	{
		if (_labels.Count == 0 || _width <= 0f)
		{
			return;
		}
		float x = 8f + _lane.Size.X * 0.25f - Mathf.PosMod(_offset, _width);
		if (x > 8f)
		{
			x -= _width;
		}
		for (int i = 0; i < _labels.Count; i++)
		{
			_labels[i].Position = new Vector2(Mathf.Round(x + i * _width), 0f);
		}
	}

	public override void _Draw()
	{
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.12f, 0.09f, 0.02f, 0.55f));
		DrawLine(new Vector2(0f, 0.5f), new Vector2(Size.X, 0.5f), new Color(Amber, 0.35f), 1f);
		DrawLine(new Vector2(0f, Size.Y - 0.5f), new Vector2(Size.X, Size.Y - 0.5f), new Color(Amber, 0.35f), 1f);
	}
}

/// <summary>The "MARKT LIVE" plate over the start of the lane, with a soft fade into the text.</summary>
public partial class MarketTickerBadge : Control
{
	public float Width { get; set; }

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
		OffsetRight = Width + 14f;
	}

	public override void _Draw()
	{
		Color plate = new Color(0.1f, 0.07f, 0.02f, 1f);
		DrawRect(new Rect2(0f, 0f, Width, Size.Y), plate);
		for (int i = 0; i < 14; i++)
		{
			DrawRect(new Rect2(Width + i, 0f, 1f, Size.Y), new Color(plate, 1f - i / 14f));
		}
		DrawLine(new Vector2(0f, 0.5f), new Vector2(Width, 0.5f), new Color(MarketTicker.Amber, 0.35f), 1f);
		DrawLine(new Vector2(0f, Size.Y - 0.5f), new Vector2(Width, Size.Y - 0.5f), new Color(MarketTicker.Amber, 0.35f), 1f);
		DrawCircle(new Vector2(12f, Size.Y / 2f), 4f, new Color(0.4f, 0.12f, 0.1f));
		DrawString(UiTheme.HeadingFont, new Vector2(22f, Size.Y / 2f + 4.5f), "MARKT LIVE", HorizontalAlignment.Left, -1, 12, MarketTicker.Amber);
	}
}

/// <summary>
/// A soft dot that pulses (or blinks) by changing only its modulate and scale – drawn once,
/// so it costs nothing per frame. Used for selected crests, the chart's end point and the LIVE lamp.
/// </summary>
public partial class Glow : Control
{
	public Color Color { get; set; } = Colors.White;

	/// <summary>0 = half the smaller side.</summary>
	public float Radius { get; set; }

	public bool Halo { get; set; }

	public bool Blink { get; set; }

	public float Speed { get; set; } = 3f;

	/// <summary>Lowest opacity of the pulse.</summary>
	public float Low { get; set; } = 0.35f;

	/// <summary>Extra scale at the peak of the pulse.</summary>
	public float Swell { get; set; }

	private double _clock;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		PivotOffset = Size / 2f;
		Resized += () => PivotOffset = Size / 2f;
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		if (Blink)
		{
			Modulate = new Color(1f, 1f, 1f, Mathf.PosMod((float)_clock, 1.2f) < 0.7f ? 1f : 0f);
			return;
		}
		float pulse = 0.5f + 0.5f * Mathf.Sin((float)_clock * Speed);
		Modulate = new Color(1f, 1f, 1f, Low + (1f - Low) * pulse);
		Scale = Vector2.One * (1f + Swell * pulse);
	}

	public override void _Draw()
	{
		Vector2 c = Size / 2f;
		float r = Radius > 0f ? Radius : Mathf.Min(Size.X, Size.Y) / 2f;
		if (Halo)
		{
			DrawCircle(c, r * 1.75f, new Color(Color, Color.A * 0.18f));
		}
		DrawCircle(c, r, Color);
	}
}
