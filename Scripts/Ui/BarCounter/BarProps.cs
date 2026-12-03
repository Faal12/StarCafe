using Godot;

/// <summary>
/// Something on the bar counter that can be picked up with the mouse and has physics (falls, tips over, bounces).
/// All props draw themselves (<see cref="_Draw"/>) in a space-bar look: glass tubes, chrome, datapads, holo plates.
/// Later they can be replaced by sprites: keep <see cref="Size"/> (the collision box).
/// </summary>
public abstract partial class BarProp : RigidBody2D
{
	/// <summary>Size of the collision box (centered).</summary>
	public Vector2 Size { get; protected set; } = new Vector2(40f, 40f);

	/// <summary>Collision layers: 1 = shelves/counter/walls, 2 = props on the counter, 4 = the prop in your hand.</summary>
	public const uint FurnitureLayer = 1, PropLayer = 2, HeldLayer = 4;

	private bool _held;

	/// <summary>
	/// Being dragged right now (set by the view). The prop in your hand passes through everything
	/// (like papers on a desk); once you let go it collides again and falls.
	/// </summary>
	public bool Held
	{
		get => _held;
		set
		{
			_held = value;
			CollisionLayer = value ? HeldLayer : PropLayer;
			CollisionMask = value ? 0u : FurnitureLayer | PropLayer;
		}
	}

	/// <summary>Rotation the prop tries to reach while held (0 = upright, ± = tilted for pouring).</summary>
	public float TiltTarget { get; set; }

	protected BarCounterView View { get; private set; }

	public void Setup(BarCounterView view)
	{
		View = view;
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Held = false;
		CollisionShape2D shape = new CollisionShape2D { Shape = new RectangleShape2D { Size = Size } };
		AddChild(shape);
		PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.8f, Bounce = 0.12f };
		ContinuousCd = CcdMode.CastRay;
		CanSleep = true;
	}

	public override void _Process(double delta)
	{
		QueueRedraw();
	}

	/// <summary>Clicked without dragging (book opens, order slip gets selected …).</summary>
	public virtual void OnClick()
	{
	}

	/// <summary>Point where liquid comes out when tilted (top of the prop, in global coordinates).</summary>
	public Vector2 Spout => GlobalPosition + new Vector2(0f, -Size.Y / 2f).Rotated(Rotation);

	/// <summary>Top center when upright (the opening).</summary>
	public Vector2 Mouth => GlobalPosition + new Vector2(0f, -Size.Y / 2f).Rotated(Rotation);

	/// <summary>True while the mouse is over this prop and nothing is held: it can be picked up.</summary>
	protected bool Hovered => View != null && View.Hovered == this && !Held;

	/// <summary>Rounded panel with a border and a soft glow (the glass look of the bar).</summary>
	protected void Panel(Rect2 rect, Color fill, Color border, int radius = 5, int glow = 0, float borderWidth = 2f)
	{
		StyleBoxFlat style = new StyleBoxFlat { BgColor = fill, BorderColor = border, AntiAliasing = true };
		style.SetBorderWidthAll(Mathf.RoundToInt(borderWidth));
		style.SetCornerRadiusAll(radius);
		if (glow > 0)
		{
			style.ShadowColor = new Color(border, 0.4f);
			style.ShadowSize = glow;
		}
		DrawStyleBox(style, rect);
	}

	/// <summary>White ring around a prop that can be picked up.</summary>
	protected void HoverRing(Rect2 rect)
	{
		if (Hovered)
		{
			DrawRect(rect.Grow(4f), new Color(1f, 1f, 1f, 0.75f), false, 2f);
		}
	}

	protected void Text(string text, Vector2 pos, int size, Color color, float width = -1f, HorizontalAlignment align = HorizontalAlignment.Center, int maxLines = 1)
	{
		Font font = UiTheme.BodyFont;
		if (maxLines <= 1)
		{
			DrawString(font, pos, text, align, width, size, color);
		}
		else
		{
			DrawMultilineString(font, pos, text, align, width, size, maxLines, color);
		}
	}
}

/// <summary>A bottle with one ingredient. Hold it over the shaker – it tilts and pours.</summary>
public partial class BottleProp : BarProp
{
	public IngredientDef Ingredient { get; private set; }

	public Color Liquid { get; private set; }

	public static BottleProp Create(IngredientDef ingredient)
	{
		BottleProp bottle = new BottleProp { Ingredient = ingredient };
		bottle.Size = new Vector2(34f, 86f);
		bottle.Liquid = Color.FromHtml(string.IsNullOrEmpty(ingredient.Color) ? "#888888" : ingredient.Color);
		bottle.Mass = 1f;
		return bottle;
	}

