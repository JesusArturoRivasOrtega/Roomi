using Newtonsoft.Json;

namespace Roomi.Models;

public class GameRuleSet
{
    [JsonProperty("timeLimitSeconds")]
    public int TimeLimitSeconds { get; set; } = 300;

    [JsonProperty("turnTimeLimitSeconds")]
    public int TurnTimeLimitSeconds { get; set; } = 30;

    [JsonProperty("maxAttempts")]
    public int MaxAttempts { get; set; } = 1;

    [JsonProperty("bestOf")]
    public int BestOf { get; set; } = 1;

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 16;

    [JsonProperty("scoreMode")]
    public string ScoreMode { get; set; } = "wins";

    [JsonProperty("tieBreaker")]
    public string TieBreaker { get; set; } = "score_then_time";

    [JsonProperty("allowAI")]
    public bool AllowAI { get; set; }

    [JsonProperty("allowHumans")]
    public bool AllowHumans { get; set; } = true;

    [JsonProperty("difficulty")]
    public string Difficulty { get; set; } = "normal";

    [JsonProperty("minTimeSeconds")]
    public int MinTimeSeconds { get; set; } = 0;

    [JsonProperty("maxScore")]
    public int MaxScore { get; set; } = 100000;

    [JsonProperty("reconnectTimeoutSeconds")]
    public int ReconnectTimeoutSeconds { get; set; } = 60;

    [JsonProperty("customRules")]
    public Dictionary<string, string> CustomRules { get; set; } = new();
}
