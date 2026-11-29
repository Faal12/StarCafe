using System;
using System.Collections.Generic;

namespace StarCafe.Core.Platform;

/// <summary>
/// Everything the backend needs from the outside world. The Godot project implements it
/// (Scripts/Platform/GodotPlatform.cs); tests use <see cref="InMemoryPlatform"/>.
/// Paths use the Godot style: "res://..." for read-only game data, "user://..." for writable files.
/// </summary>
public interface IPlatform
{
	IFileStore Files { get; }

	IRandom Random { get; }

	ILogSink Log { get; }

	IEnvironment Environment { get; }

	ISettingsStore Settings { get; }

	IHost Host { get; }

	ISpeechOutput Speech { get; }
}

public interface IFileStore
{
	bool Exists(string path);

	/// <summary>Whole text file, or null if it is missing or unreadable.</summary>
	string ReadText(string path);

	/// <summary>Writes (and replaces) a text file. On failure <paramref name="error"/> says why.</summary>
	bool WriteText(string path, string text, out string error);

	/// <summary>File names (not paths) in a folder; empty if the folder does not exist.</summary>
	IReadOnlyList<string> ListFiles(string folder);

	bool FolderExists(string folder);
}

public interface IRandom
{
	/// <summary>Uniform value in [0, 1).</summary>
	double NextDouble();

	/// <summary>Uniform integer in [min, max] (both inclusive).</summary>
	int Range(int min, int max);
}

public interface ILogSink
{
	void Info(string message);

	void Warn(string message);

	void Error(string message);
}

public interface IEnvironment
{
	/// <summary>Value of an environment variable, or an empty string.</summary>
	string Get(string name);
}

/// <summary>Key/value files like user://settings.cfg, grouped in sections.</summary>
public interface ISettingsStore
{
	ISettingsDocument Open(string path);
}

public interface ISettingsDocument
{
	bool GetBool(string section, string key, bool fallback);

	int GetInt(string section, string key, int fallback);

	double GetDouble(string section, string key, double fallback);

	string GetString(string section, string key, string fallback);

	void Set(string section, string key, bool value);

	void Set(string section, string key, int value);

	void Set(string section, string key, double value);

	void Set(string section, string key, string value);

	/// <summary>Writes the file. On failure <paramref name="error"/> says why.</summary>
	bool Save(out string error);
}

/// <summary>Things only the running game window can do or know.</summary>
public interface IHost
{
	/// <summary>Applies master volume and fullscreen to the engine.</summary>
	void ApplyAudioAndDisplay(double masterVolume, bool fullscreen);

	/// <summary>True if an image or other game asset exists (used to warn about missing event pictures).</summary>
	bool AssetExists(string path);

	/// <summary>The character sheet for a persona resource, or null.</summary>
	IPersona LoadPersona(string path);

	/// <summary>Real file system path of a "res://" or "user://" path.</summary>
	string GlobalizePath(string path);

	/// <summary>Folder of the running game (where a "voices" folder may sit next to the exe).</summary>
	string ExecutableFolder { get; }

	/// <summary>True while the player is in the tavern hall (not on another deck, not in the lift). Brawls only happen there.</summary>
	bool PlayerInTavern { get; }
}

/// <summary>Plays speech. The backend makes the audio, the frontend plays it.</summary>
public interface ISpeechOutput
{
	/// <summary>Plays the clip (WAV bytes, or the Windows voice when the clip has none). Volume 0..1, rate 0.5..2.</summary>
	void Play(TtsClip clip, double volume, double rate);

	void Stop();

	bool IsSpeaking { get; }

	/// <summary>Voices installed in the operating system.</summary>
	IReadOnlyList<VoiceInfo> GetSystemVoices();
}

/// <summary>Personality and facial expressions of a speaking character. The portraits themselves stay in the frontend.</summary>
public interface IPersona
{
	string DisplayName { get; }

	string SystemPrompt { get; }

	bool HasEmotions { get; }

	IReadOnlyCollection<string> EmotionNames { get; }

	bool HasEmotion(string name);
}
