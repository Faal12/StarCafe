using System.Threading.Tasks;

namespace StarCafe.Core.Ai;

public interface ILlmProvider
{
    string Name { get; }

    Task<string> GetReplyAsync(string systemPrompt, string userText);
}
