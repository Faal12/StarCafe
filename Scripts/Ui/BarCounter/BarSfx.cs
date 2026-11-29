using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Sound effects of the bar. If real recordings lie in <c>res://Assets/Audio/Bar/</c> (see the README there) they are used:
/// <c>pick.ogg</c>, <c>pick2.ogg</c>, <c>pick_3.wav</c> … (any of ogg/wav/mp3, one random file per play). Without a file the sound is made
/// from scratch in code, modelled on how real things sound:
/// glass and metal ring with several overtones that fade at different speeds (modal synthesis), ice is a handful of tiny
/// random clicks, liquid is a quiet stream plus rising bubbles, wood knocks low and dull, paper is filtered noise.
/// Every sound exists in three variants and is played with a little random pitch and volume, so repeated sounds do not
/// sound like a machine gun. Every kind sounds clearly different from the others and the noisy ones are kept quiet and soft.
/// </summary>
public static class BarSfx
{
	public enum Kind
	{
		/// <summary>Picking up a bottle or glass: a soft glass tap. File name: <c>pick</c>.</summary>
		Tick,
		/// <summary>Setting something down on the wooden counter.</summary>
		Drop,
		/// <summary>Liquid running into the shaker.</summary>
		Glug,
		/// <summary>Ice and glass: clinking.</summary>
		Clink,
		/// <summary>Shaking ice in the metal shaker.</summary>
		Rattle,
		/// <summary>Heating: hiss and crackle.</summary>
		Sizzle,
		/// <summary>A drink was made right: service bell.</summary>
		Ding,
		/// <summary>Rule broken or not possible: a low, dull double tone.</summary>
		Buzz,
		/// <summary>Wooden stamp on paper.</summary>
		Stamp,
		/// <summary>Page turned, note taken from the board.</summary>
		Page,
		/// <summary>Stirring with the spoon: a light metal tinkle that swirls.</summary>
		Stir,
	}

	/// <summary>The base name of the sound files of a kind (<c>pick</c>, <c>drop</c>, <c>pour</c>, <c>clink</c>, <c>shake</c>, <c>sizzle</c>, <c>ding</c>, <c>deny</c>, <c>stamp</c>, <c>page</c>, <c>stir</c>).</summary>
	public static string FileName(Kind kind) => kind switch
	{
		Kind.Tick => "pick",
		Kind.Drop => "drop",
		Kind.Glug => "pour",
		Kind.Clink => "clink",
		Kind.Rattle => "shake",
		Kind.Sizzle => "sizzle",
		Kind.Ding => "ding",
		Kind.Buzz => "deny",
		Kind.Stamp => "stamp",
		Kind.Page => "page",
		_ => "stir",
	};

	/// <summary>How loud a synthesized kind is after normalising: noisy sounds are kept lower, tonal ones can be clearer.</summary>
	private static float Peak(Kind kind) => kind switch
	{
		Kind.Sizzle => 0.35f,
		Kind.Rattle => 0.5f,
		Kind.Glug => 0.5f,
		Kind.Page => 0.45f,
		Kind.Drop => 0.7f,
		Kind.Stamp => 0.7f,
		Kind.Stir => 0.55f,
		Kind.Buzz => 0.7f,
		_ => 0.8f,
	};

	private const string Folder = "res://Assets/Audio/Bar/";

	private static readonly Dictionary<Kind, List<AudioStream>> Files = new();

