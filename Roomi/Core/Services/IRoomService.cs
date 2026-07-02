using Roomi.Data.Models;

namespace Roomi.Core.Services;

public interface IRoomService
{
    Task<RoomModel> CreateRoomAsync(RoomModel room);
    Task<RoomModel?> GetRoomAsync(string roomId);
    Task<RoomModel?> GetRoomByCodeAsync(string code);
    Task<List<RoomModel>> GetPublicRoomsAsync(string gameId);
    Task JoinRoomAsync(string roomId, ParticipantModel participant);
    Task LeaveRoomAsync(string roomId, string userId);
    Task SetReadyAsync(string roomId, string userId, bool isReady);
    Task StartMatchAsync(string roomId);
    Task UpdateGameStateAsync(string roomId, object gameState);
    Task FinishRoomAsync(string roomId, GameResultModel result);
    Task CancelRoomAsync(string roomId);
    IDisposable ListenToRoom(string roomId, Action<RoomModel?> onUpdate);
}
