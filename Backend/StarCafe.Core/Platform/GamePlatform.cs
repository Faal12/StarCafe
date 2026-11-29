using System;

namespace StarCafe.Core.Platform;

/// <summary>
/// Holds the platform the backend runs on. The Godot project installs its own at start-up;
/// without one, an in-memory platform is used, so the backend also works in tests.
/// </summary>
public static class GamePlatform
{
	private static IPlatform _current;

	public static IPlatform Current => _current ??= new InMemoryPlatform();

	public static void Install(IPlatform platform)
	{
		_current = platform ?? throw new ArgumentNullException(nameof(platform));
	}

	public static IFileStore Files => Current.Files;

	public static IRandom Random => Current.Random;

	public static ILogSink Log => Current.Log;

	public static IEnvironment Environment => Current.Environment;

	public static ISettingsStore Settings => Current.Settings;

	public static IHost Host => Current.Host;

	public static ISpeechOutput Speech => Current.Speech;
}
