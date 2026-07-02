using Newtonsoft.Json;

namespace Roomi.Models;

public class TournamentRound
{
    [JsonProperty("roundNumber")]
    public int RoundNumber { get; set; }

    [JsonProperty("matchIds")]
    public List<string> MatchIds { get; set; } = new();

    [JsonProperty("isCompleted")]
    public bool IsCompleted { get; set; }

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("completedAt")]
    public DateTime? CompletedAt { get; set; }
}
