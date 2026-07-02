using Roomi.Core.Constants;
using Roomi.Data.Models;

namespace Roomi.Core.Helpers;

public static class OnlineGameRoleHelper
{
    public static string NormalizeGameKey(string? gameId)
    {
        var key = (gameId ?? string.Empty).Trim().ToLowerInvariant();
        return key.Replace("-", "_").Replace(" ", "_");
    }

    public static int ResolvePlayerNumber(RoomModel? room, string? uid, int queryPlayerNumber = 0)
    {
        if (queryPlayerNumber is 1 or 2)
            return queryPlayerNumber;

        if (room == null || string.IsNullOrWhiteSpace(uid))
            return 1;

        var participant = room.Participants.FirstOrDefault(p => p.Uid == uid);
        if (participant?.PlayerNumber is 1 or 2)
            return participant.PlayerNumber;

        if (room.OwnerId == uid)
            return 1;

        var index = room.Participants.FindIndex(p => p.Uid == uid);
        if (index >= 0)
            return Math.Clamp(index + 1, 1, 2);

        // Caso de borde: el usuario no es el owner y no aparece en participants (puede
        // pasar si la lista llega vacía por un fallo de deserialización transitorio).
        // Como NO somos el owner, somos forzosamente el jugador 2.
        return 2;
    }

    public static string RoleFor(string? gameId, int playerNumber)
    {
        var p = playerNumber == 2 ? 2 : 1;
        return NormalizeGameKey(gameId) switch
        {
            GameConstants.SlugTicTacToe => p == 1 ? "X" : "O",
            GameConstants.SlugChess => p == 1 ? "white" : "black",
            GameConstants.SlugAirHockey => p == 1 ? "paddle1" : "paddle2",
            GameConstants.SlugTanks => p == 1 ? "tank1" : "tank2",
            GameConstants.SlugTimbiriche => p == 1 ? "player1" : "player2",
            _ => p == 1 ? "player1" : "player2"
        };
    }

    public static void NormalizeParticipants(RoomModel room)
    {
        if (room.Participants == null)
            room.Participants = [];

        var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId)
                    ?? room.Participants.FirstOrDefault();

        if (owner != null)
        {
            room.OwnerId = owner.Uid;
            owner.PlayerNumber = 1;
            owner.Role = RoleFor(room.GameId, 1);
        }

        var nextNumber = 2;
        foreach (var participant in room.Participants.Where(p => owner == null || p.Uid != owner.Uid))
        {
            participant.PlayerNumber = participant.PlayerNumber is 1 or 2
                ? participant.PlayerNumber
                : nextNumber;

            if (participant.PlayerNumber == 1 && owner != null)
                participant.PlayerNumber = nextNumber;

            participant.Role = RoleFor(room.GameId, participant.PlayerNumber);
            nextNumber = Math.Min(2, nextNumber + 1);
        }

        room.CurrentPlayers = room.Participants.Count;
        if (string.IsNullOrWhiteSpace(room.CurrentTurnUid) && owner != null)
            room.CurrentTurnUid = owner.Uid;
    }

    public static string RouteForGame(string? gameId)
    {
        return NormalizeGameKey(gameId).Replace("_", string.Empty) switch
        {
            "tictactoe" => AppRoutes.TicTacToe,
            "memorama" => AppRoutes.Memorama,
            "timbiriche" => AppRoutes.Timbiriche,
            "flappybird" => AppRoutes.FlappyBird,
            "tanks" => AppRoutes.Tanks,
            "sudoku" => AppRoutes.Sudoku,
            "chess" => AppRoutes.Chess,
            "wordsearch" => AppRoutes.WordSearch,
            "airhockey" => AppRoutes.AirHockey,
            _ => AppRoutes.TicTacToe
        };
    }

    public static bool IsRequiredOnlineGame(string? gameId)
    {
        var key = NormalizeGameKey(gameId);
        return key is GameConstants.SlugTicTacToe
            or GameConstants.SlugTimbiriche
            or GameConstants.SlugAirHockey
            or GameConstants.SlugTanks
            or GameConstants.SlugChess;
    }
}