	public bool IsEmpty => View != null && BarService.Available(Ingredient, View.Mixer) <= 0;

	/// <summary>Bought from the supplier: the liquid shows how full the open bottle is.</summary>
	private bool Stocked => StarCafeGame.Current.IsStocked(Ingredient);

	public override void _Draw()
	{
		Color glass = IsEmpty ? new Color(0.4f, 0.4f, 0.45f) : Liquid;
		int left = View != null ? BarService.Available(Ingredient, View.Mixer) : 0;
		// The open bottle: 8 portions each, the last one may be a started one.
		float fill = 1f;
		if (Stocked && View != null)
		{
			int per = StarCafeGame.PortionsPerBottle;
			fill = left <= 0 ? 0f : ((left - 1) % per + 1) / (float)per;
		}
		// neck and cap
		DrawRect(new Rect2(-6f, -43f, 12f, 24f), new Color(glass.Darkened(0.2f), 0.9f));
		DrawRect(new Rect2(-8f, -47f, 16f, 7f), new Color(0.55f, 0.6f, 0.68f));
		DrawCircle(new Vector2(0f, -43.5f), 1.6f, IsEmpty ? new Color(0.4f, 0.4f, 0.45f) : new Color(0.4f, 1f, 0.9f));
		// body: tinted glass with a glowing liquid core (as high as the bottle is full)
		Panel(new Rect2(-17f, -21f, 34f, 64f), new Color(glass.Darkened(0.45f), 0.92f), glass.Lightened(0.25f), 8, IsEmpty ? 0 : 5);
		DrawRect(new Rect2(-12f, -8f, 24f, 46f), new Color(glass, 0.12f));
		if (fill > 0f)
		{
			float h = 46f * fill;
			DrawRect(new Rect2(-12f, 38f - h, 24f, h), new Color(glass, 0.55f));
			DrawLine(new Vector2(-12f, 38f - h), new Vector2(12f, 38f - h), new Color(glass.Lightened(0.5f), 0.7f), 1f);
		}
		DrawLine(new Vector2(-11f, -14f), new Vector2(-11f, 34f), new Color(1f, 1f, 1f, 0.3f), 3f);
		// hologram label plate
		Panel(new Rect2(-15f, -2f, 30f, 22f), new Color(0.03f, 0.07f, 0.1f, 0.92f), new Color(0.4f, 0.9f, 1f, 0.8f), 3, 0, 1f);
		Text(Short(Ingredient.Name), new Vector2(-15f, 13f), 9, new Color(0.85f, 0.97f, 1f), 30f);
		if (View != null && (Stocked || !string.IsNullOrEmpty(Ingredient.RequiresItem)))
		{
			// Portions (or items) left; amber when it runs low – time for the supplier.
			Color color = left <= 0 ? new Color(1f, 0.5f, 0.45f) : (Stocked && left <= StarCafeGame.LowPortions ? Holo.Strong : Holo.Accent);
			Text(left > 0 ? "×" + left : "leer", new Vector2(-17f, 56f), 10, color, 34f);
		}
		HoverRing(new Rect2(-17f, -47f, 34f, 90f));
	}

	private static string Short(string name)
	{
		string first = (name ?? "").Split(' ', '-')[0];
		return first.Length > 7 ? first.Substring(0, 6) + "." : first;
	}
}

/// <summary>The shaker: ingredients go in here. Shake it while holding, pour it over the glass to serve.</summary>
public partial class ShakerProp : BarProp
{
	public static ShakerProp Create()
	{
		ShakerProp shaker = new ShakerProp { Size = new Vector2(52f, 104f), Mass = 2.5f };
		return shaker;
	}

