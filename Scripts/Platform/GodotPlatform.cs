using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

/// <summary>
/// The Godot side of the backend interfaces (see Backend/StarCafe.Core/Platform/IPlatform.cs):
/// files, random numbers, log, environment, settings files and window/audio control.
/// Installed once when the game assembly loads, before any backend code runs.
/// </summary>
public sealed class GodotPlatform : IPlatform
{
	// Runs when the game assembly loads, before the engine bindings are ready:
	// only create plain C# objects here, never Godot objects.
	[ModuleInitializer]
	internal static void Install()
	{
		GamePlatform.Install(new GodotPlatform());

		// Frontend parts the backend calls through events and registries.
		// Only plain subscriptions here: the engine is not ready yet, and touching a game service (anything that reads
		// data files) would crash the exported game at start-up. The exported build is the test for this.
		StarCafeGame.RegisterTask("generator", () => new GeneratorTask());
		StarCafeGame.TaskOutcomeReached += EventPanel.ShowAftermath;
		StarCafeGame.BrawlRequested += BrawlLauncher.OnRequested;
		StarCafeGame.Notice += text => InventoryHud.Toast(text, new Color(0.55f, 0.7f, 1f));
	}

	public IFileStore Files { get; } = new GodotFiles();

	public IRandom Random { get; } = new GodotRandom();

	public ILogSink Log { get; } = new GodotLog();

	public IEnvironment Environment { get; } = new GodotEnvironment();

	public ISettingsStore Settings { get; } = new GodotSettings();

	public IHost Host { get; } = new GodotHost();

	public ISpeechOutput Speech { get; } = new GodotSpeech();

	private sealed class GodotFiles : IFileStore
	{
		public bool Exists(string path) => FileAccess.FileExists(path);

		public string ReadText(string path) => FileAccess.FileExists(path) ? FileAccess.GetFileAsString(path) : null;

		public bool WriteText(string path, string text, out string error)
		{
			using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
			if (file == null)
			{
				error = FileAccess.GetOpenError().ToString();
				return false;
			}
			file.StoreString(text);
			error = null;
			return true;
		}

		public IReadOnlyList<string> ListFiles(string folder)
		{
			using DirAccess dir = DirAccess.Open(folder);
			return dir == null ? new List<string>() : new List<string>(dir.GetFiles());
		}

		public bool FolderExists(string folder)
		{
			using DirAccess dir = DirAccess.Open(folder);
			return dir != null;
		}
	}

	private sealed class GodotRandom : IRandom
	{
		// Created on first use: the platform is installed while the engine is still starting up.
		private RandomNumberGenerator _rngInstance;

		private RandomNumberGenerator _rng => _rngInstance ??= CreateRng();

		private static RandomNumberGenerator CreateRng()
		{
			RandomNumberGenerator rng = new RandomNumberGenerator();
			rng.Randomize();
			return rng;
		}

		public double NextDouble() => _rng.Randf();

		public int Range(int min, int max) => _rng.RandiRange(min, max);
	}

	private sealed class GodotLog : ILogSink
	{
		public void Info(string message) => GD.Print(message);

		public void Warn(string message) => GD.PushWarning(message);

		public void Error(string message) => GD.PrintErr(message);
	}

	private sealed class GodotEnvironment : IEnvironment
	{
		public string Get(string name) => OS.GetEnvironment(name) ?? "";
	}

	private sealed class GodotSettings : ISettingsStore
	{
		public ISettingsDocument Open(string path)
		{
			ConfigFile config = new ConfigFile();
			config.Load(path);
			return new Document(config, path);
		}

		private sealed class Document : ISettingsDocument
		{
			private readonly ConfigFile _config;
			private readonly string _path;

			public Document(ConfigFile config, string path)
			{
				_config = config;
				_path = path;
			}

			public bool GetBool(string section, string key, bool fallback) => _config.GetValue(section, key, fallback).AsBool();

			public int GetInt(string section, string key, int fallback) => _config.GetValue(section, key, fallback).AsInt32();

			public double GetDouble(string section, string key, double fallback) => _config.GetValue(section, key, fallback).AsDouble();

			public string GetString(string section, string key, string fallback) => _config.GetValue(section, key, fallback).AsString();

