using Newtonsoft.Json;
using Roomi.Core.Helpers;

namespace Roomi.Data.Models;

public class AchievementModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("description")]
    public string Description { get; set; } = string.Empty;

    [JsonProperty("icon")]
    public string Icon { get; set; } = "🏆";

    [JsonProperty("requiredValue")]
    public int RequiredValue { get; set; } = 1;

    [JsonProperty("type")]
    public string Type { get; set; } = "wins";

    [JsonIgnore]
    public string TypeDisplay => DisplayTextHelper.HumanizeCode(Type);

    [JsonProperty("isActive")]
    public bool IsActive { get; set; } = true;
}

public class UserAchievementModel
{
    [JsonProperty("achievementId")]
    public string AchievementId { get; set; } = string.Empty;

    [JsonProperty("progress")]
    public int Progress { get; set; } = 0;

    [JsonProperty("unlocked")]
    public bool Unlocked { get; set; } = false;

    [JsonProperty("unlockedAt")]
    public DateTime? UnlockedAt { get; set; }

    public AchievementModel? Achievement { get; set; }

    public double ProgressPercent => Achievement != null && Achievement.RequiredValue > 0
        ? Math.Min(100, Math.Round((double)Progress / Achievement.RequiredValue * 100, 1))
        : 0;
}
