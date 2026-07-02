using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Games;

public static class OnlineMatchResultHelper
{
    public static async Task<bool> SaveAuthoritativeResultAsync(
        FirestoreRoomService roomService,
        FirestoreMatchService matchService,
        IAuthService auth,
        IConnectivityService connectivity,
        OfflineSyncService offlineSync,
        string roomId,
        string gameId,
        string gameName,
        string tournamentId,
        int winnerPlayerNumber,
        int player1Score,
        int player2Score,
        int durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(roomId))
            return false;

        var room = await roomService.GetRoomAsync(roomId);
        if (room == null || auth.CurrentUid != room.OwnerId)
            return false;

        var owner = room.Participants.FirstOrDefault(p => p.Uid == room.OwnerId);
        var guest = room.Participants.FirstOrDefault(p => p.Uid != room.OwnerId);
        if (owner == null)
            return false;

        var isDraw = winnerPlayerNumber == 0;
        var winnerId = winnerPlayerNumber switch
        {
            1 => owner.Uid,
            2 => guest?.Uid,
            _ => null
        };

        var players = new List<MatchPlayerModel>
        {
            ToMatchPlayer(owner, player1Score, ResultFor(1, winnerPlayerNumber))
        };

        if (guest != null)
            players.Add(ToMatchPlayer(guest, player2Score, ResultFor(2, winnerPlayerNumber)));

        var match = new MatchModel
        {
            Id = $"online_{roomId}",
            GameId = gameId,
            GameName = gameName,
            Mode = string.IsNullOrWhiteSpace(tournamentId) ? GameConstants.ModeOnline : GameConstants.ModeTournament,
            RoomId = roomId,
            TournamentId = string.IsNullOrWhiteSpace(tournamentId) ? null : tournamentId,
            Players = players,
            WinnerId = isDraw ? null : winnerId,
            Status = GameConstants.RoomFinished,
            DurationSeconds = Math.Max(0, durationSeconds),
            CreatedAt = room.CreatedAt == default ? DateTime.UtcNow : room.CreatedAt,
            FinishedAt = DateTime.UtcNow
        };

        if (connectivity.IsConnected)
            await matchService.SaveMatchAsync(match);
        else
            offlineSync.SavePendingMatch(match);

        await roomService.FinishRoomAsync(roomId, new GameResultModel
        {
            WinnerId = match.WinnerId,
            IsDraw = isDraw,
            DurationSeconds = match.DurationSeconds,
            GameId = gameId,
            Mode = GameConstants.ModeOnline,
            RoomId = roomId,
            TournamentId = match.TournamentId,
            Scores = players.ToDictionary(p => p.Uid, p => p.Score)
        });

        return true;
    }

    private static MatchPlayerModel ToMatchPlayer(ParticipantModel participant, int score, string result) => new()
    {
        Uid = participant.Uid,
        Username = participant.Username,
        Avatar = participant.Avatar,
        Score = score,
        Result = result
    };

    private static string ResultFor(int playerNumber, int winnerPlayerNumber)
    {
        if (winnerPlayerNumber == 0)
            return GameConstants.ResultDraw;

        return playerNumber == winnerPlayerNumber
            ? GameConstants.ResultWin
            : GameConstants.ResultLoss;
    }
}
