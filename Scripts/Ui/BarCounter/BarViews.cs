using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>The four places you can look at from behind the bar (keys 1–4). Tresen is where drinks are mixed.</summary>
public enum BarSpot
{
	/// <summary>The counter: bottles, shaker, glass, order slips. The only place where things are moved and mixed.</summary>
	Tresen,

	/// <summary>The ingredient shelf, close up: what each bottle is (read only).</summary>
	Regal,

	/// <summary>The notice board: house rules, recipes, open orders, shift figures, wanted level, rumours.</summary>
	Brett,

	/// <summary>The window onto space (and the radio news): a quiet moment.</summary>
	Fenster,
}

/// <summary>Shared look of the cozy bar: warm wood, paper, brass, with a little teal technology.</summary>
public static class BarLook
{
	public static readonly Color Wood = new Color(0.46f, 0.29f, 0.16f);

	public static readonly Color WoodDark = new Color(0.27f, 0.17f, 0.10f);

	public static readonly Color WoodLight = new Color(0.62f, 0.42f, 0.24f);

	public static readonly Color Brass = new Color(0.86f, 0.66f, 0.32f);

	public static readonly Color Paper = new Color(0.93f, 0.89f, 0.78f);

	public static readonly Color Ink = new Color(0.22f, 0.16f, 0.11f);

	public static readonly Color Teal = new Color(0.35f, 0.85f, 0.85f);

	/// <summary>Planks of wood with seams and a little grain. Deterministic: the same rect always looks the same.</summary>
	public static void DrawPlanks(CanvasItem item, Rect2 rect, Color baseColor, bool horizontalPlanks, int seed, float plankSize = 38f)
	{
		item.DrawRect(rect, baseColor);
		RandomNumberGenerator rng = new RandomNumberGenerator { Seed = (ulong)seed };
		float length = horizontalPlanks ? rect.Size.Y : rect.Size.X;
		for (float p = 0f; p < length; p += plankSize)
		{
			float shade = rng.RandfRange(-0.05f, 0.05f);
			Color tone = new Color(Mathf.Clamp(baseColor.R + shade, 0f, 1f), Mathf.Clamp(baseColor.G + shade * 0.8f, 0f, 1f), Mathf.Clamp(baseColor.B + shade * 0.6f, 0f, 1f));
			Rect2 plank = horizontalPlanks ? new Rect2(rect.Position.X, rect.Position.Y + p, rect.Size.X, Mathf.Min(plankSize, length - p)) : new Rect2(rect.Position.X + p, rect.Position.Y, Mathf.Min(plankSize, length - p), rect.Size.Y);
			item.DrawRect(plank, tone);
			// seam
			if (horizontalPlanks)
			{
				item.DrawLine(plank.Position, plank.Position + new Vector2(plank.Size.X, 0f), new Color(0f, 0f, 0f, 0.35f), 1.5f);
			}
			else
			{
				item.DrawLine(plank.Position, plank.Position + new Vector2(0f, plank.Size.Y), new Color(0f, 0f, 0f, 0.35f), 1.5f);
			}
			// grain
			for (int g = 0; g < 3; g++)
			{
				float offset = rng.RandfRange(0.15f, 0.85f) * (horizontalPlanks ? plank.Size.Y : plank.Size.X);
				float from = rng.RandfRange(0f, 0.4f) * (horizontalPlanks ? plank.Size.X : plank.Size.Y);
				float to = from + rng.RandfRange(0.25f, 0.6f) * (horizontalPlanks ? plank.Size.X : plank.Size.Y);
				Color grain = new Color(0f, 0f, 0f, 0.09f);
				if (horizontalPlanks)
				{
					item.DrawLine(plank.Position + new Vector2(from, offset), plank.Position + new Vector2(to, offset + rng.RandfRange(-1f, 1f)), grain, 1.2f);
				}
				else
				{
					item.DrawLine(plank.Position + new Vector2(offset, from), plank.Position + new Vector2(offset + rng.RandfRange(-1f, 1f), to), grain, 1.2f);
				}
			}
		}
	}

	/// <summary>The designer's star sky (transparent picture): the big one if it exists, else the low-resolution one.</summary>
	public static Texture2D Stars(bool low = false)
	{
		string[] order = low ? new[] { "res://Assets/Art/Sterne low.png", "res://Assets/Art/sterne.png" } : new[] { "res://Assets/Art/sterne.png", "res://Assets/Art/Sterne low.png" };
		foreach (string path in order)
		{
			if (ResourceLoader.Exists(path))
			{
				return GD.Load<Texture2D>(path);
			}
		}
		return null;
	}

	/// <summary>Painted steel of the ship's bulkheads and frames.</summary>
	public static readonly Color Steel = new Color(0.11f, 0.14f, 0.17f);

	/// <summary>Lighter steel for edges and frames.</summary>
	public static readonly Color SteelLight = new Color(0.2f, 0.25f, 0.3f);

