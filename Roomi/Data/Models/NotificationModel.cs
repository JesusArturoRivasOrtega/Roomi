using Newtonsoft.Json;

namespace Roomi.Data.Models;

public class NotificationModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("userId")]
    public string UserId { get; set; } = string.Empty;

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("message")]
    public string Message { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = "system";

    [JsonProperty("isRead")]
    public bool IsRead { get; set; } = false;

    [JsonProperty("data")]
    public Dictionary<string, string>? Data { get; set; }

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string TypeIcon => Type switch
    {
        "match_invite" => "🎮",
        "tournament_start" => "🏆",
        "match_result" => "⚔️",
        "achievement" => "🎖️",
        "new_game" => "🆕",
        _ => "🔔"
    };
}
