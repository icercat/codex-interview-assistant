using System.Text.Json;
namespace InterviewAssistant.Core;
public static class CodexProtocol
{
    public static string? ReadAssistantMessage(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            if (r.TryGetProperty("type", out var type) && type.GetString() == "item.completed" &&
                r.TryGetProperty("item", out var item) && item.TryGetProperty("type", out var kind) &&
                kind.GetString() == "agent_message" && item.TryGetProperty("text", out var text)) return text.GetString();
        } catch (JsonException) { }
        return null;
    }
}