			public void Set(string section, string key, bool value) => _config.SetValue(section, key, value);

			public void Set(string section, string key, int value) => _config.SetValue(section, key, value);

			public void Set(string section, string key, double value) => _config.SetValue(section, key, value);

			public void Set(string section, string key, string value) => _config.SetValue(section, key, value);

			public bool Save(out string error)
			{
				Error result = _config.Save(_path);
				error = result == Godot.Error.Ok ? null : result.ToString();
				return result == Godot.Error.Ok;
			}
		}
	}

	private sealed class GodotHost : IHost
	{
		public void ApplyAudioAndDisplay(double masterVolume, bool fullscreen)
		{
			int bus = AudioServer.GetBusIndex("Master");
			if (bus >= 0)
			{
				AudioServer.SetBusMute(bus, masterVolume <= 0.001);
				AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb((float)System.Math.Max(masterVolume, 0.001)));
			}

			// Only touch the window mode when it differs, so a maximized window is not reset on every call.
			DisplayServer.WindowMode mode = DisplayServer.WindowGetMode();
			bool isFullscreen = mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen;
			if (isFullscreen != fullscreen)
				DisplayServer.WindowSetMode(fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
		}

		public bool AssetExists(string path) => ResourceLoader.Exists(path);

		public IPersona LoadPersona(string path) => GD.Load<NpcPersona>(path);

		public string GlobalizePath(string path) => ProjectSettings.GlobalizePath(path);

		public string ExecutableFolder => OS.GetExecutablePath().GetBaseDir();

		public bool PlayerInTavern => DeckManager.InTavern;
	}

	private sealed class GodotSpeech : ISpeechOutput
	{
		private AudioStreamPlayer _player;

		public bool IsSpeaking
		{
			get
			{
				if (_player != null && GodotObject.IsInstanceValid(_player) && _player.Playing)
					return true;
				try
				{
					return DisplayServer.TtsIsSpeaking();
				}
				catch (System.Exception)
				{
					return false;
				}
			}
		}

		public void Play(TtsClip clip, double volume, double rate)
		{
			float volumeF = (float)volume;
			if (clip.Wav != null)
			{
				AudioStreamWav stream = AudioStreamWav.LoadFromBuffer(clip.Wav);
				AudioStreamPlayer player = EnsurePlayer();
				if (stream == null || player == null)
					return;

				player.Stream = stream;
				player.VolumeDb = volumeF <= 0.001f ? -80f : Mathf.LinearToDb(volumeF);
				player.Play();
				return;
			}

			try
			{
				DisplayServer.TtsSpeak(clip.Text, clip.SystemVoiceId ?? "", Mathf.Clamp(Mathf.RoundToInt(volumeF * 100f), 0, 100),
					1.0f, (float)rate, 0, true);
			}
			catch (System.Exception ex)
			{
				GD.PrintErr($"Sprachausgabe fehlgeschlagen: {ex.Message}");
			}
		}

		public void Stop()
		{
			if (_player != null && GodotObject.IsInstanceValid(_player))
				_player.Stop();

			try
			{
				DisplayServer.TtsStop();
			}
			catch (System.Exception)
			{
				// Nothing to stop on platforms without speech support.
			}
		}

		public IReadOnlyList<VoiceInfo> GetSystemVoices()
		{
			var voices = new List<VoiceInfo>();
			try
			{
				foreach (Godot.Collections.Dictionary entry in DisplayServer.TtsGetVoices())
					voices.Add(new VoiceInfo(entry["id"].AsString(), entry["name"].AsString(), entry["language"].AsString()));
			}
			catch (System.Exception ex)
			{
				GD.PrintErr($"Sprachausgabe: Systemstimmen konnten nicht gelesen werden: {ex.Message}");
			}
			return voices;
		}

		private AudioStreamPlayer EnsurePlayer()
		{
			if (_player != null && GodotObject.IsInstanceValid(_player))
				return _player;

			if (Engine.GetMainLoop() is not SceneTree tree)
				return null;

			// Events pause the game while they are open; voices must keep playing.
			_player = new AudioStreamPlayer { Name = "TtsPlayer", ProcessMode = Node.ProcessModeEnum.Always };
			tree.Root.AddChild(_player);
			return _player;
		}
	}
}
