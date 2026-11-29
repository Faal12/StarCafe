using System;

namespace StarCafe.Core.Platform;

/// <summary>Reads typed, range-checked values from a settings file.</summary>
public static class ConfigIo
{
	public static ISettingsDocument LoadOrEmpty(string path) => GamePlatform.Settings.Open(path);

	public static T ReadEnum<T>(ISettingsDocument config, string section, string key, T fallback) where T : struct, Enum
	{
		int raw = config.GetInt(section, key, Convert.ToInt32(fallback));
		return Enum.IsDefined(typeof(T), raw) ? (T)Enum.ToObject(typeof(T), raw) : fallback;
	}

	public static int ReadInt(ISettingsDocument config, string section, string key, int fallback, int min, int max) =>
		Math.Clamp(config.GetInt(section, key, fallback), min, max);

	public static double ReadDouble(ISettingsDocument config, string section, string key, double fallback, double min, double max) =>
		Math.Clamp(config.GetDouble(section, key, fallback), min, max);

	public static bool ReadBool(ISettingsDocument config, string section, string key, bool fallback) =>
		config.GetBool(section, key, fallback);

	public static string ReadString(ISettingsDocument config, string section, string key, string fallback) =>
		config.GetString(section, key, fallback);
}
