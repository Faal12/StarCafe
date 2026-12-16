using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>One action in the wheel (e.g. "Bestellung", "Plaudern", "Tasche").</summary>
public sealed class WheelOption
{
	public string Label { get; init; } = "";

	/// <summary>Short sign in the segment ("!", "☕", "…").</summary>
	public string Glyph { get; init; } = "";

	public Action Run { get; init; }

	public bool Enabled { get; init; } = true;

	/// <summary>Why it is disabled (shown under the wheel).</summary>
	public string Reason { get; init; } = "";

	/// <summary>Optional input action that triggers this option directly, without opening the wheel (e.g. "pickpocket" = Q).</summary>
	public string Hotkey { get; init; } = "";

	/// <summary>Key hint for <see cref="Hotkey"/> ("Q").</summary>
	public string HotkeyLabel { get; init; } = "";
}

/// <summary>Something the player can interact with. It registers itself while the player is close.</summary>
public interface IWheelSource
{
	/// <summary>The node in the world (for the distance to the player).</summary>
	Node2D WheelNode { get; }

	/// <summary>Name shown above the wheel ("Händler (Myrr)", "Bar", "Aufzug").</summary>
	string WheelTitle { get; }

	/// <summary>The actions available right now (empty = nothing to do here at the moment).</summary>
	void CollectOptions(List<WheelOption> options);
}

/// <summary>
/// One HUD for all interactions: a wheel above the Wirt. Close to something usable, a small "E" badge with its name floats
/// over the head; E opens the wheel with every action for that thing (guest: order, serve, chat, pocket …).
/// Choose with the mouse direction, A/D or the number keys, confirm with E or a click, cancel with Esc or right click.
/// Options with a hotkey (Q = Tasche) also work without opening the wheel.
/// Placeholder look, drawn in code (<see cref="_Draw"/>); all objects only provide <see cref="IWheelSource"/>.
/// </summary>
public partial class ActionWheel : Node2D
{
	private const float Inner = 34f;

	private const float Outer = 96f;

	private static readonly List<IWheelSource> Sources = new List<IWheelSource>();

	private static ActionWheel _instance;

	private readonly List<WheelOption> _options = new List<WheelOption>();

	private IWheelSource _current;

	private string _title = "";

	private int _selected;

	private float _open;

	private Vector2 _lastMouse;

	public static bool IsOpen { get; private set; }

	/// <summary>The player came close (call from BodyEntered).</summary>
	public static void Register(IWheelSource source)
	{
		if (source == null || Sources.Contains(source))
		{
			return;
		}
		Sources.Add(source);
		Ensure(source.WheelNode);
	}

	/// <summary>The player walked away (call from BodyExited and _ExitTree).</summary>
	public static void Unregister(IWheelSource source)
	{
		Sources.Remove(source);
	}

	private static void Ensure(Node anyNode)
	{
		if (_instance != null && IsInstanceValid(_instance) && _instance.IsInsideTree())
		{
			return;
		}
		if (anyNode?.GetTree()?.GetFirstNodeInGroup("Player") is Node2D player)
		{
			// High enough above the head to clear the name and bubble of a guest sitting right in front of the Wirt.
			ActionWheel wheel = new ActionWheel { Name = "ActionWheel", Position = new Vector2(0f, Player.HeadTop - 91f), ZIndex = 4095, ZAsRelative = false };
			player.AddChild(wheel);
		}
	}

