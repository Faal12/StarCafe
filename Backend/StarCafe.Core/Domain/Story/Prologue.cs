using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace StarCafe.Core.Domain.Session;

/// <summary>What a step of the prologue does (Data/Story/prolog.json → "kind").</summary>
public enum PrologueStepKind
{
	/// <summary>Change the picture ("scene": planet, rolle_zu, rolle_auf, brief, siegel, sterne, thessk, zubehoer, stumm, schiff, schwarz).</summary>
	Scene,

	/// <summary>A spoken line with subtitle.</summary>
	Line,

	/// <summary>A paragraph of the letter: written onto the hologram and read aloud.</summary>
	Letter,

	/// <summary>The data chip asks who the letter is for; the player types the hero's name.</summary>
	AskName,

	/// <summary>A text card with a title (a scene told, not shown).</summary>
	Card,

	/// <summary>Haggling for Floki on Thessk (Data/Story/handel.json); the price left decides the start credits.</summary>
	Haggle
}

/// <summary>One step of the prologue. Texts may contain {name}, which becomes the hero's name.</summary>
public sealed class PrologueStep
{
	public string Kind { get; set; }
	public string Scene { get; set; }
	public string Speaker { get; set; }
	public string Title { get; set; }
	public string Text { get; set; }

	/// <summary>
	/// How the speaker looks or where the voice comes from: the dealer's face (neutral, gierig, genervt); for Floki
	/// "kiste" (speaks aloud in the scene on Thessk, everyone hears him) or "headset" (only the hero hears him).
	/// Empty = narrator.
	/// </summary>
	public string Mood { get; set; }

	[JsonIgnore]
	public PrologueStepKind Type => Prologue.KindOf(Kind) ?? PrologueStepKind.Line;

	/// <summary>True if the text needs the hero's name.</summary>
	[JsonIgnore]
	public bool UsesName => (Text ?? "").Contains(Prologue.NameToken) || (Title ?? "").Contains(Prologue.NameToken);

	public string TextWith(string name) => Prologue.Fill(Text, name);

	public string TitleWith(string name) => Prologue.Fill(Title, name);
}

/// <summary>
/// The prologue at the start of a new game (Data/Story/prolog.json): the home planet, the letter as a hologram,
/// the hero's name, a few told scenes. The frontend shows and voices the steps; the script and the name rules live here.
/// </summary>
internal static class Prologue
{
	public const string DataPath = "res://Data/Story/prolog.json";

	public const string NameToken = "{name}";

	/// <summary>Pictures the frontend knows.</summary>
	public static readonly string[] Scenes = { "planet", "rolle_zu", "rolle_auf", "brief", "siegel", "sterne", "thessk", "zubehoer", "stumm", "schiff", "schwarz" };

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	private static List<PrologueStep> _steps;

	private static List<string> _problems;

	public static IReadOnlyList<PrologueStep> Steps
	{
		get
		{
			Ensure();
			return _steps;
		}
	}

	/// <summary>What is wrong with the file (empty when all is fine). Broken steps are left out.</summary>
	public static IReadOnlyList<string> Problems
	{
		get
		{
			Ensure();
			return _problems;
		}
	}

	public static PrologueStepKind? KindOf(string kind) => (kind ?? "").Trim().ToLowerInvariant() switch
	{
		"szene" => PrologueStepKind.Scene,
		"zeile" => PrologueStepKind.Line,
		"brief" => PrologueStepKind.Letter,
		"name" => PrologueStepKind.AskName,
		"karte" => PrologueStepKind.Card,
		"handel" => PrologueStepKind.Haggle,
		_ => null
	};

	public static string Fill(string text, string name) =>
		(text ?? "").Replace(NameToken, string.IsNullOrWhiteSpace(name) ? HeroName.Fallback : name);

	/// <summary>Loads the file again (tests, or after editing it).</summary>
	public static void Reload()
	{
		_steps = null;
		_problems = null;
		Ensure();
	}

