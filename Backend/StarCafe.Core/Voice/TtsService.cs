using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace StarCafe.Core.Voice;

public sealed record VoiceInfo(string Id, string Name, string Language);

/// <summary>A line of speech that is ready to play. Wav is null for the Windows system voice, which speaks by itself.</summary>
public sealed record TtsClip(string Text, byte[] Wav, double Seconds, string SystemVoiceId, string Source);

public static class TtsService
{
	private const string LogName = "Stimme";

	private static readonly Regex StageDirections = new(@"\*[^*]*\*|\([^)]*\)", RegexOptions.Compiled);
	private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

	private static readonly Dictionary<TtsProviderKind, ITtsProvider> Providers = new()
	{
		[TtsProviderKind.Piper] = new PiperTtsProvider(),
		[TtsProviderKind.Gemini] = new GeminiTtsProvider(),
		[TtsProviderKind.ElevenLabs] = new ElevenLabsTtsProvider(),
	};

	public static ITtsProvider ProviderFor(TtsProviderKind kind) =>
		Providers.TryGetValue(kind, out ITtsProvider provider) ? provider : null;

	/// <summary>Replaces a provider (tests use a fake one).</summary>
	internal static void SetProvider(TtsProviderKind kind, ITtsProvider provider) => Providers[kind] = provider;

	// ----- Providers that keep failing -----

	/// <summary>How long a provider with a permanent problem (no credit, wrong key) is left alone.</summary>
	public static TimeSpan SuspensionTime { get; set; } = TimeSpan.FromMinutes(10);

	private static readonly Dictionary<TtsProviderKind, DateTime> SuspendedUntil = new();

	private static bool _noVoiceNoticeShown;

	private static readonly HashSet<TtsProviderKind> NotReadyLogged = new();

	/// <summary>True while a provider is skipped because it failed for good (the reason went to the log and to the player once).</summary>
	public static bool IsSuspended(TtsProviderKind kind) => SuspendedUntil.TryGetValue(kind, out DateTime until) && DateTime.UtcNow < until;

	/// <summary>Forget all problems, e.g. after the player changed the key or the provider in the launcher.</summary>
	public static void ResetProviderProblems()
	{
		SuspendedUntil.Clear();
		NotReadyLogged.Clear();
		_noVoiceNoticeShown = false;
	}

	private static void Suspend(ITtsProvider provider, TtsException problem)
	{
		SuspendedUntil[provider.Kind] = DateTime.UtcNow + SuspensionTime;
		GameNotices.Raise($"{provider.Name} ist nicht verfügbar. Ersatzstimme wird genutzt. ({problem.Message})");
	}

	// ----- Windows system voices (also the fallback when a neural voice is not available) -----

	public static IReadOnlyList<VoiceInfo> GetSystemVoices()
	{
		IReadOnlyList<VoiceInfo> voices = GamePlatform.Speech.GetSystemVoices();

		return voices
			.OrderByDescending(voice => voice.Language.StartsWith("de", StringComparison.OrdinalIgnoreCase))
			.ThenBy(voice => voice.Name)
			.ToList();
	}

	public static string SlotFor(string characterName) =>
		Array.IndexOf(LauncherConfig.VoiceSlots, characterName) >= 0 ? characterName : LauncherConfig.DefaultVoiceSlot;

	// Stage directions like "(seufzt)" or "*seufzt*" are not meant to be read aloud.
	public static string CleanForSpeech(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return "";

		return Whitespace.Replace(StageDirections.Replace(text, " "), " ").Trim();
	}

	// ----- Preparing and playing -----

	/// <summary>
	/// Makes the audio for a line (from the cache when possible). Returns null when speech is off or nothing could be made;
	/// the reason is in the live log. Never throws.
	/// </summary>
	public static async Task<TtsClip> PrepareAsync(string characterName, string text, bool force = false)
	{
		if (!force && !LauncherConfig.TtsEnabled)
			return null;

		string spoken = CleanForSpeech(text);
		if (spoken.Length == 0)
			return null;

		string slot = SlotFor(characterName);
		TtsProviderKind kind = LauncherConfig.TtsProvider;

		// Order: the chosen voice, then Piper (offline), then the Windows voice.
		TtsProviderKind[] candidates = kind == TtsProviderKind.System ? Array.Empty<TtsProviderKind>()
			: kind == TtsProviderKind.Piper ? new[] { TtsProviderKind.Piper }
			: new[] { kind, TtsProviderKind.Piper };
		foreach (TtsProviderKind candidate in candidates)
		{
			if (IsSuspended(candidate))
				continue;
			TtsClip clip = await TrySynthesizeAsync(ProviderFor(candidate), characterName, slot, spoken);
			if (clip != null)
				return clip;
		}

		return SystemClip(slot, spoken, kind == TtsProviderKind.System ? null : $"{ProviderFor(kind)?.Name} nicht verfügbar, Ersatzstimme eingesprungen");
	}

	public static async void Speak(string characterName, string text, bool force = false)
	{
		TtsClip clip = await PrepareAsync(characterName, text, force);
		if (clip != null)
			Play(clip);
	}