	/// <summary>
	/// The inside of a ship's hull as a backdrop: dark steel bulkhead panels with seams and rivets, a girder at the ceiling and
	/// a pipe run with brass couplings. Opaque, so the tavern behind never shows through. This is what tells you: we are on a ship.
	/// </summary>
	public static void DrawHull(CanvasItem item, Rect2 area)
	{
		const int bands = 20;
		for (int i = 0; i < bands; i++)
		{
			float k = i / (float)(bands - 1);
			item.DrawRect(new Rect2(area.Position.X, area.Position.Y + area.Size.Y / bands * i, area.Size.X, area.Size.Y / bands + 1f), new Color(0.085f + 0.035f * k, 0.115f + 0.03f * k, 0.14f + 0.025f * k));
		}
		const float panel = 192f;
		float midY = area.Position.Y + area.Size.Y * 0.5f;
		for (float x = area.Position.X; x <= area.End.X; x += panel)
		{
			item.DrawLine(new Vector2(x, area.Position.Y), new Vector2(x, area.End.Y), new Color(0f, 0f, 0f, 0.55f), 2f);
			item.DrawLine(new Vector2(x + 2f, area.Position.Y), new Vector2(x + 2f, area.End.Y), new Color(1f, 1f, 1f, 0.05f), 1f);
			for (float y = area.Position.Y + 30f; y < area.End.Y - 8f; y += 54f)
			{
				item.DrawCircle(new Vector2(x - 8f, y), 2.4f, new Color(0.3f, 0.36f, 0.42f));
				item.DrawCircle(new Vector2(x + 10f, y), 2.4f, new Color(0.3f, 0.36f, 0.42f));
			}
		}
		item.DrawLine(new Vector2(area.Position.X, midY), new Vector2(area.End.X, midY), new Color(0f, 0f, 0f, 0.4f), 2f);
		// ceiling girder
		item.DrawRect(new Rect2(area.Position.X, area.Position.Y, area.Size.X, 12f), Steel.Darkened(0.2f));
		item.DrawRect(new Rect2(area.Position.X, area.Position.Y + 12f, area.Size.X, 2f), new Color(0f, 0f, 0f, 0.5f));
		for (float x = area.Position.X + 16f; x < area.End.X; x += 48f)
		{
			item.DrawCircle(new Vector2(x, area.Position.Y + 6f), 1.8f, SteelLight);
		}
		// a pipe run below it, with brass couplings
		float pipeY = area.Position.Y + 24f;
		item.DrawRect(new Rect2(area.Position.X, pipeY, area.Size.X, 9f), SteelLight.Darkened(0.2f));
		item.DrawRect(new Rect2(area.Position.X, pipeY + 1f, area.Size.X, 2f), new Color(1f, 1f, 1f, 0.12f));
		for (float x = area.Position.X + 96f; x < area.End.X; x += panel * 1.5f)
		{
			item.DrawRect(new Rect2(x, pipeY - 3f, 12f, 15f), Brass.Darkened(0.2f));
			item.DrawRect(new Rect2(x, pipeY - 3f, 12f, 3f), Brass);
		}
	}

	/// <summary>The ship's back room for the views: hull above, wooden wainscot below (warm, but clearly inside a ship).</summary>
	public static void DrawRoom(CanvasItem item)
	{
		DrawHull(item, new Rect2(0f, 0f, 1152f, 558f));
		DrawPlanks(item, new Rect2(0f, 560f, 1152f, 88f), WoodDark, false, 21, 36f);
		item.DrawRect(new Rect2(0f, 556f, 1152f, 6f), Wood);
		item.DrawRect(new Rect2(0f, 556f, 1152f, 2f), new Color(Brass, 0.8f));
	}

	/// <summary>A sheet of paper for notes: cream, a thin edge, a drop shadow.</summary>
	public static StyleBoxFlat PaperStyle(Color paper)
	{
		StyleBoxFlat style = new StyleBoxFlat { BgColor = paper, BorderColor = new Color(0.55f, 0.42f, 0.28f), AntiAliasing = true, ShadowColor = new Color(0f, 0f, 0f, 0.4f), ShadowSize = 6, ShadowOffset = new Vector2(2f, 4f) };
		style.SetBorderWidthAll(1);
		style.SetCornerRadiusAll(2);
		style.SetContentMarginAll(12);
		return style;
	}
}