	public override void _Draw()
	{
		DrinkMixer mixer = View?.Mixer;
		bool breaksRule = View != null && View.MixBreaksRule;
		float pulse = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 120f);
		bool prepared = !string.IsNullOrEmpty(mixer?.Method);
		Color edge = breaksRule ? new Color(1f, 0.35f + 0.2f * pulse, 0.3f) : (prepared ? BarLook.Teal : new Color(0.95f, 0.8f, 0.5f));
		// brushed brass body with bands
		Panel(new Rect2(-26f, -52f, 52f, 104f), new Color(0.7f, 0.52f, 0.28f, 0.98f), edge, 9, breaksRule || prepared ? 7 : 0, 3f);
		DrawRect(new Rect2(-22f, -48f, 8f, 96f), new Color(1f, 1f, 1f, 0.16f));
		DrawRect(new Rect2(14f, -48f, 6f, 96f), new Color(0f, 0f, 0f, 0.14f));
		// the window with the liquid layers
		DrawRect(new Rect2(-14f, -40f, 28f, 82f), new Color(0.04f, 0.07f, 0.11f, 0.95f));
		if (mixer != null)
		{
			float layer = 78f / DrinkMixer.MaxIngredients;
			for (int i = 0; i < mixer.Ingredients.Count; i++)
			{
				IngredientDef ingredient = BarLibrary.Ingredient(mixer.Ingredients[i]);
				Color c = ingredient != null ? Color.FromHtml(ingredient.Color) : Colors.Gray;
				Rect2 band = new Rect2(-12f, 40f - layer * (i + 1), 24f, layer);
				DrawRect(band, new Color(c, 0.9f));
				DrawRect(new Rect2(band.Position, new Vector2(band.Size.X, 2f)), new Color(1f, 1f, 1f, 0.3f));
			}
		}
		DrawRect(new Rect2(-14f, -40f, 28f, 82f), new Color(0.4f, 0.9f, 1f, 0.5f), false, 1f);
		// cap
		DrawRect(new Rect2(-28f, -60f, 56f, 10f), new Color(0.45f, 0.32f, 0.17f));
		DrawRect(new Rect2(-28f, -60f, 56f, 10f), edge, false, 1f);
		if (View != null && prepared)
		{
			Text(BarLibrary.Method(mixer.Method)?.Name ?? "", new Vector2(-40f, -66f), 11, BarLook.Teal, 80f);
		}
		if (Held && Mathf.Abs(LinearVelocity.Y) > 380f)
		{
			// motion lines while shaking
			for (int i = -1; i <= 1; i += 2)
			{
				DrawLine(new Vector2(i * 36f, -30f), new Vector2(i * 36f, 30f), new Color(1f, 1f, 1f, 0.25f), 2f);
			}
		}
		HoverRing(new Rect2(-28f, -60f, 56f, 112f));
	}
}

/// <summary>Cryo canister with ice – hold it over the shaker: "auf Eis".</summary>
public partial class IceBucketProp : BarProp
{
	public static IceBucketProp Create() => new IceBucketProp { Size = new Vector2(66f, 54f), Mass = 1.5f };

	public override void _Draw()
	{
		Panel(new Rect2(-33f, -27f, 66f, 54f), new Color(0.15f, 0.3f, 0.45f, 0.95f), new Color(0.6f, 0.88f, 1f), 7, 6);
		DrawRect(new Rect2(-28f, -22f, 56f, 6f), new Color(0.75f, 0.95f, 1f, 0.35f));
		// ice crystals on top
		for (int i = 0; i < 5; i++)
		{
			float x = -26f + i * 13f;
			float h = 10f + (i % 2) * 6f;
			DrawColoredPolygon(new Vector2[] { new Vector2(x, -27f), new Vector2(x + 5.5f, -27f - h), new Vector2(x + 11f, -27f) }, new Color(0.88f, 0.97f, 1f, 0.92f));
		}
		// cold vapour
		float t = Time.GetTicksMsec() / 700f;
		for (int i = 0; i < 3; i++)
		{
			float phase = (t + i * 0.37f) % 1f;
			DrawCircle(new Vector2(-16f + i * 16f + Mathf.Sin(t * 3f + i) * 3f, -34f - phase * 18f), 3f + phase * 4f, new Color(0.8f, 0.95f, 1f, 0.35f * (1f - phase)));
		}
		Text("EIS", new Vector2(-33f, 9f), 12, Colors.White, 66f);
		HoverRing(new Rect2(-33f, -46f, 66f, 73f));
	}
}

/// <summary>Stirring rod – move it back and forth inside the shaker: "rühren".</summary>
public partial class SpoonProp : BarProp
{
	public static SpoonProp Create() => new SpoonProp { Size = new Vector2(12f, 92f), Mass = 0.4f };

	public override void _Draw()
	{
		DrawRect(new Rect2(-2f, -46f, 4f, 80f), BarLook.Brass);
		DrawRect(new Rect2(-1f, -46f, 1.5f, 80f), new Color(1f, 0.97f, 0.8f, 0.6f));
		DrawCircle(new Vector2(0f, 40f), 8f, new Color(BarLook.Teal, 0.2f));
		DrawCircle(new Vector2(0f, 40f), 5.5f, BarLook.Brass);
		Text("Löffel", new Vector2(-30f, -50f), 9, new Color(0.85f, 0.9f, 0.95f, 0.8f), 60f);
		HoverRing(new Rect2(-8f, -48f, 16f, 98f));
	}
}

/// <summary>Order slip (a paper note, written in ink) – click to choose whom the next drink is for.</summary>
public partial class OrderSlipProp : BarProp
{
	private ulong _readySince;

