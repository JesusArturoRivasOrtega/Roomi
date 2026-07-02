using Newtonsoft.Json;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;

namespace Roomi.Data.Models;

public class TournamentModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("createdBy")]
    public string CreatedBy { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = "single_elimination";

    [JsonProperty("gameMode")]
    public string GameMode { get; set; } = GameConstants.ModeLocalMultiplayer;

    [JsonProperty("status")]
    public string Status { get; set; } = "draft";

    [JsonProperty("primaryGameId")]
    public string PrimaryGameId { get; set; } = string.Empty;

    [JsonProperty("primaryGameName")]
    public string PrimaryGameName { get; set; } = string.Empty;

    [JsonProperty("category")]
    public string Category { get; set; } = GameConstants.CategoryClassic;

    [JsonProperty("gamesIncluded")]
    public List<string> GamesIncluded { get; set; } = new();

    [JsonProperty("gameNames")]
    public Dictionary<string, string> GameNames { get; set; } = new();

    [JsonProperty("participants")]
    public List<TournamentParticipantModel> Participants { get; set; } = new();

    [JsonProperty("rounds")]
    public List<TournamentRoundModel> Rounds { get; set; } = new();

    [JsonProperty("rules")]
    public string Rules { get; set; } = string.Empty;

    [JsonProperty("privacy")]
    public string Privacy { get; set; } = "public";

    // Si está en false, los jugadores no ven el torneo en su listado.
    // Admin puede ocultar/mostrar con un toggle desde TournamentsCrud.
    [JsonProperty("isVisible")]
    public bool IsVisible { get; set; } = true;

    [JsonProperty("maxParticipants")]
    public int MaxParticipants { get; set; } = 16;

    [JsonProperty("timeLimitSeconds")]
    public int TimeLimitSeconds { get; set; } = 300;

    [JsonProperty("turnTimeLimitSeconds")]
    public int TurnTimeLimitSeconds { get; set; } = 30;

    [JsonProperty("maxAttempts")]
    public int MaxAttempts { get; set; } = 1;

    [JsonProperty("allowAI")]
    public bool AllowAI { get; set; } = true;

    [JsonProperty("allowHumans")]
    public bool AllowHumans { get; set; } = true;

    [JsonProperty("currentRound")]
    public int CurrentRound { get; set; } = 1;

    [JsonProperty("startDate")]
    public DateTime StartDate { get; set; } = DateTime.UtcNow;

    [JsonProperty("endDate")]
    public DateTime? EndDate { get; set; }

    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore] public bool IsActive => Status == "active";
    [JsonIgnore] public bool IsFinished => Status == "finished";
    [JsonIgnore] public bool IsDraft => Status == "draft";
    [JsonIgnore]
    public string VisibilityActionText => IsVisible ? "Ocultar" : "Mostrar";
    [JsonIgnore] public int ParticipantCount => Participants.Count;
    [JsonIgnore] public bool IsFull => ParticipantCount >= MaxParticipants;
    [JsonIgnore]
    public string Description => string.IsNullOrWhiteSpace(Rules)
        ? "Torneo competitivo de Roomi."
        : Rules;

    [JsonIgnore]
    public string GameDisplay
    {
        get
        {
            var names = GamesIncluded
                .Select(id => GameNames != null &&
                    GameNames.TryGetValue(id, out var name) &&
                    !string.IsNullOrWhiteSpace(name)
                    ? name
                    : id == PrimaryGameId && !string.IsNullOrWhiteSpace(PrimaryGameName)
                        ? PrimaryGameName
                        : id)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .ToList();

            if (names.Count == 0)
                return string.IsNullOrWhiteSpace(PrimaryGameName) ? "Sin juego" : PrimaryGameName;

            return names.Count <= 2
                ? string.Join(", ", names)
                : $"{names[0]} + {names.Count - 1} juegos";
        }
    }

    [JsonIgnore]
    public string ModeDisplay => DisplayTextHelper.GameMode(GameMode);

    [JsonIgnore]
    public string TypeDisplay => DisplayTextHelper.TournamentType(Type);

    [JsonIgnore]
    public string CategoryLabel => DisplayTextHelper.Category(Category);

    [JsonIgnore]
    public string PrivacyDisplay => DisplayTextHelper.Privacy(Privacy);

    [JsonIgnore]
    public string StatusDisplay => DisplayTextHelper.TournamentStatus(Status);

    [JsonIgnore]
    public string StatusColor => (Status ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "active"   => "#22C55E",
        "finished" => "#64748B",
        "draft"    => "#F59E0B",
        "waiting"  => "#06B6D4",
        "cancelled" => "#EF4444",
        "canceled" => "#EF4444",
        _          => "#6366F1"
    };
}

public class TournamentParticipantModel
{
    [JsonProperty("uid")]
    public string Uid { get; set; } = string.Empty;

    [JsonProperty("username")]
    public string Username { get; set; } = string.Empty;

    [JsonProperty("avatar")]
    public string Avatar { get; set; } = GameConstants.DefaultAvatarId;

    [JsonProperty("wins")]
    public int Wins { get; set; } = 0;

    [JsonProperty("losses")]
    public int Losses { get; set; } = 0;

    [JsonProperty("draws")]
    public int Draws { get; set; } = 0;

    [JsonProperty("points")]
    public int Points { get; set; } = 0;

    [JsonProperty("score")]
    public int Score { get; set; } = 0;

    [JsonProperty("isAI")]
    public bool IsAI { get; set; }

    [JsonProperty("status")]
    public string Status { get; set; } = "joined";

    [JsonProperty("seed")]
    public int Seed { get; set; }

    [JsonProperty("joinedAt")]
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string? AvatarImage => GameConstants.GetAvatarImage(Avatar);

    [JsonIgnore]
    public bool HasImageAvatar => AvatarImage != null;

    [JsonIgnore]
    public string AvatarText => HasImageAvatar ? string.Empty : Avatar;
}

public class TournamentRoundModel
{
    [JsonProperty("roundNumber")]
    public int RoundNumber { get; set; } = 1;

    [JsonProperty("matches")]
    public List<TournamentMatchModel> Matches { get; set; } = new();

    [JsonProperty("isCompleted")]
    public bool IsCompleted { get; set; } = false;
}

public class TournamentMatchModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonProperty("gameId")]
    public string GameId { get; set; } = string.Empty;

    [JsonProperty("gameName")]
    public string GameName { get; set; } = string.Empty;

    [JsonProperty("player1Uid")]
    public string Player1Uid { get; set; } = string.Empty;

    [JsonProperty("player1Name")]
    public string Player1Name { get; set; } = string.Empty;

    [JsonProperty("player2Uid")]
    public string Player2Uid { get; set; } = string.Empty;

    [JsonProperty("player2Name")]
    public string Player2Name { get; set; } = string.Empty;

    [JsonProperty("winnerId")]
    public string? WinnerId { get; set; }

    [JsonProperty("matchId")]
    public string? MatchId { get; set; }

    [JsonProperty("status")]
    public string Status { get; set; } = "ready";

    [JsonProperty("resultReason")]
    public string ResultReason { get; set; } = string.Empty;

    [JsonProperty("isCompleted")]
    public bool IsCompleted { get; set; } = false;

    [JsonIgnore]
    public string StatusDisplay => DisplayTextHelper.MatchStatus(Status);
}
