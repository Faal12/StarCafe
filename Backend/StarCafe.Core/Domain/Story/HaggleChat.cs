using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace StarCafe.Core.Domain.Session;

/// <summary>What Schnorr answered to one message of the player.</summary>
public sealed record HaggleChatTurn(
	string DealerLine,
	string DealerMood,
	string FlokiLine,
	int PriceBefore,
	int PriceAfter,
	bool Deal,
	bool Done,
	string Notice)
{
	public int Change => PriceAfter - PriceBefore;
}

/// <summary>
/// Haggling for Floki as a real conversation: the player types, the AI plays Schnorr (prompt: Data/Story/schnorr_prompt.txt)
/// and decides the price and when it is a deal. The rules stay in the backend: the price never goes below the floor,
/// never above what the hero can pay, moves at most <see cref="MaxStep"/> per answer, and after <see cref="MaxTurns"/>
/// messages the last offer stands. If the AI cannot be reached, <see cref="Failed"/> is set and the game falls back to
/// the haggling with buttons (<see cref="Haggle"/>).
/// </summary>
public sealed class HaggleChat
{
	/// <summary>The dealer's prompt, one line per array entry (JSON, so Godot exports it with the game).</summary>
	public const string PromptPath = "res://Data/Story/schnorr.json";

	private const string FallbackPrompt = "Du bist Schnorr, ein Quirr-Händler auf Thessk und verkaufst {name} den Rechenkern Floki. Nie unter {boden} Credits. Antworte nur als JSON {\"antwort\":\"\",\"preis\":0,\"stimmung\":\"neutral\",\"abgemacht\":false,\"floki\":\"\"}.";

	private static string _prompt;

	/// <summary>The prompt template (loaded once); a built-in short one if the file is missing or broken.</summary>
	internal static string Prompt
	{
		get
		{
			if (_prompt != null)
			{
				return _prompt;
			}
			string text = GamePlatform.Files.ReadText(PromptPath);
			try
			{
				using JsonDocument document = JsonDocument.Parse(text ?? "", new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
				_prompt = string.Join("\n", document.RootElement.GetProperty("prompt").EnumerateArray().Select(line => line.GetString()));
			}
			catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException)
			{
				GamePlatform.Log.Warn($"Handel: {PromptPath} fehlt oder ist kaputt ({ex.Message}) – kurzer Ersatz-Prompt.");
				_prompt = FallbackPrompt;
			}
			return _prompt;
		}
	}

	public const int MaxTurns = 8;

	public const int MaxStep = 40;

	public const int MaxPlayerText = 300;

	/// <summary>Never more than this, so a little money is always left.</summary>
	public const int MinCreditsLeft = 5;

	private static readonly Regex JsonObject = new Regex(@"\{[\s\S]*\}", RegexOptions.Compiled);

	private readonly ILlmProvider _provider;
	private readonly string _hero;
	private readonly List<(string Who, string Text)> _history = new();

	public HaggleChat(string heroName, ILlmProvider provider = null)
	{
		_hero = string.IsNullOrWhiteSpace(heroName) ? HeroName.Fallback : heroName;
		_provider = provider;
		Haggle numbers = new Haggle();
		Budget = numbers.Budget;
		StartPrice = numbers.StartPrice;
		FloorPrice = numbers.FloorPrice;
		Price = StartPrice;
		_history.Add(("Schnorr", $"Für Sie: {StartPrice} Credits. Weil Sie so ein ehrliches Gesicht haben."));
	}

	/// <summary>Replaces the AI for every new haggle (screenshot tests, demos without a key). Null in the game.</summary>
	internal static ILlmProvider ProviderOverride { get; set; }

	/// <summary>True when a real AI is set up (Gemini with a key); otherwise the buttons are used right away.</summary>
	public static bool Available =>
		ProviderOverride != null
		|| ((LauncherConfig.Provider == LlmProviderKind.Gemini || LauncherConfig.Fallback == LlmProviderKind.Gemini)
			&& LauncherConfig.HasGeminiKey);

	public int Budget { get; }
	public int StartPrice { get; }
	public int FloorPrice { get; }
	public int Price { get; private set; }
	public int Turn { get; private set; }
	public string Mood { get; private set; } = "gierig";
	public bool Done { get; private set; }

	/// <summary>The AI did not answer: switch to the haggling with buttons.</summary>
	public bool Failed { get; private set; }

	public int TurnsLeft => Math.Max(0, MaxTurns - Turn);

	public int CreditsAfter => Budget - Price;

	public IReadOnlyList<(string Who, string Text)> History => _history;

	/// <summary>2 = saved two thirds of what was possible or more, 1 = a third or more, 0 = less (as with the buttons).</summary>
	public int Outcome
	{
		get
		{
			int saved = StartPrice - Price;
			int range = Math.Max(1, StartPrice - FloorPrice);
			return saved * 3 >= range * 2 ? 2 : saved * 3 >= range ? 1 : 0;
		}
	}

	private int Ceiling => Budget - MinCreditsLeft;

