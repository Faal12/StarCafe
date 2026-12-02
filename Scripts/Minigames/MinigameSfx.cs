using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Sounds of the generator mini-games from <c>res://Assets/Audio/Minigames/</c> (see the README there).
/// <see cref="Play"/> picks a random variant (<c>rotate</c>, <c>rotate2</c> …), <see cref="Loop"/> starts a looping player.
/// A missing file is silent.
/// </summary>
public static class MinigameSfx
{
	private const string Folder = "res://Assets/Audio/Minigames/";

	private static readonly Dictionary<string, List<AudioStream>> Files = new();

	private static readonly Random Chooser = new Random();

	private static List<AudioStream> Variants(string name)
	{
		if (Files.TryGetValue(name, out List<AudioStream> known))
		{
			return known;
		}
		List<AudioStream> found = new();
		for (int n = 0; n <= 9; n++)
		{
			string path = Folder + (n == 0 ? name : name + n) + ".ogg";
			if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is AudioStream stream)
			{
				found.Add(stream);
			}
		}
		Files[name] = found;
		return found;
	}

	/// <summary>Plays one sound on a temporary player under <paramref name="host"/> (volume 0..1, slight random pitch).</summary>
	public static void Play(Node host, string name, float volume = 1f, float pitch = 1f)
	{
		List<AudioStream> variants = Variants(name);
		if (variants.Count == 0 || host == null || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree())
		{
			return;
		}
		AudioStreamPlayer player = new AudioStreamPlayer
		{
			Stream = variants[Chooser.Next(variants.Count)],
			VolumeDb = Mathf.LinearToDb(Mathf.Clamp(volume, 0.01f, 1f) * 0.6f),
			PitchScale = pitch * (0.95f + (float)Chooser.NextDouble() * 0.1f),
			ProcessMode = Node.ProcessModeEnum.Always,
		};
		host.AddChild(player);
		player.Finished += player.QueueFree;
		player.Play();
	}

	/// <summary>A looping player under <paramref name="host"/>, already playing at <paramref name="volume"/> (null if the file is missing).</summary>
	public static AudioStreamPlayer Loop(Node host, string name, float volume)
	{
		List<AudioStream> variants = Variants(name);
		if (variants.Count == 0 || host == null)
		{
			return null;
		}
		AudioStream stream = (AudioStream)variants[0].Duplicate();
		if (stream is AudioStreamOggVorbis ogg)
		{
			ogg.Loop = true;
		}
		AudioStreamPlayer player = new AudioStreamPlayer { Stream = stream, ProcessMode = Node.ProcessModeEnum.Always };
		host.AddChild(player);
		SetVolume(player, volume);
		player.Play();
		return player;
	}

	/// <summary>Sets a loop's volume (0 = silent, the player keeps running so it can fade back in).</summary>
	public static void SetVolume(AudioStreamPlayer player, float volume)
	{
		if (player != null)
		{
			player.VolumeDb = volume <= 0.001f ? -80f : Mathf.LinearToDb(Mathf.Clamp(volume, 0f, 1f) * 0.6f);
		}
	}
}
