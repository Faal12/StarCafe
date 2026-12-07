using Godot;

/// <summary>
/// Thin bar under "Bekanntheit" in the HUD: how far the tavern is on the way to the next fame level,
/// with this week's word of mouth as a lighter piece (green ahead, red eating into the bar).
/// Redraws only when the numbers change.
/// </summary>
public partial class FameMeter : Control
{
	private int _value;

	private int _from;

	private int _to;

	private int _pending;

	private bool _top;

	public void SetFame(int value, FameLevel level, FameLevel next, int pending)
	{
		int to = next?.From ?? 100;
		bool top = next == null;
		if (value == _value && level.From == _from && to == _to && pending == _pending && top == _top)
		{
			return;
		}
		_value = value;
		_from = level.From;
		_to = to;
		_pending = pending;
		_top = top;
		QueueRedraw();
	}

	private float At(int value)
	{
		float span = Mathf.Max(1, _to - _from);
		return Mathf.Clamp((value - _from) / span, 0f, 1f) * Size.X;
	}

	public override void _Draw()
	{
		Color gold = new Color(0.95f, 0.82f, 0.45f);
		DrawRect(new Rect2(0f, 0f, Size.X, Size.Y), new Color(1f, 1f, 1f, 0.08f));
		float now = _top ? Size.X : At(_value);
		DrawRect(new Rect2(0f, 0f, now, Size.Y), new Color(gold, 0.85f));
		if (_pending > 0 && !_top)
		{
			float ahead = At(_value + _pending);
			DrawRect(new Rect2(now, 0f, ahead - now, Size.Y), new Color(0.55f, 1f, 0.7f, 0.65f));
		}
		else if (_pending < 0)
		{
			float back = _top ? Size.X * Mathf.Max(0f, 1f + _pending / 15f) : At(_value + _pending);
			DrawRect(new Rect2(back, 0f, now - back, Size.Y), new Color(1f, 0.45f, 0.4f, 0.8f));
		}
		DrawRect(new Rect2(0f, 0f, Size.X, 1f), new Color(1f, 1f, 1f, 0.12f));
	}
}