/// <summary>
/// Regal: the ingredient shelf close up. Everything about the bottles that you cannot see on the counter: taste values,
/// alcohol, price, stock. Read only; to mix you use the bottles at the counter (the screen says so).
/// </summary>
public partial class ShelfView : Control
{
	private readonly List<(IngredientDef Ingredient, Label Stock)> _cards = new();

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		VBoxContainer column = new VBoxContainer { Position = new Vector2(60f, 78f), Size = new Vector2(1032f, 500f) };
		column.AddThemeConstantOverride("separation", 10);
		AddChild(column);
		Label heading = Holo.Text_("ZUTATEN", 18, BarLook.Brass);
		heading.AutowrapMode = TextServer.AutowrapMode.Off;
		column.AddChild(heading);
		Label hint = Holo.Text_("Hier siehst du, was in den Flaschen steckt. Gemixt wird am Tresen (Taste 1) – dort stehen dieselben Flaschen zum Greifen.", 12, new Color(0.85f, 0.78f, 0.65f));
		column.AddChild(hint);
		GridContainer grid = new GridContainer { Columns = 6 };
		grid.AddThemeConstantOverride("h_separation", 12);
		grid.AddThemeConstantOverride("v_separation", 14);
		column.AddChild(grid);
		foreach (IngredientDef ingredient in BarLibrary.Ingredients)
		{
			grid.AddChild(BuildCard(ingredient));
		}
	}

	private Control BuildCard(IngredientDef ingredient)
	{
		PanelContainer card = new PanelContainer { CustomMinimumSize = new Vector2(160f, 218f) };
		StyleBoxFlat style = new StyleBoxFlat { BgColor = new Color(0.12f, 0.09f, 0.07f, 0.92f), BorderColor = new Color(BarLook.Brass, 0.7f), AntiAliasing = true };
		style.SetBorderWidthAll(1);
		style.SetCornerRadiusAll(6);
		style.SetContentMarginAll(10);
		card.AddThemeStyleboxOverride("panel", style);
		VBoxContainer box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
		box.AddThemeConstantOverride("separation", 4);
		card.AddChild(box);
		BottlePicture picture = new BottlePicture { Liquid = Color.FromHtml(string.IsNullOrEmpty(ingredient.Color) ? "#888888" : ingredient.Color), CustomMinimumSize = new Vector2(0f, 96f) };
		box.AddChild(picture);
		Label name = Holo.Text_(ingredient.Name, 14, new Color(0.97f, 0.92f, 0.82f));
		name.HorizontalAlignment = HorizontalAlignment.Center;
		box.AddChild(name);
		HBoxContainer taste = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		taste.AddThemeConstantOverride("separation", 8);
		box.AddChild(taste);
		taste.AddChild(Chip("W", ingredient.Waerme, Holo.Warm));
		taste.AddChild(Chip("S", ingredient.Suesse, Holo.Sweet));
		taste.AddChild(Chip("St", ingredient.Staerke, Holo.Strong));
		Label description = Holo.Text_(ingredient.Description, 10, new Color(0.78f, 0.72f, 0.62f));
		description.CustomMinimumSize = new Vector2(140f, 0f);
		box.AddChild(description);
		Label stock = Holo.Text_("", 11, Holo.Accent);
		stock.HorizontalAlignment = HorizontalAlignment.Center;
		box.AddChild(stock);
		_cards.Add((ingredient, stock));
		return card;
	}

	private static Label Chip(string axis, int value, Color color)
	{
		Label label = Holo.Text_($"{axis} {(value > 0 ? "+" : "")}{value}", 12, color);
		label.AutowrapMode = TextServer.AutowrapMode.Off;
		return label;
	}

	/// <summary>Updates stock and price lines (call when the view is shown).</summary>
	public void Refresh()
	{
		foreach ((IngredientDef ingredient, Label stock) in _cards)
		{
			string tags = ingredient.Alcohol ? "mit Alkohol" : "alkoholfrei";
			if (!string.IsNullOrEmpty(ingredient.RequiresItem))
			{
				int have = StarCafeGame.Current.Inventory.Count(ingredient.RequiresItem);
				stock.Text = tags + $"\nVorrat: {have}";
				stock.AddThemeColorOverride("font_color", have > 0 ? Holo.Accent : new Color(1f, 0.55f, 0.5f));
			}
			else if (StarCafeGame.Current.IsStocked(ingredient))
			{
				// Portions on the shelf and what the night delivery brings.
				int portions = StarCafeGame.Current.Portions(ingredient.Id);
				int coming = StarCafeGame.Current.PendingBottles(ingredient.Id);
				stock.Text = tags + $"\nVorrat: {portions} Portionen" + (coming > 0 ? $" · +{coming} Fl. bestellt" : "");
				stock.AddThemeColorOverride("font_color", portions <= 0 ? new Color(1f, 0.55f, 0.5f)
					: portions <= StarCafeGame.LowPortions ? Holo.Strong : Holo.Accent);
			}
			else
			{
				stock.Text = tags;
				stock.AddThemeColorOverride("font_color", Holo.Accent);
			}
		}
	}

	public override void _Draw()
	{
		BarLook.DrawRoom(this);
		// the wooden board the cards stand on
		BarLook.DrawPlanks(this, new Rect2(40f, 60f, 1072f, 536f), new Color(0.22f, 0.14f, 0.09f), true, 11);
		DrawRect(new Rect2(40f, 60f, 1072f, 536f), new Color(BarLook.Brass, 0.5f), false, 2f);
	}
}

/// <summary>A bottle drawn big (the shelf cards).</summary>
public partial class BottlePicture : Control
{
	public Color Liquid { get; set; } = Colors.Gray;

