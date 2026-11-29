using System.Collections.Generic;
using Godot;

/// <summary>
/// Little effects on the counter: liquid drops while pouring, steam over the burner, frost from the ice bucket,
/// sparkles when a drink is finished. Purely visual (frontend); the name PourFx stays for the existing code.
/// </summary>
public partial class PourFx : Node2D
{
	private enum Shape { Drop, Steam, Spark, Frost }

	private struct Particle
	{
		public Vector2 Pos;
		public Vector2 Vel;
		public Color Color;
		public float Life;
		public float MaxLife;
		public float Size;
		public float Gravity;
		public Shape Shape;
	}

	private readonly List<Particle> _particles = new();

	/// <summary>Drops from <paramref name="from"/> towards <paramref name="to"/> (bottle mouth to shaker mouth).</summary>
	public void Spawn(Vector2 from, Vector2 to, Color color)
	{
		Vector2 dir = to - from;
		for (int i = 0; i < 3; i++)
		{
			Vector2 vel = new Vector2(dir.X * 2.2f + (float)GD.RandRange(-20, 20), (float)GD.RandRange(-30, 30));
			Add(new Particle { Pos = from, Vel = vel, Color = color, Life = 0.9f, MaxLife = 0.9f, Size = 3.5f, Gravity = 900f, Shape = Shape.Drop });
		}
	}

	/// <summary>A puff of steam that rises and thins out.</summary>
	public void Steam(Vector2 at)
	{
		Add(new Particle
		{
			Pos = at + new Vector2((float)GD.RandRange(-14, 14), 0f),
			Vel = new Vector2((float)GD.RandRange(-10, 10), (float)GD.RandRange(-70, -40)),
			Color = new Color(1f, 0.85f, 0.7f, 0.5f),
			Life = 1.2f,
			MaxLife = 1.2f,
			Size = 5f,
			Gravity = -10f,
			Shape = Shape.Steam,
		});
	}

	/// <summary>Cold mist falling from the ice bucket.</summary>
	public void Frost(Vector2 at)
	{
		Add(new Particle
		{
			Pos = at + new Vector2((float)GD.RandRange(-20, 20), 0f),
			Vel = new Vector2((float)GD.RandRange(-15, 15), (float)GD.RandRange(10, 40)),
			Color = new Color(0.8f, 0.95f, 1f, 0.8f),
			Life = 0.8f,
			MaxLife = 0.8f,
			Size = 3f,
			Gravity = 60f,
			Shape = Shape.Frost,
		});
	}

	/// <summary>A burst of sparks (drink finished, rule verdict).</summary>
	public void Sparkle(Vector2 at, Color color, int count = 18)
	{
		for (int i = 0; i < count; i++)
		{
			float angle = (float)GD.RandRange(0.0, Mathf.Tau);
			float speed = (float)GD.RandRange(60.0, 220.0);
			Add(new Particle
			{
				Pos = at,
				Vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
				Color = color,
				Life = (float)GD.RandRange(0.5, 1.0),
				MaxLife = 1.0f,
				Size = (float)GD.RandRange(2.0, 4.0),
				Gravity = 160f,
				Shape = Shape.Spark,
			});
		}
	}

	private void Add(Particle particle)
	{
		if (_particles.Count < 400)
		{
			_particles.Add(particle);
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		for (int i = _particles.Count - 1; i >= 0; i--)
		{
			Particle p = _particles[i];
			p.Vel += new Vector2(0f, p.Gravity * dt);
			p.Pos += p.Vel * dt;
			p.Life -= dt;
			bool hitCounter = p.Shape == Shape.Drop && p.Pos.Y > BarCounterView.CounterTop;
			if (p.Life <= 0f || hitCounter)
			{
				_particles.RemoveAt(i);
			}
			else
			{
				_particles[i] = p;
			}
		}
		QueueRedraw();
	}

	public override void _Draw()
	{
		foreach (Particle p in _particles)
		{
			float k = Mathf.Clamp(p.Life / p.MaxLife, 0f, 1f);
			switch (p.Shape)
			{
			case Shape.Drop:
				DrawCircle(p.Pos, p.Size, p.Color);
				break;
			case Shape.Steam:
				DrawCircle(p.Pos, p.Size + (1f - k) * 9f, new Color(p.Color, p.Color.A * k));
				break;
			case Shape.Frost:
				DrawCircle(p.Pos, p.Size, new Color(p.Color, p.Color.A * k));
				break;
			default:
				DrawCircle(p.Pos, p.Size * (0.4f + 0.6f * k), new Color(p.Color, k));
				DrawCircle(p.Pos, p.Size * 1.8f * k, new Color(p.Color, 0.25f * k));
				break;
			}
		}
	}
}
