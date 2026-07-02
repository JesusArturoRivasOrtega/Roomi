using Newtonsoft.Json;
using Roomi.Core.Constants;

namespace Roomi.Data.Models;

public class RoomModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("code")]
    public string Code { get; set; } = string.Empty;

    [JsonProperty("gameId")]
    public string GameId { get; set; } = string.Empty;

    [JsonProperty("gameName")]
    public string GameName { get; set; } = string.Empty;

    [JsonProperty("ownerId")]
    public string OwnerId { get; set; } = string.Empty;

    [JsonProperty("status")]
    public string Status { get; set; } = "waiting";

    [JsonProperty("privacy")]
    public string Privacy { get; set; } = "public";

    [JsonProperty("mode")]
    public string Mode { get; set; } = "online";

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 2;

    [JsonProperty("currentPlayers")]
    public int CurrentPlayers { get; set; } = 1;

    [JsonProperty("participants")]
    public List<ParticipantModel> Participants { get; set; } = new();

    [JsonProperty("currentTurnUid")]
    public string CurrentTurnUid { get; set; } = string.Empty;

    [JsonProperty("gameState")]
    public Dictionary<string, object>? GameState { get; set; }

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public bool IsFull => CurrentPlayers >= MaxPlayers;
    public bool IsWaiting => Status == "waiting";
    public bool IsPlaying => Status == "playing";
    public bool AllReady => Participants.All(p => p.IsReady);
    public bool CanStart => AllReady && CurrentPlayers >= 2 && Status == "waiting";
}

public class ParticipantModel
{
    [JsonProperty("uid")]
    public string Uid { get; set; } = string.Empty;

    [JsonProperty("username")]
    public string Username { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = GameConstants.DefaultAvatarId;

    [JsonProperty("isReady")]
    public bool IsReady { get; set; } = false;

    [JsonProperty("playerNumber")]
    public int PlayerNumber { get; set; }

    [JsonProperty("role")]
    public string Role { get; set; } = string.Empty;

    [JsonProperty("score")]
    public int Score { get; set; } = 0;
}