	public override void _Draw()
	{
		Vector2 c = new Vector2(Size.X / 2f, Size.Y / 2f);
		DrawRect(new Rect2(c.X - 6f, c.Y - 46f, 12f, 26f), new Color(Liquid.Darkened(0.2f), 0.9f));
		DrawRect(new Rect2(c.X - 8f, c.Y - 50f, 16f, 7f), BarLook.Brass);
		StyleBoxFlat body = new StyleBoxFlat { BgColor = new Color(Liquid.Darkened(0.45f), 0.95f), BorderColor = Liquid.Lightened(0.25f), AntiAliasing = true, ShadowColor = new Color(Liquid, 0.35f), ShadowSize = 6 };
		body.SetBorderWidthAll(2);
		body.SetCornerRadiusAll(10);
		DrawStyleBox(body, new Rect2(c.X - 20f, c.Y - 22f, 40f, 70f));
		DrawRect(new Rect2(c.X - 15f, c.Y - 8f, 30f, 50f), new Color(Liquid, 0.6f));
		DrawLine(new Vector2(c.X - 13f, c.Y - 14f), new Vector2(c.X - 13f, c.Y + 36f), new Color(1f, 1f, 1f, 0.3f), 3f);
	}
}

/// <summary>
/// Brett: the notice board. Everything the Wirt has to keep in mind, pinned as paper notes: house rules, recipes,
/// open orders, this shift's figures, the wanted poster and the rumours. Notes with a pencil mark can be opened.
/// </summary>
public partial class BoardView : Control
{
	private readonly Action _openRules;

	private readonly Action _openBook;

	private readonly List<(Label Body, Func<string> Text)> _dynamic = new();

	private Control _wantedNote;

	private readonly List<NoteCard> _notes = new();

	private double _refresh;

	public BoardView(Action openRules, Action openBook)
	{
		_openRules = openRules;
		_openBook = openBook;
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		// Hausordnung
		AddNote("HAUSORDNUNG", RulesText, new Vector2(100f, 112f), new Vector2(290f, 250f), -1.8f, BarLook.Paper, _openRules, "Anklicken: alle Regeln lesen");
		// Rezepte
		AddNote("REZEPTBUCH", RecipesText, new Vector2(430f, 120f), new Vector2(220f, 130f), 1.5f, new Color(0.96f, 0.9f, 0.7f), _openBook, "Anklicken: Rezepte lesen");
		// Bestellungen
		AddNote("OFFENE BESTELLUNGEN", OrdersText, new Vector2(690f, 108f), new Vector2(330f, 260f), -1.0f, new Color(0.9f, 0.94f, 0.9f), null, null);
		// Schicht
		AddNote("DIESE SCHICHT", ShiftText, new Vector2(430f, 290f), new Vector2(220f, 150f), -2.0f, new Color(0.95f, 0.92f, 0.82f), null, null);
		// Fahndung
		_wantedNote = AddNote("GESUCHT?", WantedText, new Vector2(100f, 400f), new Vector2(250f, 170f), 2.2f, new Color(0.96f, 0.82f, 0.78f), null, null);
		// Gerüchte
		AddNote("GERÜCHTE", RumorsText, new Vector2(690f, 400f), new Vector2(330f, 170f), 1.2f, new Color(0.92f, 0.9f, 0.96f), null, null);
		Refresh();
	}

	public override void _Draw()
	{
		BarLook.DrawRoom(this);
		Rect2 cork = new Rect2(54f, 70f, 1044f, 522f);
		DrawRect(cork.Grow(14f), BarLook.WoodDark);
		DrawRect(cork.Grow(14f), BarLook.Brass.Darkened(0.25f), false, 2f);
		DrawRect(cork, new Color(0.58f, 0.42f, 0.27f));
		RandomNumberGenerator rng = new RandomNumberGenerator { Seed = 77 };
		for (int i = 0; i < 700; i++)
		{
			Vector2 p = cork.Position + new Vector2(rng.RandfRange(0f, cork.Size.X), rng.RandfRange(0f, cork.Size.Y));
			DrawCircle(p, rng.RandfRange(0.8f, 2.2f), rng.Randf() < 0.5f ? new Color(0.4f, 0.28f, 0.17f, 0.5f) : new Color(0.72f, 0.56f, 0.38f, 0.5f));
		}
		DrawRect(cork, new Color(0f, 0f, 0f, 0.25f), false, 3f);
	}

	/// <summary>The cork surface: notes cannot be dragged off it.</summary>
	public static readonly Rect2 Cork = new Rect2(54f, 70f, 1044f, 522f);

