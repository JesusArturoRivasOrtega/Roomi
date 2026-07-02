using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Rooms.ViewModels;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(GameName), "gameName")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class OnlineMatchConfigViewModel : ObservableObject
{
    private readonly FirestoreRoomService _roomService;
    private readonly IAuthService _auth;

    [ObservableProperty] private string gameId = string.Empty;
    [ObservableProperty] private string gameName = string.Empty;
    [ObservableProperty] private bool isCreating = true;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string joinCode = string.Empty;
    [ObservableProperty] private int maxPlayers = 2;
    [ObservableProperty] private string tournamentId = string.Empty;

    public IReadOnlyList<int> PlayerOptions { get; } = [2];

    public OnlineMatchConfigViewModel(FirestoreRoomService roomService, IAuthService auth)
    {
        _roomService = roomService;
        _auth = auth;
    }

    partial void OnJoinCodeChanged(string value)
    {
        var upper = value?.Trim().ToUpperInvariant() ?? string.Empty;
        if (value != upper)
            JoinCode = upper;
    }

    [RelayCommand]
    private async Task CreateRoomAsync()
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        IsBusy = true;
        try
        {
            var room = new RoomModel
            {
                Id = Guid.NewGuid().ToString("N")[..8].ToUpper(),
                GameId = GameId,
                GameName = GameName,
                OwnerId = user.Uid,
                Status = GameConstants.RoomWaiting,
                MaxPlayers = MaxPlayers,
                CurrentPlayers = 1,
                Participants = [new ParticipantModel
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar,
                    IsReady = true,
                    PlayerNumber = 1,
                    Role = OnlineGameRoleHelper.RoleFor(GameId, 1)
                }],
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            room = await _roomService.CreateRoomAsync(room);
            await Shell.Current.GoToAsync(
                $"{AppRoutes.Lobby}?roomId={room.Id}&gameId={GameId}{TournamentQuery()}");
        }
        catch
        {
            await Shell.Current.DisplayAlertAsync("Error", "No se pudo crear la sala. Revisa tu conexión.", "OK");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task JoinRoomAsync()
    {
        if (string.IsNullOrWhiteSpace(JoinCode)) return;

        var user = await _auth.GetCurrentUserAsync();
        if (user == null) return;

        IsBusy = true;
        try
        {
            var code = JoinCode.Trim().ToUpperInvariant();
            var room = await _roomService.GetRoomByCodeAsync(code);
            if (room == null)
            {
                await Shell.Current.DisplayAlertAsync("Error", "Sala no encontrada", "OK");
                return;
            }

            if (room.IsFull)
            {
                await Shell.Current.DisplayAlertAsync("Sala llena", "Esa sala ya está completa.", "OK");
                return;
            }

            var participant = new ParticipantModel
            {
                Uid = user.Uid,
                Username = user.Username,
                Avatar = user.Avatar,
                IsReady = true
            };

            await _roomService.JoinRoomAsync(room.Id, participant);
            await Shell.Current.GoToAsync(
                $"{AppRoutes.Lobby}?roomId={room.Id}&gameId={room.GameId}{TournamentQuery()}");
        }
        catch
        {
            await Shell.Current.DisplayAlertAsync("Error", "No se pudo entrar a la sala. Intenta otra vez.", "OK");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");

    private string TournamentQuery() =>
        string.IsNullOrWhiteSpace(TournamentId)
            ? string.Empty
            : $"&tournamentId={Uri.EscapeDataString(TournamentId)}";
}