	/// <summary>The player says something; Schnorr (the AI) answers. Null if the haggling is over or the text is empty.</summary>
	public async Task<HaggleChatTurn> SendAsync(string playerText)
	{
		string said = (playerText ?? "").Trim();
		if (Done || Failed || said.Length == 0)
		{
			return null;
		}
		if (said.Length > MaxPlayerText)
		{
			said = said[..MaxPlayerText];
		}
		Turn++;
		_history.Add((_hero, said));

		string reply;
		try
		{
			ILlmProvider provider = _provider ?? ProviderOverride ?? new GeminiProvider(LauncherConfig.GeminiModel, LauncherConfig.ResolveGeminiKey(), 400, Math.Max(0.8, LauncherConfig.Temperature));
			reply = await provider.GetReplyAsync(SystemPrompt(), UserText(said));
		}
		catch (LlmRequestException ex)
		{
			Failed = true;
			Turn--;
			_history.RemoveAt(_history.Count - 1);
			return new HaggleChatTurn("", Mood, "", Price, Price, false, false, "KI nicht erreichbar (" + ex.Message + ")");
		}

		HaggleChatTurn turn = Apply(reply);
		_history.Add(("Schnorr", turn.DealerLine));
		return turn;
	}

	/// <summary>The player takes the price on the table: the deal is closed without asking the AI.</summary>
	public void Accept()
	{
		if (!Done)
		{
			Done = true;
			_history.Add((_hero, "Abgemacht."));
		}
	}

	/// <summary>Reads Schnorr's JSON answer and applies the rules to it (also used by the tests).</summary>
	internal HaggleChatTurn Apply(string reply)
	{
		int before = Price;
		Answer answer = Parse(reply);
		string notice = null;
		if (answer == null)
		{
			// Not the agreed format: keep the price, show what he said without the braces.
			answer = new Answer { Antwort = Clean(reply), Preis = Price, Stimmung = Mood };
			notice = "Antwort nicht im erwarteten Format – Preis bleibt.";
		}
		int wanted = answer.Preis > 0 ? answer.Preis : Price;
		int step = Math.Clamp(wanted - Price, -MaxStep, MaxStep);
		Price = Math.Clamp(Price + step, FloorPrice, Math.Max(FloorPrice, Ceiling));
		Mood = answer.Stimmung is "gierig" or "neutral" or "genervt" ? answer.Stimmung : Mood;
		bool deal = answer.Abgemacht;
		// After the last message the last offer stands: no more haggling.
		Done = deal || Turn >= MaxTurns;
		string line = string.IsNullOrWhiteSpace(answer.Antwort) ? "*zuckt mit den Schnurrhaaren*" : answer.Antwort.Trim();
		return new HaggleChatTurn(line, Mood, (answer.Floki ?? "").Trim(), before, Price, deal, Done, notice);
	}

	private static Answer Parse(string reply)
	{
		Match match = JsonObject.Match(reply ?? "");
		if (!match.Success)
		{
			return null;
		}
		try
		{
			using JsonDocument document = JsonDocument.Parse(match.Value);
			JsonElement root = document.RootElement;
			var answer = new Answer
			{
				Antwort = Read(root, "antwort"),
				Stimmung = Read(root, "stimmung"),
				Floki = Read(root, "floki")
			};
			if (root.TryGetProperty("preis", out JsonElement price))
			{
				answer.Preis = price.ValueKind switch
				{
					JsonValueKind.Number when price.TryGetDouble(out double d) => (int)Math.Round(d),
					JsonValueKind.String when int.TryParse(Regex.Replace(price.GetString() ?? "", @"[^\d]", ""), out int s) => s,
					_ => 0
				};
			}
			if (root.TryGetProperty("abgemacht", out JsonElement deal))
			{
				answer.Abgemacht = deal.ValueKind == JsonValueKind.True
					|| (deal.ValueKind == JsonValueKind.String && deal.GetString()?.Trim().ToLowerInvariant() is "true" or "ja");
			}
			return answer;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string Read(JsonElement root, string name) =>
		root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static string Clean(string reply) =>
		Regex.Replace(reply ?? "", @"[{}""`]|```json", "").Trim();

	private string SystemPrompt()
	{
		string template = Prompt;
		string last = Turn >= MaxTurns
			? "Das ist der LETZTE Wortwechsel: Nenne dein endgültiges Angebot. Danach wird nicht mehr verhandelt."
			: Turn == MaxTurns - 1 ? "Nur noch ein Wortwechsel bleibt danach." : "";
		string mood = Mood switch { "gierig" => "gut gelaunt", "genervt" => "gereizt", _ => "abwartend" };
		return template
			.Replace("{name}", _hero)
			.Replace("{startpreis}", StartPrice.ToString())
			.Replace("{boden}", FloorPrice.ToString())
			.Replace("{budget}", Budget.ToString())
			.Replace("{preis}", Price.ToString())
			.Replace("{laune}", mood)
			.Replace("{max}", MaxTurns.ToString())
			.Replace("{runde}", Turn.ToString())
			.Replace("{letzte}", last);
	}

	private string UserText(string said)
	{
		var text = new StringBuilder("Bisheriges Gespräch:\n");
		foreach ((string who, string line) in _history.Take(_history.Count - 1))
		{
			text.Append(who).Append(": ").Append(line).Append('\n');
		}
		text.Append("\nDer Kunde ").Append(_hero).Append(" sagt jetzt: „").Append(said).Append("“\n");
		text.Append("Antworte als Schnorr im vereinbarten JSON-Format.");
		return text.ToString();
	}

	private sealed class Answer
	{
		public string Antwort { get; set; }
		public int Preis { get; set; }
		public string Stimmung { get; set; }
		public bool Abgemacht { get; set; }
		public string Floki { get; set; }
	}
}
