namespace Roomi.Core.Constants;

public static class GameConstants
{
    public const string DefaultAvatarId = "avatar_controller";

    // Slugs de juegos
    public const string SlugTicTacToe = "tic_tac_toe";
    public const string SlugTimbiriche = "timbiriche";
    public const string SlugMemorama = "memorama";
    public const string SlugFlappyBird = "flappy_bird";
    public const string SlugTanks = "tanks";
    public const string SlugSudoku = "sudoku";
    public const string SlugChess = "chess";
    public const string SlugWordSearch = "word_search";
    public const string SlugAirHockey = "air_hockey";

    // Modos de juego
    public const string ModeOffline = "offline";
    public const string ModeOnline = "online";
    public const string ModeAI = "ai";
    public const string ModeLocalMultiplayer = "local_multiplayer";
    public const string ModeTournament = "tournament";

    // Resultados
    public const string ResultWin = "win";
    public const string ResultLoss = "loss";
    public const string ResultDraw = "draw";
    public const string ResultCancelled = "cancelled";

    // Estados de sala
    public const string RoomWaiting = "waiting";
    public const string RoomPlaying = "playing";
    public const string RoomFinished = "finished";
    public const string RoomCancelled = "cancelled";
    public const string RoomFull = "full";

    // Estados de torneo
    public const string TournamentDraft = "draft";
    public const string TournamentActive = "active";
    public const string TournamentFinished = "finished";
    public const string TournamentCancelled = "cancelled";

    // Tipos de ranking
    public const string RankingGlobal = "global";
    public const string RankingWeekly = "weekly";
    public const string RankingByGame = "by_game";
    public const string RankingFriends = "friends";
    public const string RankingTournament = "tournament";

    // Estados de usuario
    public const string UserActive = "active";
    public const string UserInactive = "inactive";
    public const string UserBlocked = "blocked";
    public const string UserDeleted = "deleted";

    // Dificultades
    public const string DifficultyEasy = "easy";
    public const string DifficultyMedium = "medium";
    public const string DifficultyHard = "hard";

    // Categorias de juego
    public const string CategoryClassic = "classic";
    public const string CategoryStrategy = "strategy";
    public const string CategoryMental = "mental";
    public const string CategoryArcade = "arcade";
    public const string CategoryAction = "action";

    // Puntos por resultado
    public const int PointsWin = 10;
    public const int PointsDraw = 3;
    public const int PointsLoss = -5;
    public const int XpWin = 50;
    public const int XpDraw = 15;
    public const int XpLoss = 5;

    public static readonly AvatarOption[] AvatarOptions =
    [
        new("avatar_controller", "Control", "avatar_controller.png"),
        new("avatar_trophy", "Trofeo", "avatar_trophy.png"),
        new("avatar_robot", "Robot", "avatar_robot.png"),
        new("avatar_rocket", "Cohete", "avatar_rocket.png"),
        new("avatar_tank", "Tanque", "avatar_tank.png"),
        new("avatar_bird", "Ave", "avatar_bird.png"),
        new("avatar_cube", "Cubo", "avatar_cube.png"),
        new("avatar_crown", "Corona", "avatar_crown.png"),
        new("avatar_bolt", "Rayo", "avatar_bolt.png"),
        new("avatar_astronaut", "Casco", "avatar_astronaut.png"),
        new("avatar_cards", "Cartas", "avatar_cards.png"),
        new("avatar_joystick", "Arcade", "avatar_joystick.png"),
    ];

    public static readonly string[] Avatars = AvatarOptions.Select(a => a.Id).ToArray();

    public static bool IsImageAvatar(string? avatar) =>
        !string.IsNullOrWhiteSpace(avatar) &&
        AvatarOptions.Any(a => string.Equals(a.Id, avatar, StringComparison.OrdinalIgnoreCase));

    public static string? GetAvatarImage(string? avatar) =>
        AvatarOptions.FirstOrDefault(a => string.Equals(a.Id, avatar, StringComparison.OrdinalIgnoreCase))?.Image;

    public static AvatarOption GetAvatarOption(string? avatar) =>
        AvatarOptions.FirstOrDefault(a => string.Equals(a.Id, avatar, StringComparison.OrdinalIgnoreCase))
        ?? AvatarOptions[0];

    // Tiempo maximo de sala en espera (segundos)
    public const int RoomTimeoutSeconds = 300;
}

public sealed record AvatarOption(string Id, string Name, string Image);