	public static void Play(TtsClip clip)
	{
		Stop();
		if (clip == null)
			return;

		double volume = LauncherConfig.TtsVolume / 100.0 * GameSettings.MasterVolume;
		GamePlatform.Speech.Play(clip, volume, LauncherConfig.TtsRate);
	}

	public static void Stop() => GamePlatform.Speech.Stop();

	public static bool IsSpeaking => GamePlatform.Speech.IsSpeaking;

	/// <summary>True while an audio clip or the Windows voice is speaking (used by the VoiceQueue).</summary>
	public static bool IsSpeakingAny => GamePlatform.Speech.IsSpeaking;

	// ----- Cache -----

	public static string CacheDirectory => GamePlatform.Host.GlobalizePath("user://tts_cache");

	public static (int Files, long Bytes) CacheStats()
	{
		if (!Directory.Exists(CacheDirectory))
			return (0, 0);

		var files = new DirectoryInfo(CacheDirectory).GetFiles("*.wav");
		return (files.Length, files.Sum(file => file.Length));
	}

	public static void ClearCache()
	{
		if (!Directory.Exists(CacheDirectory))
			return;

		foreach (string file in Directory.GetFiles(CacheDirectory, "*.wav"))
		{
			try { File.Delete(file); } catch (Exception) { /* in use or already gone */ }
		}
	}

	// ----- Internals -----

	private static async Task<TtsClip> TrySynthesizeAsync(ITtsProvider provider, string characterName, string slot, string spoken)
	{
		if (!provider.IsReady(out string problem))
		{
			// Said once per provider, not on every line.
			if (NotReadyLogged.Add(provider.Kind))
				LlmLog.Add(LogName, LlmLogKind.Fehler, $"{provider.Name}: {problem}");
			return null;
		}
		NotReadyLogged.Remove(provider.Kind);

		var request = new TtsRequest(characterName, slot, spoken, LauncherConfig.GetVoice(provider.Kind, slot), LauncherConfig.TtsRate);
		string cachePath = Path.Combine(CacheDirectory, Hash(provider.CacheKey(request)) + ".wav");

		try
		{
			byte[] wav;
			string source;
			var watch = System.Diagnostics.Stopwatch.StartNew();

			if (File.Exists(cachePath))
			{
				wav = await File.ReadAllBytesAsync(cachePath);
				source = "Cache";
			}
			else
			{
				LlmLog.Add(LogName, LlmLogKind.Anfrage, $"{provider.Name} · {slot} · „{Shorten(spoken)}“");
				wav = await provider.SynthesizeAsync(request);
				source = provider.Name;

				Directory.CreateDirectory(CacheDirectory);
				await File.WriteAllBytesAsync(cachePath, wav);
			}

			double seconds = WavFile.DurationSeconds(wav);
			if (seconds <= 0)
				throw new TtsException("Audiodaten konnten nicht gelesen werden");

			LlmLog.Add(LogName, LlmLogKind.Antwort, $"{source}: {seconds:0.0} s Audio", watch.ElapsedMilliseconds);
			return new TtsClip(spoken, wav, seconds, null, source);
		}
		catch (TtsException ex)
		{
			LlmLog.Add(LogName, LlmLogKind.Fehler, ex.Message);
			if (ex.Permanent)
				Suspend(provider, ex);
		}
		catch (Exception ex)
		{
			LlmLog.Add(LogName, LlmLogKind.Fehler, $"{provider.Name}: unerwarteter Fehler: {ex.Message}");
			TryDelete(cachePath);
		}

		return null;
	}

	private static TtsClip SystemClip(string slot, string spoken, string fallbackNote)
	{
		IReadOnlyList<VoiceInfo> voices = GetSystemVoices();
		if (voices.Count == 0)
		{
			// Said once, not on every line: nothing can speak at all.
			if (!_noVoiceNoticeShown)
			{
				_noVoiceNoticeShown = true;
				LlmLog.Add(LogName, LlmLogKind.Fehler, "Keine Windows-Stimme verfügbar.");
				GameNotices.Raise("Keine Stimme verfügbar: Voice-Paket laden (python Tools/get_voices.py), Windows-Stimme installieren oder einen anderen Anbieter wählen. Der Text läuft ohne Ton weiter.");
			}
			return null;
		}

		string configured = LauncherConfig.GetVoice(TtsProviderKind.System, slot);
		string voiceId = voices.Any(voice => voice.Id == configured) ? configured : voices[0].Id;

		if (fallbackNote != null)
			LlmLog.Add(LogName, LlmLogKind.Info, fallbackNote);

		// The system voice has no length we could read; estimate it so the text can still type along.
		double seconds = Math.Max(1.0, spoken.Length / (14.0 * LauncherConfig.TtsRate));
		return new TtsClip(spoken, null, seconds, voiceId, "Windows");
	}

	private static void TryDelete(string path)
	{
		try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { /* ignore */ }
	}

	private static string Hash(string text) =>
		Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();

	private static string Shorten(string text) => text.Length > 60 ? text[..60] + "…" : text;
}