	private Control AddNote(string title, Func<string> text, Vector2 position, Vector2 size, float degrees, Color paper, Action onClick, string clickHint)
	{
		NoteCard note = new NoteCard { Position = position, Size = size, CustomMinimumSize = size, RestDegrees = degrees, OnClick = onClick };
		note.AddThemeStyleboxOverride("panel", BarLook.PaperStyle(paper));
		VBoxContainer box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		box.AddThemeConstantOverride("separation", 6);
		note.AddChild(box);
		Label heading = Holo.Text_(title, 14, new Color(0.55f, 0.18f, 0.12f));
		heading.AutowrapMode = TextServer.AutowrapMode.Off;
		heading.MouseFilter = MouseFilterEnum.Ignore;
		box.AddChild(heading);
		Label body = Holo.Text_("", 12, BarLook.Ink);
		body.SizeFlagsVertical = SizeFlags.ExpandFill;
		body.MouseFilter = MouseFilterEnum.Ignore;
		box.AddChild(body);
		if (clickHint != null)
		{
			Label click = Holo.Text_("✎ " + clickHint, 10, new Color(0.3f, 0.4f, 0.5f));
			click.AutowrapMode = TextServer.AutowrapMode.Off;
			click.MouseFilter = MouseFilterEnum.Ignore;
			box.AddChild(click);
		}
		AddChild(note);
		_notes.Add(note);
		_dynamic.Add((body, text));
		return note;
	}

	/// <summary>The notes fall onto the board one after the other and swing a little (when the board is shown).</summary>
	public void Replay()
	{
		for (int i = 0; i < _notes.Count; i++)
		{
			if (_notes[i].Visible)
			{
				_notes[i].DropIn(0.05f + i * 0.09f);
			}
		}
	}

	/// <summary>Re-reads the game state into the notes (when the board is shown and once a second while it is open).</summary>
	public void Refresh()
	{
		foreach ((Label body, Func<string> text) in _dynamic)
		{
			body.Text = text();
		}
		if (_wantedNote != null)
		{
			_wantedNote.Visible = StarCafeGame.Current.Wanted > 0;
		}
	}

	public override void _Process(double delta)
	{
		if (!Visible)
		{
			return;
		}
		_refresh -= delta;
		if (_refresh <= 0)
		{
			_refresh = 1.0;
			Refresh();
		}
	}

	private static string RulesText()
	{
		int week = StarCafeGame.Current.Clock.Week;
		IReadOnlyList<HouseRule> rules = StarCafeGame.Current.ActiveHouseRules;
		string text = rules.Count == 0 ? "Diese Woche noch keine Regeln. Mixe, was bestellt wird." : string.Join("\n", rules.Select(r => "• " + r.Title));
		if (HouseRules.Next(week) is HouseRule next)
		{
			text += $"\n\nAb Woche {next.FromWeek}: {next.Title}";
		}
		return text;
	}

	private static string RecipesText()
	{
		int known = StarCafeGame.Current.KnownRecipes.Count;
		return $"{known} von {BarLibrary.Recipes.Count} Rezepten entdeckt.\nNeue Mischungen trägt der Wirt selbst ein.";
	}

	private static string OrdersText()
	{
		IReadOnlyList<GuestOrder> orders = StarCafeGame.Current.Guests.OpenOrders;
		if (orders.Count == 0)
		{
			return "Keine offenen Bestellungen.\nBestellungen nimmst du bei den Gästen im Schankraum auf.";
		}
		return string.Join("\n\n", orders.Take(4).Select(o => $"• {o.GuestName}{(o.OnDuty ? "  [IM DIENST]" : "")}\n  „{o.Template.Text}“{(BarService.HasDrinkFor(o) ? "  ✓ fertig" : "")}"));
	}

	private static string ShiftText()
	{
		BarShiftStats bar = StarCafeGame.Current.BarStats;
		return $"Serviert: {bar.Served} (perfekt: {bar.Perfect})\nTrinkgeld: ₡{bar.Tips}\nVerwarnungen: {bar.RuleBreaks} von {BarShiftStats.WarningsBeforeFine}\nAbgewiesen: {bar.RefusedRight + bar.RefusedWrong}\nGäste verärgert: {bar.Left}";
	}

	private static string WantedText()
	{
		int level = StarCafeGame.Current.Wanted;
		int filled = Mathf.Clamp(Mathf.CeilToInt(level / 10f), 0, 10);
		return $"Fahndung der Sternenwacht:\n{new string('▮', filled)}{new string('▯', 10 - filled)}  {level}\n{StarCafeGame.WantedStage(level)}";
	}

	private static string RumorsText()
	{
		IReadOnlyList<Rumor> rumors = StarCafeGame.Current.Rumors;
		if (rumors.Count == 0)
		{
			return "Noch nichts Neues. Wer etwas anstellt, über den wird geredet.";
		}
		return string.Join("\n\n", rumors.Reverse().Take(3).Select(r => $"• {r.Text}"));
	}
}

/// <summary>
/// A paper note pinned to the board with a single pin at the top. It hangs like a pendulum: it swings when you drag it
/// or when something moves, settles back to its tilt, lifts a little when the mouse is over it, and can be dragged anywhere
/// on the cork (a short click without moving opens it, if it can be opened). Pure feel; no game rules in here.
/// </summary>
public partial class NoteCard : PanelContainer
{
	private const float PinY = 7f;

