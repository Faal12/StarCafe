using System;
using System.Collections.Generic;
using System.Linq;

namespace StarCafe.Core.Platform;

/// <summary>Platform without any engine: files live in memory, the log is collected. For tests and tools.</summary>
public sealed class InMemoryPlatform : IPlatform
{
	public InMemoryPlatform(int? seed = null)
	{
		Store = new MemoryFiles();
		Random = new SystemRandom(seed);
		Messages = new MemoryLog();
		Variables = new MemoryEnvironment();
		Settings = new MemorySettings();
		Host = new NullHost();
		Speech = new NullSpeech();
	}

	public MemoryFiles Store { get; }

	public MemoryLog Messages { get; }

	public MemoryEnvironment Variables { get; }

	public IFileStore Files => Store;

	public IRandom Random { get; }

	public ILogSink Log => Messages;

	public IEnvironment Environment => Variables;

	public ISettingsStore Settings { get; }

	public IHost Host { get; }

	public ISpeechOutput Speech { get; }

	public sealed class MemoryFiles : IFileStore
	{
		public Dictionary<string, string> Texts { get; } = new Dictionary<string, string>();

		public bool Exists(string path) => Texts.ContainsKey(path);

		public string ReadText(string path) => Texts.TryGetValue(path, out string text) ? text : null;

		public bool WriteText(string path, string text, out string error)
		{
			Texts[path] = text;
			error = null;
			return true;
		}

		public IReadOnlyList<string> ListFiles(string folder)
		{
			string prefix = folder.TrimEnd('/') + "/";
			return Texts.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && k.IndexOf('/', prefix.Length) < 0)
				.Select(k => k.Substring(prefix.Length)).OrderBy(k => k, StringComparer.Ordinal).ToList();
		}

		public bool FolderExists(string folder)
		{
			string prefix = folder.TrimEnd('/') + "/";
			return Texts.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
		}
	}

	public sealed class SystemRandom : IRandom
	{
		private readonly Random _random;

		public SystemRandom(int? seed) => _random = seed.HasValue ? new Random(seed.Value) : new Random();

		public double NextDouble() => _random.NextDouble();

		public int Range(int min, int max) => _random.Next(min, max + 1);
	}

	public sealed class MemoryLog : ILogSink
	{
		public List<string> Lines { get; } = new List<string>();

		public void Info(string message) => Lines.Add("INFO " + message);

		public void Warn(string message) => Lines.Add("WARN " + message);

		public void Error(string message) => Lines.Add("ERROR " + message);
	}

	public sealed class MemoryEnvironment : IEnvironment
	{
		public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();

		public string Get(string name) => Values.TryGetValue(name, out string value) ? value : "";
	}

	public sealed class MemorySettings : ISettingsStore
	{
		private readonly Dictionary<string, Dictionary<string, object>> _files = new Dictionary<string, Dictionary<string, object>>();

		public ISettingsDocument Open(string path)
		{
			if (!_files.TryGetValue(path, out Dictionary<string, object> values))
			{
				_files[path] = values = new Dictionary<string, object>();
			}
			return new Document(values);
		}

		private sealed class Document : ISettingsDocument
		{
			private readonly Dictionary<string, object> _values;

			public Document(Dictionary<string, object> values) => _values = values;

			private static string Key(string section, string key) => section + "/" + key;

			private T Get<T>(string section, string key, T fallback) => _values.TryGetValue(Key(section, key), out object v) && v is T t ? t : fallback;

			public bool GetBool(string section, string key, bool fallback) => Get(section, key, fallback);

			public int GetInt(string section, string key, int fallback) => Get(section, key, fallback);

			public double GetDouble(string section, string key, double fallback) => Get(section, key, fallback);

			public string GetString(string section, string key, string fallback) => Get(section, key, fallback);

			public void Set(string section, string key, bool value) => _values[Key(section, key)] = value;

			public void Set(string section, string key, int value) => _values[Key(section, key)] = value;

			public void Set(string section, string key, double value) => _values[Key(section, key)] = value;

			public void Set(string section, string key, string value) => _values[Key(section, key)] = value;

			public bool Save(out string error)
			{
				error = null;
				return true;
			}
		}
	}

	/// <summary>Whether the pretend player is in the tavern hall (tests switch this).</summary>
	public bool PlayerInTavern
	{
		get => ((NullHost)Host).PlayerInTavern;
		set => ((NullHost)Host).PlayerInTavern = value;
	}

	private sealed class NullHost : IHost
	{
		public void ApplyAudioAndDisplay(double masterVolume, bool fullscreen)
		{
		}

		public bool AssetExists(string path) => true;

		public IPersona LoadPersona(string path) => null;

		public string GlobalizePath(string path) => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "starcafe", path.Replace("://", "_"));

		public string ExecutableFolder => AppContext.BaseDirectory;

		public bool PlayerInTavern { get; set; } = true;
	}

	private sealed class NullSpeech : ISpeechOutput
	{
		public void Play(TtsClip clip, double volume, double rate)
		{
		}

		public void Stop()
		{
		}

		public bool IsSpeaking => false;

		public IReadOnlyList<VoiceInfo> GetSystemVoices() => new List<VoiceInfo>();
	}
}