	private static void Ensure()
	{
		if (_steps != null)
		{
			return;
		}
		_problems = new List<string>();
		_steps = new List<PrologueStep>();
		string text = GamePlatform.Files.ReadText(DataPath);
		if (text == null)
		{
			_problems.Add("Datei fehlt: " + DataPath);
			return;
		}
		List<PrologueStep> raw;
		try
		{
			raw = JsonSerializer.Deserialize<PrologueFile>(text, Options)?.Steps ?? new List<PrologueStep>();
		}
		catch (JsonException ex)
		{
			_problems.Add($"JSON-Fehler in {DataPath}: {ex.Message}");
			return;
		}
		bool nameAsked = false;
		for (int i = 0; i < raw.Count; i++)
		{
			PrologueStep step = raw[i];
			string where = $"Schritt {i + 1}";
			string problem = Check(step, nameAsked);
			if (problem != null)
			{
				_problems.Add($"{where}: {problem} – übersprungen.");
				continue;
			}
			if (step.Type == PrologueStepKind.AskName)
			{
				if (nameAsked)
				{
					_problems.Add($"{where}: Der Name wird nur einmal gefragt – übersprungen.");
					continue;
				}
				nameAsked = true;
			}
			if (step.Type == PrologueStepKind.Haggle && _steps.Any(s => s.Type == PrologueStepKind.Haggle))
			{
				_problems.Add($"{where}: Um Floki wird nur einmal gehandelt – übersprungen.");
				continue;
			}
			_steps.Add(step);
		}
		if (!nameAsked)
		{
			_problems.Add("Im Prolog fehlt der Schritt \"name\": Der Held hätte keinen Namen.");
		}
		foreach (string problem in _problems)
		{
			GamePlatform.Log.Warn("Prolog: " + problem);
		}
	}

	private static string Check(PrologueStep step, bool nameAsked)
	{
		if (step == null)
		{
			return "leer";
		}
		PrologueStepKind? kind = KindOf(step.Kind);
		if (kind == null)
		{
			return $"unbekannte Art \"{step.Kind}\" (szene, zeile, brief, name, karte, handel)";
		}
		switch (kind.Value)
		{
			case PrologueStepKind.Scene:
				if (!Scenes.Contains(step.Scene))
				{
					return $"unbekanntes Bild \"{step.Scene}\" ({string.Join(", ", Scenes)})";
				}
				break;
			case PrologueStepKind.Line:
			case PrologueStepKind.Letter:
			case PrologueStepKind.Card:
				if (string.IsNullOrWhiteSpace(step.Text))
				{
					return "ohne Text";
				}
				if (kind != PrologueStepKind.Letter && string.IsNullOrWhiteSpace(step.Speaker))
				{
					return "ohne Sprecher";
				}
				if (kind == PrologueStepKind.Card && string.IsNullOrWhiteSpace(step.Title))
				{
					return "Karte ohne Titel";
				}
				if (step.UsesName && !nameAsked)
				{
					return "braucht {name}, aber der Name wird erst später gefragt";
				}
				break;
		}
		return null;
	}

	private sealed class PrologueFile
	{
		public List<PrologueStep> Steps { get; set; }
	}
}

/// <summary>The hero's name: typed by the player when the letter arrives, kept in the save.</summary>
internal static class HeroName
{
	public const int MaxLength = 20;

	public const int MinLength = 2;

	/// <summary>Used where a name is needed but none was given (old saves, replaying the intro).</summary>
	public const string Fallback = "Chef";

	private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);

	/// <summary>The hero's name, empty until the player typed it.</summary>
	public static string Current { get; private set; } = "";

	public static bool HasName => Current.Length > 0;

	/// <summary>Cleans the input (spaces) and checks it. On success <paramref name="name"/> is what will be used.</summary>
	public static bool TryNormalize(string input, out string name, out string problem)
	{
		name = Spaces.Replace(input ?? "", " ").Trim();
		problem = null;
		if (name.Length == 0)
		{
			problem = "Bitte einen Namen eingeben.";
		}
		else if (name.Length < MinLength)
		{
			problem = $"Der Name ist zu kurz (mindestens {MinLength} Zeichen).";
		}
		else if (name.Length > MaxLength)
		{
			problem = $"Der Name ist zu lang (höchstens {MaxLength} Zeichen).";
		}
		else if (!char.IsLetter(name[0]))
		{
			problem = "Der Name muss mit einem Buchstaben beginnen.";
		}
		else if (name.Any(c => !char.IsLetter(c) && c != ' ' && c != '-' && c != '\''))
		{
			problem = "Nur Buchstaben, Leerzeichen, Bindestrich und Apostroph.";
		}
		if (problem != null)
		{
			return false;
		}
		// "renat" → "Renat": names start with a capital letter (the rest stays as typed).
		name = string.Join(" ", name.Split(' ').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
		return true;
	}

	public static bool TrySet(string input, out string problem)
	{
		if (!TryNormalize(input, out string name, out problem))
		{
			return false;
		}
		Current = name;
		return true;
	}

	public static void Reset() => Current = "";

	/// <summary>From a save; a missing or broken name stays empty (the game then says "Chef").</summary>
	public static void Import(string saved) => Current = TryNormalize(saved, out string name, out _) ? name : "";
}