	private float _angle;

	private float _velocity;

	private bool _dragging;

	private bool _hover;

	private bool _pressed;

	private Vector2 _grab;

	private Vector2 _pressPosition;

	private Vector2 _lastPin;

	private Vector2 _lastPinVelocity;

	private float _scale = 1f;

	private float _phase;

	private Tween _drop;

	/// <summary>The tilt it hangs at when at rest, in degrees.</summary>
	public float RestDegrees { get; set; }

	/// <summary>Called when the note is clicked (pressed and released without dragging).</summary>
	public Action OnClick { get; set; }

	public override void _Ready()
	{
		_angle = RestDegrees;
		_phase = GD.Randf() * Mathf.Tau;
		MouseFilter = MouseFilterEnum.Stop;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		MouseEntered += () =>
		{
			_hover = true;
			_velocity += (GD.Randf() < 0.5f ? -1f : 1f) * 28f; // a small nudge when you touch it
		};
		MouseExited += () => _hover = false;
		Draw += () => DrawCircle(new Vector2(Size.X / 2f, PinY), 6f, new Color(0.8f, 0.18f, 0.14f)); // the pin
		Draw += () => DrawCircle(new Vector2(Size.X / 2f - 1.5f, PinY - 1.5f), 2f, new Color(1f, 0.8f, 0.75f));
		_lastPin = PinPosition;
	}

	private Vector2 PinPosition => Position + new Vector2(Size.X / 2f, PinY);

	/// <summary>Falls onto the board from above, bounces once and swings.</summary>
	public void DropIn(float delay)
	{
		_drop?.Kill();
		Vector2 home = Position;
		Position = home + new Vector2(0f, -110f);
		Modulate = new Color(1f, 1f, 1f, 0f);
		_velocity = 0f;
		_drop = CreateTween();
		_drop.TweenInterval(delay);
		_drop.TweenProperty(this, "modulate:a", 1f, 0.05);
		_drop.Parallel().TweenProperty(this, "position", home, 0.45).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
		_drop.TweenCallback(Callable.From(() =>
		{
			_velocity += (GD.Randf() < 0.5f ? -1f : 1f) * (90f + GD.Randf() * 80f);
			BarSfx.Play(this, BarSfx.Kind.Page, 0.35f, 0.9f + GD.Randf() * 0.3f);
		}));
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
		{
			if (button.Pressed)
			{
				_drop?.Kill();
				Modulate = Colors.White;
				_pressed = true;
				_pressPosition = button.GlobalPosition;
				_grab = Position - InParent(button.GlobalPosition);
				MoveToFront();
				BarSfx.Play(this, BarSfx.Kind.Page, 0.4f, 1.1f);
			}
			else if (_pressed)
			{
				_pressed = false;
				bool moved = _dragging;
				_dragging = false;
				if (moved)
				{
					BarSfx.Play(this, BarSfx.Kind.Drop, 0.35f, 1.4f); // laid back on the cork
				}
				else
				{
					OnClick?.Invoke();
				}
			}
		}
		else if (@event is InputEventMouseMotion motion && _pressed)
		{
			if (!_dragging && motion.GlobalPosition.DistanceTo(_pressPosition) > 6f)
			{
				_dragging = true;
			}
			if (_dragging)
			{
				Vector2 target = InParent(motion.GlobalPosition) + _grab;
				Rect2 cork = BoardView.Cork;
				target.X = Mathf.Clamp(target.X, cork.Position.X, cork.End.X - Size.X);
				target.Y = Mathf.Clamp(target.Y, cork.Position.Y - 4f, cork.End.Y - Size.Y);
				Position = target;
			}
		}
	}

	/// <summary>A point in screen coordinates as a position inside the board (the note's parent).</summary>
	private Vector2 InParent(Vector2 screen) => GetParent<Control>().GetGlobalTransformWithCanvas().AffineInverse() * screen;

	public override void _Process(double delta)
	{
		float dt = Mathf.Min((float)delta, 0.05f);
		if (dt <= 0f)
		{
			return;
		}
		PivotOffset = new Vector2(Size.X / 2f, PinY);
		// how fast the pin moves (the note lags behind it, like paper on a pin)
		Vector2 pin = PinPosition;
		Vector2 pinVelocity = (pin - _lastPin) / dt;
		Vector2 pinAcceleration = (pinVelocity - _lastPinVelocity) / dt;
		_lastPin = pin;
		_lastPinVelocity = _lastPinVelocity.Lerp(pinVelocity, 0.5f);
		float torque = Mathf.Clamp(-pinAcceleration.X * 0.004f, -700f, 700f);
		// the pull back to the resting tilt, friction in the pin, and a very gentle draught in the room
		torque += -70f * (_angle - RestDegrees) - 5f * _velocity;
		torque += Mathf.Sin(Time.GetTicksMsec() / 1000f * 0.8f + _phase) * 1.2f;
		_velocity += torque * dt;
		_angle = Mathf.Clamp(_angle + _velocity * dt, RestDegrees - 40f, RestDegrees + 40f);
		RotationDegrees = _angle;
		float target = _dragging ? 1.07f : (_hover ? 1.035f : 1f);
		_scale += (target - _scale) * Mathf.Min(1f, dt * 12f);
		Scale = new Vector2(_scale, _scale);
	}
}