	public GuestOrder Order { get; private set; }

	public static OrderSlipProp Create(GuestOrder order)
	{
		return new OrderSlipProp { Order = order, Size = new Vector2(150f, 86f), Mass = 0.3f, LinearDamp = 2.5f, AngularDamp = 4f };
	}

	public bool Selected => View != null && View.SelectedOrder == Order;

	public override void OnClick()
	{
		View?.SelectOrder(Order);
	}

	public override void _Draw()
	{
		Rect2 card = new Rect2(-75f, -43f, 150f, 86f);
		Color paper = Order == null ? new Color(0.8f, 0.78f, 0.7f) : BarLook.Paper;
		StyleBoxFlat style = new StyleBoxFlat { BgColor = paper, BorderColor = Selected ? new Color(0.8f, 0.25f, 0.15f) : new Color(0.55f, 0.42f, 0.28f), AntiAliasing = true, ShadowColor = new Color(0f, 0f, 0f, 0.35f), ShadowSize = 4, ShadowOffset = new Vector2(1f, 3f) };
		style.SetBorderWidthAll(Selected ? 3 : 1);
		style.SetCornerRadiusAll(2);
		DrawStyleBox(style, card);
		// a ruled header line, like a notepad
		DrawRect(new Rect2(-73f, -41f, 146f, 17f), new Color(0.86f, 0.78f, 0.6f));
		DrawLine(new Vector2(-73f, -24f), new Vector2(73f, -24f), new Color(0.55f, 0.42f, 0.28f, 0.6f), 1f);
		Color ink = BarLook.Ink;
		if (Order == null)
		{
			Text("Für niemanden", new Vector2(-70f, -28f), 11, ink, 140f, HorizontalAlignment.Left);
			Text("Frei mixen – neue Rezepte landen im Buch.", new Vector2(-70f, -8f), 10, ink, 140f, HorizontalAlignment.Left, 3);
		}
		else
		{
			bool ready = BarService.HasDrinkFor(Order);
			Text((ready ? "✓ " : "") + Order.GuestName, new Vector2(-70f, -28f), 11, ink, 140f, HorizontalAlignment.Left);
			Text("„" + Order.Template.Text + "“", new Vector2(-70f, -8f), 10, ink, 140f, HorizontalAlignment.Left, 3);
			if (Order.HintRevealed && !string.IsNullOrWhiteSpace(Order.Template.Hint))
			{
				Text(Order.Template.Hint, new Vector2(-70f, 36f), 9, new Color(0.15f, 0.3f, 0.5f), 140f, HorizontalAlignment.Left);
			}
			if (Order.OnDuty)
			{
				// Guest card note: on duty (guards, officials) – the house rules are stricter for them. A red rubber stamp.
				DrawSetTransform(new Vector2(40f, 28f), -0.08f, Vector2.One);
				DrawRect(new Rect2(-33f, -9f, 66f, 18f), new Color(0.75f, 0.12f, 0.1f, 0.85f), false, 2f);
				Text("IM DIENST", new Vector2(-33f, 4f), 10, new Color(0.75f, 0.12f, 0.1f, 0.95f), 66f);
				DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
			}
			DrawStamp(ready);
		}
		if (Selected)
		{
			// a red pin
			DrawCircle(new Vector2(62f, -34f), 5f, new Color(0.85f, 0.2f, 0.15f));
			DrawCircle(new Vector2(61f, -35f), 1.6f, new Color(1f, 0.8f, 0.75f));
		}
		HoverRing(card);
	}

	/// <summary>"FERTIG" stamp that drops onto the note when a drink for this guest stands on the tray.</summary>
	private void DrawStamp(bool ready)
	{
		if (!ready)
		{
			_readySince = 0;
			return;
		}
		if (_readySince == 0)
		{
			_readySince = Time.GetTicksMsec();
			View?.Sfx(BarSfx.Kind.Stamp, 0.8f);
		}
		float age = (Time.GetTicksMsec() - _readySince) / 1000f;
		float scale = 1f + 1.6f * Mathf.Max(0f, 1f - age / 0.18f);
		float alpha = Mathf.Clamp(age / 0.08f, 0f, 1f);
		DrawSetTransform(new Vector2(-8f, 14f), -0.22f, new Vector2(scale, scale));
		Color color = new Color(0.12f, 0.5f, 0.25f, 0.9f * alpha);
		DrawRect(new Rect2(-34f, -11f, 68f, 22f), color, false, 3f);
		Text("FERTIG", new Vector2(-34f, 6f), 15, color, 68f);
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}
}
