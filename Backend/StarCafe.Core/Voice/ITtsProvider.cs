using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace StarCafe.Core.Voice;

public enum TtsProviderKind
{
	Piper,
	Gemini,
	ElevenLabs,
	System
}

public sealed record TtsVoice(string Id, string Label);

/// <param name="CharacterName">Who speaks; lets a provider pick a stable voice per character.</param>
/// <param name="Slot">Voice slot from the launcher ("Floki", "Standard").</param>
/// <param name="VoiceId">Chosen voice, empty = automatic.</param>
/// <param name="Rate">Speaking rate, 1.0 = normal.</param>
public sealed record TtsRequest(string CharacterName, string Slot, string Text, string VoiceId, double Rate);

public sealed class TtsException : Exception
{
	public TtsException(string message) : base(message) { }
	public TtsException(string message, Exception inner) : base(message, inner) { }

	/// <summary>
	/// The provider will keep failing until the player changes something (wrong or missing key, no credit left, no permission).
	/// The speech service then stops asking it for a while instead of failing on every line.
	/// </summary>
	public bool Permanent { get; init; }

	/// <summary>Short reason for the player, e.g. "Guthaben aufgebraucht".</summary>
	public static string ReasonForHttp(int code) => code switch
	{
		401 or 403 => "Schlüssel ungültig oder ohne Berechtigung",
		402 => "Guthaben aufgebraucht",
		_ => null,
	};
}

public interface ITtsProvider
{
	TtsProviderKind Kind { get; }
	string Name { get; }

	/// <summary>False with a readable reason when the provider cannot speak right now (missing files, key, voices).</summary>
	bool IsReady(out string problem);

	IReadOnlyList<TtsVoice> GetVoices();

	/// <summary>Everything that changes the audio, so identical lines can come from the cache.</summary>
	string CacheKey(TtsRequest request);

	/// <summary>Returns a complete RIFF/WAV file (16-bit PCM). Throws TtsException with a readable message.</summary>
	Task<byte[]> SynthesizeAsync(TtsRequest request);
}

public static class WavFile
{
	/// <summary>Length in seconds of a 16-bit WAV file (0 if the header cannot be read).</summary>
	public static double DurationSeconds(byte[] wav)
	{
		if (wav == null || wav.Length < 44)
		{
			return 0;
		}
		int byteRate = 0;
		int position = 12;
		while (position + 8 <= wav.Length)
		{
			string id = System.Text.Encoding.ASCII.GetString(wav, position, 4);
			long size = BitConverter.ToUInt32(wav, position + 4);
			int body = position + 8;
			if (id == "fmt " && body + 12 <= wav.Length)
			{
				byteRate = BitConverter.ToInt32(wav, body + 8);
			}
			else if (id == "data")
			{
				long available = wav.Length - body;
				long length = Math.Min(size, available);
				return byteRate > 0 ? length / (double)byteRate : 0;
			}
			position = (int)Math.Min(int.MaxValue, body + size + (size & 1));
		}
		return 0;
	}

	/// <summary>Wraps headerless 16-bit mono PCM into a WAV container.</summary>
	public static byte[] FromPcm16Mono(byte[] pcm, int sampleRate)
	{
		using var stream = new System.IO.MemoryStream(44 + pcm.Length);
		using var writer = new System.IO.BinaryWriter(stream);
		writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
		writer.Write(36 + pcm.Length);
		writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
		writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
		writer.Write(16);
		writer.Write((short)1);
		writer.Write((short)1);
		writer.Write(sampleRate);
		writer.Write(sampleRate * 2);
		writer.Write((short)2);
		writer.Write((short)16);
		writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
		writer.Write(pcm.Length);
		writer.Write(pcm);
		writer.Flush();
		return stream.ToArray();
	}
}
