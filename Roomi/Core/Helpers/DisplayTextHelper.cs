using System.Text;
using Roomi.Core.Constants;

namespace Roomi.Core.Helpers;

public static class DisplayTextHelper
{
    public static string TournamentType(string? value) => NormalizeKey(value) switch
    {
        "single_elimination" => "Eliminación directa",
        "best_of_three" => "Mejor de tres",
        "score_ranking" => "Ranking por puntaje",
        "league" => "Liga",
        "wins_accumulation" => "Acumulación de victorias",
        "points_accumulation" => "Acumulación de puntos",
        "score_accumulation" => "Acumulación de puntaje",
        "custom" => "Personalizado",
        "" => "Sin tipo",
        var key => HumanizeCode(key)
    };

    public static string TournamentStatus(string? value) => NormalizeKey(value) switch
    {
        GameConstants.TournamentActive => "ACTIVO",
        GameConstants.TournamentFinished => "FINALIZADO",
        GameConstants.TournamentDraft => "PENDIENTE",
        GameConstants.TournamentCancelled => "CANCELADO",
        "waiting" => "EN ESPERA",
        "" => "PENDIENTE",
        var key => HumanizeCode(key).ToUpperInvariant()
    };

    public static string MatchStatus(string? value) => NormalizeKey(value) switch
    {
        "ready" => "Lista",
        "pending" => "Pendiente",
        "waiting" => "En espera",
        "scheduled" => "Programada",
        "active" => "En curso",
        "playing" => "En curso",
        "in_progress" => "En curso",
        "finished" => "Finalizada",
        "completed" => "Finalizada",
        "cancelled" => "Cancelada",
        "canceled" => "Cancelada",
        "disconnected" => "Desconectada",
        "" => string.Empty,
        var key => HumanizeCode(key)
    };

    public static string GameMode(string? value) => NormalizeKey(value) switch
    {
        GameConstants.ModeAI => "Humano vs IA",
        GameConstants.ModeOnline => "En línea",
        GameConstants.ModeOffline => "Sin conexión",
        GameConstants.ModeLocalMultiplayer => "Multijugador local",
        GameConstants.ModeTournament => "Torneo",
        "mixed" => "Mixto",
        "solo_score" => "Puntaje individual",
        "" => "Sin modo",
        var key => HumanizeCode(key)
    };

    public static string Category(string? value) => NormalizeKey(value) switch
    {
        GameConstants.CategoryClassic => "Clásico",
        GameConstants.CategoryStrategy => "Estrategia",
        GameConstants.CategoryMental => "Mental",
        GameConstants.CategoryArcade => "Arcade",
        GameConstants.CategoryAction => "Acción",
        "multi" => "Mixto",
        "" => "Sin categoría",
        var key => HumanizeCode(key)
    };

    public static string Difficulty(string? value) => NormalizeKey(value) switch
    {
        GameConstants.DifficultyEasy => "Fácil",
        GameConstants.DifficultyMedium => "Medio",
        GameConstants.DifficultyHard => "Difícil",
        "" => "Sin dificultad",
        var key => HumanizeCode(key)
    };

    public static string Privacy(string? value) => NormalizeKey(value) switch
    {
        "public" => "Público",
        "private" => "Privado",
        "" => "Público",
        var key => HumanizeCode(key)
    };

    public static string MatchResult(string? value) => NormalizeKey(value) switch
    {
        GameConstants.ResultWin => "Victoria",
        GameConstants.ResultLoss => "Derrota",
        GameConstants.ResultDraw => "Empate",
        GameConstants.ResultCancelled => "Cancelado",
        "abandoned" => "Abandono",
        "disconnected" => "Desconexión",
        "" => "Sin resultado",
        var key => HumanizeCode(key)
    };

    public static string UserRole(string? value) => NormalizeKey(value) switch
    {
        "admin" => "Admin",
        "administrator" => "Administrador",
        "administrador" => "Administrador",
        "player" => "Jugador",
        "guest" => "Invitado",
        "owner" => "Propietario",
        "" => "Jugador",
        var key => HumanizeCode(key)
    };

    public static string UserStatus(string? value) => NormalizeKey(value) switch
    {
        GameConstants.UserActive => "Activo",
        GameConstants.UserInactive => "Inactivo",
        GameConstants.UserBlocked => "Bloqueado",
        GameConstants.UserDeleted => "Eliminado",
        "" => "Activo",
        var key => HumanizeCode(key)
    };

    public static string HumanizeCode(string? value)
    {
        var key = NormalizeKey(value);
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;

        if (key is "wins_accumulation")
            return "Acumulación de victorias";
        if (key is "points_accumulation")
            return "Acumulación de puntos";
        if (key is "score_accumulation")
            return "Acumulación de puntaje";

        var words = key.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(TranslateToken)
            .Where(word => !string.IsNullOrWhiteSpace(word))
            .ToList();

        if (words.Count == 0)
            return key;

        return char.ToUpperInvariant(words[0][0]) + words[0][1..] +
            (words.Count == 1 ? string.Empty : " " + string.Join(" ", words.Skip(1)));
    }

    private static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var trimmed = value.Trim();
        var builder = new StringBuilder(trimmed.Length + 8);

        for (var i = 0; i < trimmed.Length; i++)
        {
            var current = trimmed[i];
            var previous = i > 0 ? trimmed[i - 1] : '\0';

            if (current is '-' or ' ' or '.')
            {
                builder.Append('_');
                continue;
            }

            if (char.IsUpper(current) && i > 0 && char.IsLower(previous))
                builder.Append('_');

            builder.Append(char.ToLowerInvariant(current));
        }

        return string.Join("_", builder.ToString()
            .Split('_', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string TranslateToken(string token) => token switch
    {
        "wins" => "victorias",
        "win" => "victoria",
        "losses" => "derrotas",
        "loss" => "derrota",
        "draws" => "empates",
        "draw" => "empate",
        "accumulation" => "acumulación",
        "score" => "puntaje",
        "points" => "puntos",
        "point" => "punto",
        "ranking" => "ranking",
        "rank" => "ranking",
        "single" => "única",
        "double" => "doble",
        "elimination" => "eliminación",
        "best" => "mejor",
        "three" => "tres",
        "round" => "ronda",
        "league" => "liga",
        "custom" => "personalizado",
        "solo" => "individual",
        "mixed" => "mixto",
        "mode" => "modo",
        "game" => "juego",
        "match" => "partida",
        "matches" => "partidas",
        "tournament" => "torneo",
        "player" => "jugador",
        "players" => "jugadores",
        "active" => "activo",
        "inactive" => "inactivo",
        "blocked" => "bloqueado",
        "draft" => "pendiente",
        "ready" => "lista",
        "pending" => "pendiente",
        "waiting" => "en espera",
        "finished" => "finalizado",
        "completed" => "finalizado",
        "cancelled" => "cancelado",
        "canceled" => "cancelado",
        "online" => "en línea",
        "offline" => "sin conexión",
        _ => token
    };
}