/// <summary>
/// Fenster: the big viewport of the ship. A thick bolted steel frame with a brass ring in the steel bulkhead, no wooden
/// house window; behind the glass the night with the designer's stars (never our own ship: that is the one we stand in).
/// A mug stands on the steel sill and the news of the galactic radio is at the bottom.
/// </summary>
public partial class WindowView : Control
{
	private Texture2D _stars;

	private Label _news;

	private double _refresh;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.FullRect);
		_stars = BarLook.Stars();
		PanelContainer card = new PanelContainer { Position = new Vector2(120f, 428f), Size = new Vector2(912f, 96f) };
		StyleBoxFlat style = new StyleBoxFlat { BgColor = new Color(0.1f, 0.07f, 0.05f, 0.9f), BorderColor = new Color(BarLook.Brass, 0.8f), AntiAliasing = true };
		style.SetBorderWidthAll(1);
		style.SetCornerRadiusAll(6);
		style.SetContentMarginAll(12);
		card.AddThemeStyleboxOverride("panel", style);
		AddChild(card);
		_news = Holo.Text_("", 13, new Color(0.97f, 0.92f, 0.82f));
		card.AddChild(_news);
		Refresh();
	}

	public void Refresh()
	{
		GameClock clock = StarCafeGame.Current.Clock;
		string sky = clock.ConjunctionShift ? "Die drei Welten stehen eng beieinander: Konjunktion." : (clock.DaysUntilConjunction == 0 ? "Heute ist Konjunktion." : $"Konjunktion in {clock.DaysUntilConjunction} Tagen.");
		IReadOnlyList<RadioNews> radio = StarCafeGame.Current.LastShiftRadio;
		string news = radio.Count == 0 ? "Galaktisches Radio: ruhige Nacht auf dem Knoten." : "Galaktisches Radio: " + string.Join("  ·  ", radio.Take(2).Select(n => n.Text));
		_news.Text = $"Woche {clock.Week}, Tag {clock.Day}  ·  {sky}\n{news}";
	}

	public override void _Process(double delta)
	{
		if (!Visible)
		{
			return;
		}
		_refresh -= delta;
		if (_refresh <= 0)
		{
			_refresh = 2.0;
			Refresh();
		}
		QueueRedraw();
	}

	public override void _Draw()
	{
		float time = Time.GetTicksMsec() / 1000f;
		BarLook.DrawHull(this, new Rect2(0f, 0f, 1152f, 648f));
		Rect2 outer = new Rect2(36f, 40f, 1080f, 548f);
		Rect2 glass = new Rect2(76f, 78f, 1000f, 472f);
		// the thick steel frame
		StyleBoxFlat frame = new StyleBoxFlat { BgColor = BarLook.SteelLight, BorderColor = BarLook.Steel.Darkened(0.4f), ShadowColor = new Color(0f, 0f, 0f, 0.5f), ShadowSize = 10, AntiAliasing = true };
		frame.SetBorderWidthAll(4);
		frame.SetCornerRadiusAll(62);
		DrawStyleBox(frame, outer);
		// deep night sky: dark blue at the top, a violet-warm glow at the horizon
		for (int i = 0; i < 24; i++)
		{
			float k = i / 23f;
			DrawRect(new Rect2(glass.Position.X, glass.Position.Y + glass.Size.Y * i / 24f, glass.Size.X, glass.Size.Y / 24f + 1f), new Color(0.025f + 0.12f * k * k, 0.035f + 0.06f * k * k, 0.09f + 0.16f * k, 1f));
		}
		// the designer's stars (transparent picture) in two layers that drift at different speeds, so the sky has depth
		if (_stars != null)
		{
			Vector2 tex = _stars.GetSize();
			for (int layer = 0; layer < 2; layer++)
			{
				float scale = Mathf.Max(glass.Size.X / tex.X, glass.Size.Y / tex.Y) * (1.12f + layer * 0.35f);
				Vector2 size = tex * scale;
				float speed = layer == 0 ? 3f : 7f;
				Vector2 drift = new Vector2(Mathf.PosMod(time * speed, size.X - glass.Size.X), Mathf.Sin(time * 0.07f + layer) * 10f);
				Rect2 source = new Rect2(drift.X / scale, Mathf.Clamp((size.Y - glass.Size.Y) / 2f + drift.Y, 0f, size.Y - glass.Size.Y) / scale, glass.Size.X / scale, glass.Size.Y / scale);
				DrawTextureRectRegion(_stars, glass, source, new Color(1f, 1f, 1f, layer == 0 ? 0.95f : 0.55f));
			}
		}
		// a few slow sparkles on top of the sky
		for (int i = 0; i < 24; i++)
		{
			float x = ((i * 137.5f + time * (4f + i % 5)) % glass.Size.X);
			float y = (i * 71.3f) % glass.Size.Y;
			float twinkle = 0.3f + 0.7f * Mathf.Abs(Mathf.Sin(time * 1.1f + i));
			DrawCircle(glass.Position + new Vector2(x, y), 1.3f + (i % 3) * 0.4f, new Color(1f, 1f, 1f, 0.5f * twinkle));
		}
		// a soft reflection streak on the thick glass
		DrawColoredPolygon(new Vector2[] { glass.Position + new Vector2(120f, 0f), glass.Position + new Vector2(210f, 0f), glass.Position + new Vector2(90f, glass.Size.Y), glass.Position + new Vector2(0f, glass.Size.Y) }, new Color(1f, 1f, 1f, 0.05f));
		// rounded corners of the glass: the frame's colour is drawn over the corners of the rectangle
		const float radius = 40f;
		foreach ((float sx, float sy, Vector2 corner) in new[] { (1f, 1f, glass.Position), (-1f, 1f, new Vector2(glass.End.X, glass.Position.Y)), (1f, -1f, new Vector2(glass.Position.X, glass.End.Y)), (-1f, -1f, glass.End) })
		{
			Vector2 center = corner + new Vector2(sx * radius, sy * radius);
			List<Vector2> points = new() { corner, corner + new Vector2(sx * radius, 0f) };
			for (int i = 1; i <= 10; i++)
			{
				float phi = i / 10f * Mathf.Pi / 2f;
				points.Add(center + new Vector2(-sx * radius * Mathf.Sin(phi), -sy * radius * Mathf.Cos(phi)));
			}
			DrawColoredPolygon(points.ToArray(), BarLook.SteelLight);
		}
		// brass ring around the glass and a dark inner edge
		StyleBoxFlat ring = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = BarLook.Brass, AntiAliasing = true };
		ring.SetBorderWidthAll(4);
		ring.SetCornerRadiusAll((int)radius);
		DrawStyleBox(ring, glass.Grow(3f));
		// bolts all around the frame
		for (float x = outer.Position.X + 62f; x < outer.End.X - 50f; x += 72f)
		{
			Bolt(new Vector2(x, outer.Position.Y + 19f));
			Bolt(new Vector2(x, outer.End.Y - 19f));
		}
		for (float y = outer.Position.Y + 62f; y < outer.End.Y - 50f; y += 72f)
		{
			Bolt(new Vector2(outer.Position.X + 19f, y));
			Bolt(new Vector2(outer.End.X - 19f, y));
		}
		// brass nameplate on the upper frame
		DrawRect(new Rect2(452f, 48f, 248f, 22f), BarLook.Brass.Darkened(0.1f));
		DrawRect(new Rect2(452f, 48f, 248f, 2f), new Color(1f, 0.95f, 0.75f, 0.6f));
		DrawString(ThemeDB.FallbackFont, new Vector2(452f, 64f), "SICHTFENSTER 2 · DECK 3", HorizontalAlignment.Center, 248f, 11, new Color(0.18f, 0.12f, 0.05f));
		// steel sill with a steaming mug
		DrawRect(new Rect2(28f, 588f, 1096f, 38f), BarLook.SteelLight);
		DrawRect(new Rect2(28f, 588f, 1096f, 3f), new Color(1f, 1f, 1f, 0.22f));
		DrawRect(new Rect2(28f, 623f, 1096f, 3f), new Color(0f, 0f, 0f, 0.5f));
		DrawRect(new Rect2(28f, 588f, 1096f, 2f), new Color(BarLook.Brass, 0.8f));
		DrawRect(new Rect2(1030f, 552f, 30f, 36f), new Color(0.85f, 0.8f, 0.7f));
		DrawArc(new Vector2(1062f, 570f), 9f, -1.2f, 1.2f, 12, new Color(0.85f, 0.8f, 0.7f), 3f);
		for (int i = 0; i < 3; i++)
		{
			float phase = (time * 0.5f + i / 3f) % 1f;
			DrawCircle(new Vector2(1045f + Mathf.Sin(time * 2f + i * 2f) * 4f + i * 6f, 544f - phase * 40f), 3f + phase * 4f, new Color(1f, 1f, 1f, 0.28f * (1f - phase)));
		}
	}

	private void Bolt(Vector2 position)
	{
		DrawCircle(position + new Vector2(1f, 1.5f), 7f, new Color(0f, 0f, 0f, 0.4f));
		DrawCircle(position, 7f, BarLook.Steel.Lightened(0.15f));
		DrawCircle(position, 5f, BarLook.SteelLight.Lightened(0.12f));
		DrawLine(position + new Vector2(-3.5f, 0f), position + new Vector2(3.5f, 0f), BarLook.Steel.Darkened(0.3f), 1.5f);
	}
}