	/// <summary>The recordings that exist for a kind (empty: the synthesized sound is used). Names: <c>pick</c>, <c>pick2</c>, <c>pick_3</c> … with .ogg, .wav or .mp3.</summary>
	public static IReadOnlyList<AudioStream> Recordings(Kind kind)
	{
		if (Files.TryGetValue(kind, out List<AudioStream> known))
		{
			return known;
		}
		List<AudioStream> found = new();
		string name = FileName(kind);
		string[] extensions = { "ogg", "wav", "mp3" };
		for (int n = 0; n <= 9; n++)
		{
			string[] stems = n == 0 ? new[] { name } : new[] { name + n, name + "_" + n };
			foreach (string stem in stems)
			{
				foreach (string extension in extensions)
				{
					string path = Folder + stem + "." + extension;
					if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is AudioStream stream)
					{
						found.Add(stream);
					}
				}
			}
		}
		Files[kind] = found;
		return found;
	}

	private const int Rate = 32000;

	private const int Variants = 3;

	private static readonly Dictionary<(Kind, int), AudioStreamWav> Cache = new();

	private static readonly Random Chooser = new Random();

	/// <summary>Plays a sound on a temporary player under <paramref name="host"/>. Volume 0..1 (the master volume of the game still applies).</summary>
	public static void Play(Node host, Kind kind, float volume = 1f, float pitch = 1f)
	{
		if (host == null || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree())
		{
			return;
		}
		float jitterPitch = 0.94f + (float)Chooser.NextDouble() * 0.12f;
		float jitterVolume = 0.85f + (float)Chooser.NextDouble() * 0.15f;
		IReadOnlyList<AudioStream> recordings = Recordings(kind);
		AudioStreamPlayer player = new AudioStreamPlayer
		{
			Stream = recordings.Count > 0 ? recordings[Chooser.Next(recordings.Count)] : Get(kind, Chooser.Next(Variants)),
			VolumeDb = Mathf.LinearToDb(Mathf.Clamp(volume, 0.01f, 1f) * jitterVolume * 0.6f),
			PitchScale = pitch * jitterPitch,
			ProcessMode = Node.ProcessModeEnum.Always,
		};
		host.AddChild(player);
		player.Finished += player.QueueFree;
		player.Play();
	}

	/// <summary>One variant of a sound as a stream (also used by tests and previews).</summary>
	public static AudioStreamWav Get(Kind kind, int variant = 0)
	{
		variant = Math.Abs(variant) % Variants;
		if (!Cache.TryGetValue((kind, variant), out AudioStreamWav stream))
		{
			stream = ToStream(Synthesize(kind, variant));
			Cache[(kind, variant)] = stream;
		}
		return stream;
	}

	/// <summary>The raw samples (-1..1) of a sound variant, normalised so the loudest peak is the same for every sound.</summary>
	public static float[] Synthesize(Kind kind, int variant = 0)
	{
		Random random = new Random((int)kind * 7919 + variant * 104729 + 13);
		float[] samples = kind switch
		{
			Kind.Tick => GlassTap(random, 0.16f, 0.8f),
			Kind.Drop => WoodKnock(random),
			Kind.Glug => Pour(random),
			Kind.Clink => IceClinks(random),
			Kind.Rattle => ShakerRattle(random),
			Kind.Sizzle => Hiss(random),
			Kind.Ding => Bell(random),
			Kind.Buzz => Denied(random),
			Kind.Stamp => StampOnPaper(random),
			Kind.Stir => SpoonStir(random),
			_ => PaperRustle(random),
		};
		return Finish(samples, Peak(kind));
	}

	// ───────────── the sounds ─────────────

	/// <summary>A tap on glass: overtones of a thin glass wall (ratios of a bowl), short click on top.</summary>
	private static float[] GlassTap(Random random, float seconds, float level)
	{
		float baseHz = 1900f + (float)random.NextDouble() * 700f;
		return Build(seconds, (t, i) =>
		{
			float modal = Modal(t, baseHz, GlassRatios, GlassDecays, GlassAmps);
			float click = t < 0.004f ? Noise(random) * (1f - t / 0.004f) * 0.5f : 0f;
			return (modal * 0.7f + click) * level;
		});
	}

	/// <summary>A bottle or glass set down on wood: low dull knock, no ringing.</summary>
	private static float[] WoodKnock(Random random)
	{
		float baseHz = 130f + (float)random.NextDouble() * 50f;
		float low = 0f;
		return Build(0.22f, (t, i) =>
		{
			float body = Modal(t, baseHz, new[] { 1f, 2.1f, 3.4f }, new[] { 38f, 60f, 85f }, new[] { 1f, 0.5f, 0.25f });
			low += (Noise(random) - low) * 0.12f; // lowpassed noise: the thump of the contact
			float thump = low * Mathf.Exp(-t * 70f) * 1.4f;
			float tick = t < 0.003f ? Noise(random) * 0.3f : 0f;
			return body * 0.8f + thump + tick;
		});
	}

	/// <summary>
	/// Liquid into a container: only many small water drops (a short sine that rises in pitch, like a bubble closing), no noise
	/// underneath, so there is no hiss in the background. Denser towards the middle, like a stream that fills the glass.
	/// </summary>
	private static float[] Pour(Random random)
	{
		const float seconds = 0.6f;
		const int bubbleCount = 26;
		float[] starts = new float[bubbleCount];
		float[] freqs = new float[bubbleCount];
		float[] lengths = new float[bubbleCount];
		float[] amps = new float[bubbleCount];
		for (int b = 0; b < bubbleCount; b++)
		{
			float x = (float)random.NextDouble();
			starts[b] = (0.5f + 0.5f * Mathf.Sin((x - 0.25f) * Mathf.Pi)) * (seconds - 0.1f); // clustered in the middle
			freqs[b] = 380f + (float)random.NextDouble() * 900f;
			lengths[b] = 0.018f + (float)random.NextDouble() * 0.03f;
			amps[b] = 0.3f + (float)random.NextDouble() * 0.5f;
		}
		return Build(seconds, (t, i) =>
		{
			float bubbles = 0f;
			for (int b = 0; b < bubbleCount; b++)
			{
				float local = t - starts[b];
				if (local >= 0f && local < lengths[b])
				{
					float chirp = freqs[b] * (1f + 5f * local);
					float envelope = Mathf.Sin(local / lengths[b] * Mathf.Pi);
					bubbles += (Mathf.Sin(Mathf.Tau * chirp * local) + 0.25f * Mathf.Sin(Mathf.Tau * chirp * 2f * local)) * amps[b] * envelope;
				}
			}
			return bubbles * 0.5f * Fade(t, 0.03f, seconds, 0.12f);
		});
	}

	/// <summary>Ice cubes against a glass: three or four light clinks of different pitch.</summary>
	private static float[] IceClinks(Random random)
	{
		int hits = 3 + random.Next(2);
		float[] at = new float[hits];
		float[] hz = new float[hits];
		float[] amp = new float[hits];
		for (int h = 0; h < hits; h++)
		{
			at[h] = h == 0 ? 0f : at[h - 1] + 0.05f + (float)random.NextDouble() * 0.11f;
			hz[h] = 2300f + (float)random.NextDouble() * 1700f;
			amp[h] = 0.5f + (float)random.NextDouble() * 0.5f;
		}
		return Build(0.6f, (t, i) =>
		{
			float sum = 0f;
			for (int h = 0; h < hits; h++)
			{
				float local = t - at[h];
				if (local >= 0f)
				{
					sum += Modal(local, hz[h], GlassRatios, new[] { 28f, 40f, 60f, 90f }, GlassAmps) * amp[h];
				}
			}
			return sum * 0.45f;
		});
	}

	/// <summary>Ice cubes tumbling in a metal shaker: many tiny impacts and a low rumble.</summary>
	private static float[] ShakerRattle(Random random)
	{
		const float seconds = 0.5f;
		int hits = 22;
		float[] at = new float[hits];
		float[] hz = new float[hits];
		float[] amp = new float[hits];
		for (int h = 0; h < hits; h++)
		{
			at[h] = (float)random.NextDouble() * (seconds - 0.08f);
			hz[h] = 1100f + (float)random.NextDouble() * 2400f;
			amp[h] = 0.25f + (float)random.NextDouble() * 0.7f;
		}
		float low = 0f;
		return Build(seconds, (t, i) =>
		{
			float sum = 0f;
			for (int h = 0; h < hits; h++)
			{
				float local = t - at[h];
				if (local >= 0f && local < 0.06f)
				{
					sum += (Mathf.Sin(Mathf.Tau * hz[h] * local) + 0.5f * Mathf.Sin(Mathf.Tau * hz[h] * 2.7f * local)) * Mathf.Exp(-local * 120f) * amp[h];
				}
			}
							low += (Noise(random) - low) * 0.03f;
			return sum * 0.3f + low * 0.35f * Fade(t, 0.03f, seconds, 0.15f);
		});
	}

	/// <summary>Something hot on a plate: soft hiss and random crackles.</summary>
	private static float[] Hiss(Random random)
	{
		const float seconds = 0.9f;
		float prev = 0f, soft = 0f;
		return Build(seconds, (t, i) =>
		{
			float n = Noise(random);
			float high = n - prev; // first difference: highpassed noise
			prev = n;
			soft += (high - soft) * 0.35f; // and a lowpass on top: a soft "sss", not a sharp hiss
			float envelope = Fade(t, 0.18f, seconds, 0.45f);
			float crackle = random.NextDouble() < 0.0009 ? (float)(random.NextDouble() * 2.0 - 1.0) * 2.4f : 0f;
			return soft * 0.5f * envelope + crackle * envelope * 0.5f;
		});
	}

	/// <summary>Service bell: bright strike, inharmonic overtones, long ring.</summary>
	private static float[] Bell(Random random)
	{
		float baseHz = 1480f + (float)random.NextDouble() * 160f;
		return Build(1.3f, (t, i) =>
		{
			float strike = t < 0.003f ? Noise(random) * 0.4f : 0f;
			return Modal(t, baseHz, new[] { 1f, 2.76f, 5.4f, 8.93f }, new[] { 2.6f, 3.8f, 6.5f, 11f }, new[] { 1f, 0.55f, 0.3f, 0.15f }) * 0.8f + strike;
		});
	}

	/// <summary>"No": two soft falling tones, like a muted wooden block and a low chime, not a harsh buzzer.</summary>
	private static float[] Denied(Random random)
	{
		float first = 240f + (float)random.NextDouble() * 20f;
		return Build(0.42f, (t, i) =>
		{
			float a = Mathf.Sin(Mathf.Tau * first * t) * Mathf.Exp(-t * 9f);
			float local = t - 0.15f;
			float b = local > 0f ? Mathf.Sin(Mathf.Tau * (first * 0.78f) * local) * Mathf.Exp(-local * 8f) : 0f;
			float body = (a + b) * (0.7f + 0.3f * Mathf.Sin(Mathf.Tau * 6f * t)); // slight wobble
			float tap = t < 0.005f ? Noise(random) * 0.35f : 0f;
			return body + tap;
		});
	}

	/// <summary>A wooden stamp on a stack of paper: dull thump, short paper slap.</summary>
	private static float[] StampOnPaper(Random random)
	{
		float low = 0f, mid = 0f;
		return Build(0.3f, (t, i) =>
		{
			float thump = Mathf.Sin(Mathf.Tau * (110f - 160f * t) * t) * Mathf.Exp(-t * 26f);
			low += (Noise(random) - low) * 0.1f;
			mid += (Noise(random) - mid) * 0.4f;
			float body = low * Mathf.Exp(-t * 45f) * 1.6f;
			float slap = (mid - low) * Mathf.Exp(-t * 55f) * 0.9f;
			return thump * 0.9f + body + slap;
		});
	}

	/// <summary>Paper: band-limited noise in two soft swells.</summary>
	private static float[] PaperRustle(Random random)
	{
		float a = 0f, b = 0f;
		return Build(0.26f, (t, i) =>
		{
			float n = Noise(random);
			a += (n - a) * 0.35f;
			b += (a - b) * 0.1f;
			float band = a - b; // roughly 1.5–6 kHz
			float swell = Mathf.Sin(Mathf.Clamp(t / 0.12f, 0f, 1f) * Mathf.Pi) * 0.8f + Mathf.Sin(Mathf.Clamp((t - 0.1f) / 0.15f, 0f, 1f) * Mathf.Pi) * 0.6f;
			return band * swell * 1.1f;
		});
	}

	/// <summary>Spoon in a glass: a few light metal tinkles on glass whose pitch rises and falls, with a soft swish between.</summary>
	private static float[] SpoonStir(Random random)
	{
		const float seconds = 0.7f;
		int taps = 4;
		float[] at = new float[taps];
		float[] hz = new float[taps];
		for (int h = 0; h < taps; h++)
		{
			at[h] = 0.02f + h * 0.17f + (float)random.NextDouble() * 0.03f;
			hz[h] = 3100f + (float)random.NextDouble() * 900f + h * 120f;
		}
		float low = 0f;
		return Build(seconds, (t, i) =>
		{
			float sum = 0f;
			for (int h = 0; h < taps; h++)
			{
				float local = t - at[h];
				if (local >= 0f)
				{
					sum += Modal(local, hz[h], new[] { 1f, 2.9f, 5.1f }, new[] { 45f, 80f, 130f }, new[] { 1f, 0.45f, 0.2f }) * (0.9f - h * 0.1f);
				}
			}
			low += (Noise(random) - low) * 0.06f;
			float swish = low * (0.5f + 0.5f * Mathf.Sin(Mathf.Tau * 3.2f * t)) * 0.4f * Fade(t, 0.05f, seconds, 0.2f);
			return sum * 0.5f + swish;
		});
	}

	// ───────────── building blocks ─────────────

	// Overtone ratios of a thin glass: they are not whole numbers, which is what makes it sound like glass and not like a flute.
	private static readonly float[] GlassRatios = { 1f, 2.32f, 4.25f, 6.63f };

	private static readonly float[] GlassDecays = { 38f, 52f, 78f, 120f };

	private static readonly float[] GlassAmps = { 1f, 0.6f, 0.32f, 0.16f };

	/// <summary>Sum of decaying sine partials at multiples (ratios) of a base frequency.</summary>
	private static float Modal(float t, float baseHz, float[] ratios, float[] decays, float[] amps)
	{
		float sum = 0f;
		for (int p = 0; p < ratios.Length; p++)
		{
			sum += Mathf.Sin(Mathf.Tau * baseHz * ratios[p] * t) * Mathf.Exp(-t * decays[p]) * amps[p];
		}
		return sum / 1.6f;
	}

	/// <summary>Fade in over <paramref name="inTime"/>, fade out over the last <paramref name="outTime"/> seconds (no clicks at the ends).</summary>
	private static float Fade(float t, float inTime, float total, float outTime)
	{
		float up = Mathf.Clamp(t / inTime, 0f, 1f);
		float down = Mathf.Clamp((total - t) / outTime, 0f, 1f);
		return Mathf.Min(up, down);
	}

	private static float[] Build(float seconds, Func<float, int, float> sample)
	{
		int count = (int)(seconds * Rate);
		float[] data = new float[count];
		for (int i = 0; i < count; i++)
		{
			data[i] = sample(i / (float)Rate, i);
		}
		return data;
	}

	private static float Noise(Random random) => (float)(random.NextDouble() * 2.0 - 1.0);

	/// <summary>Removes any offset, normalises the peak to 0.85 and fades the last 20 ms so there is no click.</summary>
	private static float[] Finish(float[] samples, float target = 0.85f)
	{
		double mean = 0.0;
		foreach (float s in samples)
		{
			mean += s;
		}
		mean /= Math.Max(1, samples.Length);
		float peak = 0.0001f;
		for (int i = 0; i < samples.Length; i++)
		{
			samples[i] -= (float)mean;
			peak = Math.Max(peak, Math.Abs(samples[i]));
		}
		int tail = Math.Min(samples.Length, Rate / 50);
		for (int i = 0; i < samples.Length; i++)
		{
			float gain = target / peak;
			if (i >= samples.Length - tail)
			{
				gain *= (samples.Length - i) / (float)tail;
			}
			samples[i] = Mathf.Clamp(samples[i] * gain, -1f, 1f);
		}
		return samples;
	}

	private static AudioStreamWav ToStream(float[] samples)
	{
		byte[] bytes = new byte[samples.Length * 2];
		for (int i = 0; i < samples.Length; i++)
		{
			short value = (short)(Mathf.Clamp(samples[i], -1f, 1f) * short.MaxValue);
			bytes[i * 2] = (byte)(value & 0xFF);
			bytes[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
		}
		return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = bytes };
	}
}
