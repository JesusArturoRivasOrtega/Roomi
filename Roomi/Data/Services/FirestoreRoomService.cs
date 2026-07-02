using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

public class FirestoreRoomService : IRoomService
{
    private readonly FirestoreService _db;
    private readonly FirebaseRealtimeService _realtime;

    public FirestoreRoomService(FirestoreService db, FirebaseRealtimeService realtime)
    {
        _db = db;
        _realtime = realtime;
    }

    public async Task<RoomModel> CreateRoomAsync(RoomModel room)
    {
        room.Code = CodeGeneratorHelper.GenerateRoomCode();
        room.Status = GameConstants.RoomWaiting;
        OnlineGameRoleHelper.NormalizeParticipants(room);
        room.CreatedAt = DateTime.UtcNow;
        room.UpdatedAt = DateTime.UtcNow;
        await Task.WhenAll(
            _db.SetDocumentAsync(FirebaseConstants.ColRooms, room.Id, room),
            _realtime.SetAsync($"rooms/{room.Id}", room));
        return room;
    }

    public async Task<RoomModel?> GetRoomAsync(string roomId) =>
        await _realtime.GetAsync<RoomModel>($"rooms/{roomId}") ??
        await _db.GetDocumentAsync<RoomModel>(FirebaseConstants.ColRooms, roomId);

    public async Task<RoomModel?> GetRoomByCodeAsync(string code)
    {
        var all = await _db.GetCollectionAsync<RoomModel>(FirebaseConstants.ColRooms);
        return all.FirstOrDefault(r => r.Code == code && r.Status == GameConstants.RoomWaiting);
    }

    public async Task<List<RoomModel>> GetPublicRoomsAsync(string gameId)
    {
        var all = await _db.GetCollectionAsync<RoomModel>(FirebaseConstants.ColRooms);
        return all.Where(r => r.GameId == gameId && r.Privacy == "public"
                           && r.Status == GameConstants.RoomWaiting && !r.IsFull).ToList();
    }

    public async Task JoinRoomAsync(string roomId, ParticipantModel participant)
    {
        var room = await GetRoomAsync(roomId);
        if (room == null) return;
        OnlineGameRoleHelper.NormalizeParticipants(room);
        if (room.IsFull) return;
        if (room.Participants.Any(p => p.Uid == participant.Uid))
        {
            room.UpdatedAt = DateTime.UtcNow;
            await Task.WhenAll(
                _db.SetDocumentAsync(FirebaseConstants.ColRooms, roomId, room),
                _realtime.SetAsync($"rooms/{roomId}", room));
            return;
        }

        participant.PlayerNumber = room.Participants.Any(p => p.PlayerNumber == 1) ? 2 : 1;
        participant.Role = OnlineGameRoleHelper.RoleFor(room.GameId, participant.PlayerNumber);
        room.Participants.Add(participant);
        OnlineGameRoleHelper.NormalizeParticipants(room);
        if (room.CurrentPlayers >= room.MaxPlayers)
            room.Status = GameConstants.RoomPlaying;
        room.UpdatedAt = DateTime.UtcNow;
        await Task.WhenAll(
            _db.SetDocumentAsync(FirebaseConstants.ColRooms, roomId, room),
            _realtime.SetAsync($"rooms/{roomId}", room));
    }

    public async Task LeaveRoomAsync(string roomId, string userId)
    {
        var room = await GetRoomAsync(roomId);
        if (room == null) return;
        room.Participants.RemoveAll(p => p.Uid == userId);
        room.CurrentPlayers = room.Participants.Count;

        if (room.Participants.Count == 0)
            room.Status = GameConstants.RoomCancelled;
        else if (room.OwnerId == userId)
            room.OwnerId = room.Participants.First().Uid;

        room.UpdatedAt = DateTime.UtcNow;
        await Task.WhenAll(
            _db.SetDocumentAsync(FirebaseConstants.ColRooms, roomId, room),
            _realtime.SetAsync($"rooms/{roomId}", room));
    }

    public async Task SetReadyAsync(string roomId, string userId, bool isReady)
    {
        var room = await GetRoomAsync(roomId);
        if (room == null) return;
        var p = room.Participants.FirstOrDefault(x => x.Uid == userId);
        if (p != null) p.IsReady = isReady;
        room.UpdatedAt = DateTime.UtcNow;
        await Task.WhenAll(
            _db.SetDocumentAsync(FirebaseConstants.ColRooms, roomId, room),
            _realtime.SetAsync($"rooms/{roomId}", room));
    }

    public async Task StartMatchAsync(string roomId)
    {
        var room = await GetRoomAsync(roomId);
        var updatedAt = DateTime.UtcNow;
        if (room != null)
        {
            OnlineGameRoleHelper.NormalizeParticipants(room);
            room.Status = GameConstants.RoomPlaying;
            room.UpdatedAt = updatedAt;
            await Task.WhenAll(
                _db.SetDocumentAsync(FirebaseConstants.ColRooms, roomId, room),
                _realtime.SetAsync($"rooms/{roomId}", room));
            return;
        }

        await Task.WhenAll(
            _db.UpdateFieldsAsync(FirebaseConstants.ColRooms, roomId,
                new() { ["status"] = GameConstants.RoomPlaying, ["updatedAt"] = updatedAt }),
            _realtime.UpdateAsync($"rooms/{roomId}",
                new() { ["status"] = GameConstants.RoomPlaying, ["updatedAt"] = updatedAt.ToString("o") }));
    }

    public async Task UpdateGameStateAsync(string roomId, object gameState)
    {
        await _realtime.UpdateAsync($"rooms/{roomId}",
            new() { ["gameState"] = gameState, ["updatedAt"] = DateTime.UtcNow.ToString("o") });
    }

    public async Task FinishRoomAsync(string roomId, GameResultModel result)
    {
        var updatedAt = DateTime.UtcNow;
        await Task.WhenAll(
            _db.UpdateFieldsAsync(FirebaseConstants.ColRooms, roomId,
                new() { ["status"] = GameConstants.RoomFinished, ["updatedAt"] = updatedAt }),
            _realtime.UpdateAsync($"rooms/{roomId}",
                new()
                {
                    ["status"] = GameConstants.RoomFinished,
                    ["gameResult"] = result,
                    ["updatedAt"] = updatedAt.ToString("o")
                }));
    }

    public async Task CancelRoomAsync(string roomId)
    {
        await Task.WhenAll(
            _db.UpdateFieldsAsync(FirebaseConstants.ColRooms, roomId,
                new() { ["status"] = GameConstants.RoomCancelled, ["updatedAt"] = DateTime.UtcNow }),
            _realtime.UpdateAsync($"rooms/{roomId}",
                new() { ["status"] = GameConstants.RoomCancelled }));
    }

    public IDisposable ListenToRoom(string roomId, Action<RoomModel?> onUpdate) =>
        _realtime.Listen<RoomModel>($"rooms/{roomId}", onUpdate);
}