	public override void _Ready()
	{
		_instance = this;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _ExitTree()
	{
		if (_instance == this)
		{
			_instance = null;
			IsOpen = false;
		}
	}

	/// <summary>Other windows are open, the game is paused or the lift is moving: no wheel.</summary>
	private bool Blocked =>
		GetTree().Paused || DialogueController.IsOpen || EventPanel.IsOpen || OrderPanel.IsOpen || BarCounterView.IsOpen
		|| PickpocketHud.IsOpen || GuestChatPanel.IsOpen || CircuitGame.IsOpen || PressureGame.IsOpen || SealLockGame.IsOpen || RadioGame.IsOpen || DockingGame.IsOpen || SupplyWindow.IsOpen || DeckManager.IsTraveling || DeckManager.MenuOpen;

	private IWheelSource Nearest()
	{
		Sources.RemoveAll(s => s is not GodotObject o || !IsInstanceValid(o) || s.WheelNode == null || !s.WheelNode.IsInsideTree());
		Vector2 me = GetParent<Node2D>().GlobalPosition;
		IWheelSource best = null;
		float bestDistance = float.MaxValue;
		List<WheelOption> probe = new List<WheelOption>();
		foreach (IWheelSource source in Sources)
		{
			probe.Clear();
			source.CollectOptions(probe);
			if (probe.Count == 0)
			{
				continue;
			}
			float d = source.WheelNode.GlobalPosition.DistanceTo(me);
			if (d < bestDistance)
			{
				best = source;
				bestDistance = d;
			}
		}
		return best;
	}

	public override void _Process(double delta)
	{
		if (IsOpen && (Blocked || _current == null || !IsInstanceValid(_current as GodotObject)))
		{
			Close();
		}
		if (!IsOpen)
		{
			_current = Blocked ? null : Nearest();
			_title = _current?.WheelTitle ?? "";
		}
		else
		{
			// Hover: point with the mouse.
			Vector2 mouse = GetViewport().GetMousePosition();
			Vector2 toMouse = GetGlobalMousePosition() - GlobalPosition;
			if (mouse.DistanceTo(_lastMouse) > 2f && toMouse.Length() > Inner && _options.Count > 0)
			{
				_selected = IndexAt(toMouse.Angle());
			}
			_lastMouse = mouse;
		}
		_open = Mathf.MoveToward(_open, IsOpen ? 1f : 0f, (float)delta * 8f);
		KeepOnScreen();
		QueueRedraw();
	}

	/// <summary>While the wheel is open it gets every key first (the hotbar would otherwise take 1–8).</summary>
	public override void _Input(InputEvent @event)
	{
		if (IsOpen && !@event.IsEcho())
		{
			HandleOpen(@event);
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsEcho())
		{
			return;
		}
		if (!IsOpen)
		{
			if (_current == null || Blocked)
			{
				return;
			}
			if (@event.IsActionPressed("interact"))
			{
				Open();
				GetViewport().SetInputAsHandled();
				return;
			}
			// Direct hotkeys (Q = Tasche) without opening the wheel.
			List<WheelOption> options = new List<WheelOption>();
			_current.CollectOptions(options);
			WheelOption direct = options.FirstOrDefault(o => o.Enabled && o.Hotkey.Length > 0 && @event.IsActionPressed(o.Hotkey));
			if (direct != null)
			{
				GetViewport().SetInputAsHandled();
				direct.Run?.Invoke();
			}
		}
	}

	private void HandleOpen(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel") || @event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
		{
			Close();
		}
		else if (@event.IsActionPressed("interact") || @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
		{
			Confirm(_selected);
		}
		else if (@event.IsActionPressed("move_left") || @event.IsActionPressed("ui_left") || @event.IsActionPressed("move_up"))
		{
			_selected = (_selected - 1 + _options.Count) % _options.Count;
		}
		else if (@event.IsActionPressed("move_right") || @event.IsActionPressed("ui_right") || @event.IsActionPressed("move_down"))
		{
			_selected = (_selected + 1) % _options.Count;
		}
		else if (@event is InputEventKey { Pressed: true } key && key.Keycode >= Key.Key1 && key.Keycode <= Key.Key9)
		{
			int index = (int)(key.Keycode - Key.Key1);
			if (index < _options.Count)
			{
				Confirm(index);
			}
		}
		else
		{
			return;
		}
		GetViewport().SetInputAsHandled();
	}

	private void Open()
	{
		_options.Clear();
		_current.CollectOptions(_options);
		if (_options.Count == 0)
		{
			return;
		}
		_selected = Math.Max(0, _options.FindIndex(o => o.Enabled));
		_lastMouse = GetViewport().GetMousePosition();
		IsOpen = true;
		SetPlayerFree(false);
		BarSfx.Play(this, BarSfx.Kind.Tick, 0.35f);
	}

	private void Close()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		SetPlayerFree(true);
	}

	private void Confirm(int index)
	{
		if (index < 0 || index >= _options.Count)
		{
			return;
		}
		WheelOption option = _options[index];
		if (!option.Enabled)
		{
			_selected = index;
			return;
		}
		Close();
		// After the wheel is gone, so the action can open its own window.
		Callable.From(() => option.Run?.Invoke()).CallDeferred();
	}

	private void SetPlayerFree(bool free)
	{
		if (GetParent() is Player player)
		{
			player.CanMove = free;
		}
	}

	/// <summary>Above the head by default; near the edges of the screen the (open) wheel slides back into view.</summary>
	private void KeepOnScreen()
	{
		const float Above = -215f;
		Vector2 offset = new Vector2(0f, Above);
		if (GetParent() is Node2D player)
		{
			Transform2D toScreen = player.GetGlobalTransformWithCanvas();
			Vector2 screen = toScreen * offset;
			Vector2 size = GetViewportRect().Size;
			float margin = (_open > 0.02f ? Outer : 30f) + 34f;
			float scale = Mathf.Max(0.01f, toScreen.Scale.Y);
			if (screen.Y < margin)
			{
				offset.Y += (margin - screen.Y) / scale;
			}
			if (screen.X < margin)
			{
				offset.X += (margin - screen.X) / scale;
			}
			else if (screen.X > size.X - margin)
			{
				offset.X -= (screen.X - (size.X - margin)) / scale;
			}
		}
		Position = offset;
	}

	/// <summary>Segment under an angle (segments start at the top and go clockwise).</summary>
	private int IndexAt(float angle)
	{
		int n = _options.Count;
		float step = Mathf.Tau / n;
		float fromTop = Mathf.PosMod(angle + Mathf.Pi / 2f + step / 2f, Mathf.Tau);
		return Mathf.Clamp((int)(fromTop / step), 0, n - 1);
	}

	public override void _Draw()
	{
		Font font = UiTheme.BodyFont;
		if (_open < 0.02f)
		{
			if (_current == null)
			{
				return;
			}
			// Closed: small badge with E and the name of the thing in front of you.
			List<WheelOption> options = new List<WheelOption>();
			_current.CollectOptions(options);
			DrawCircle(Vector2.Zero, 15f, new Color(0.03f, 0.06f, 0.09f, 0.88f));
			DrawArc(Vector2.Zero, 15f, 0f, Mathf.Tau, 32, Holo.Accent, 2f);
			DrawString(font, new Vector2(-15f, 5f), "E", HorizontalAlignment.Center, 30f, 14, Holo.Accent);
			for (int i = 0; i < options.Count; i++)
			{
				float a = -Mathf.Pi / 2f + Mathf.Tau * i / Math.Max(1, options.Count);
				DrawCircle(Vector2.FromAngle(a) * 21f, 2.5f, options[i].Enabled ? Holo.Accent : Holo.TextDim);
			}
			Outlined(font, new Vector2(-120f, -28f), _title, 240f, 13, Colors.White);
			string hot = string.Join("  ", options.Where(o => o.Enabled && o.HotkeyLabel.Length > 0).Select(o => $"[{o.HotkeyLabel}] {o.Label}"));
			if (hot.Length > 0)
			{
				Outlined(font, new Vector2(-120f, 34f), hot, 240f, 11, Holo.TextDim);
			}
			return;
		}
		int n = Math.Max(1, _options.Count);
		float scale = Mathf.Ease(_open, -2f);
		float inner = Inner * scale;
		float outer = Outer * scale;
		float step = Mathf.Tau / n;
		for (int i = 0; i < _options.Count; i++)
		{
			WheelOption option = _options[i];
			float a0 = -Mathf.Pi / 2f - step / 2f + step * i + 0.04f;
			float a1 = a0 + step - 0.08f;
			bool selected = i == _selected;
			Color fill = !option.Enabled ? new Color(0.12f, 0.13f, 0.15f, 0.85f)
				: selected ? new Color(Holo.Accent, 0.55f) : new Color(0.03f, 0.06f, 0.09f, 0.88f);
			List<Vector2> points = new List<Vector2>();
			for (int k = 0; k <= 12; k++)
			{
				points.Add(Vector2.FromAngle(Mathf.Lerp(a0, a1, k / 12f)) * outer);
			}
			for (int k = 12; k >= 0; k--)
			{
				points.Add(Vector2.FromAngle(Mathf.Lerp(a0, a1, k / 12f)) * inner);
			}
			DrawColoredPolygon(points.ToArray(), fill);
			DrawPolyline(points.Append(points[0]).ToArray(), selected ? Holo.LineStrong : Holo.Line, selected ? 2f : 1f);
			Vector2 mid = Vector2.FromAngle((a0 + a1) / 2f) * (inner + outer) / 2f;
			Color text = option.Enabled ? (selected ? Colors.White : Holo.Text) : Holo.TextDim;
			if (option.Glyph.Length > 0)
			{
				DrawString(font, mid + new Vector2(-40f, -4f), option.Glyph, HorizontalAlignment.Center, 80f, 16, text);
			}
			DrawString(font, mid + new Vector2(-46f, 12f), option.Label, HorizontalAlignment.Center, 92f, 11, text);
			DrawString(font, mid + new Vector2(-46f, 24f), (i + 1) + (option.HotkeyLabel.Length > 0 ? " · " + option.HotkeyLabel : ""), HorizontalAlignment.Center, 92f, 9, Holo.TextDim);
		}
		DrawCircle(Vector2.Zero, inner - 3f, new Color(0.03f, 0.06f, 0.09f, 0.92f));
		Outlined(font, new Vector2(-130f, -outer - 12f), _title, 260f, 13, Colors.White);
		WheelOption current = _selected < _options.Count ? _options[_selected] : null;
		string footer = current != null && !current.Enabled && current.Reason.Length > 0 ? current.Reason : "E / Klick: wählen · Esc: zurück";
		Outlined(font, new Vector2(-140f, outer + 20f), footer, 280f, 11, current != null && !current.Enabled ? new Color(1f, 0.6f, 0.5f) : Holo.TextDim);
	}

	private void Outlined(Font font, Vector2 pos, string text, float width, int size, Color color)
	{
		DrawStringOutline(font, pos, text, HorizontalAlignment.Center, width, size, 4, Colors.Black);
		DrawString(font, pos, text, HorizontalAlignment.Center, width, size, color);
	}
}
