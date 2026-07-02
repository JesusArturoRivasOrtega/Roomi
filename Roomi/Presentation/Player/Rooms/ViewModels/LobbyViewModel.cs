using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Firebase;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Rooms.ViewModels;

[QueryProperty(nameof(RoomId), "roomId")]
[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class LobbyViewModel : ObservableObject, IDisposable
{
    private readonly FirestoreRoomService _roomService;
    private readonly FirebaseRealtimeService _realtimeService;
    private readonly IAuthService _auth;

    [ObservableProperty] private string roomId = string.Empty;
    [ObservableProperty] private string gameId = string.Empty;
    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private RoomModel? room;
    [ObservableProperty] private bool isHost;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusMessage = "Esperando jugadores...";
    [ObservableProperty] private List<string> playerNames = [];

    private IDisposable? _listener;
    private CancellationTokenSource? _pollCts;
    private string? _currentUid;
    private bool _isNavigating;
    private bool _isStarting;

    public bool CanStartGame => Room?.Participants.Count >= Room?.MaxPlayers;
    public string RoomCode => string.IsNullOrWhiteSpace(Room?.Code) ? RoomId : Room.Code;

    public LobbyViewModel(FirestoreRoomService roomService, FirebaseRealtimeService realtimeService, IAuthService auth)
    {
        _roomService = roomService;
        _realtimeService = realtimeService;
        _auth = auth;
    }

    partial void OnRoomIdChanged(string value)
    {
        if (!string.IsNullOrEmpty(value))
            _ = InitAsync();
    }

    partial void OnRoomChanged(RoomModel? value)
    {
        OnPropertyChanged(nameof(CanStartGame));
        OnPropertyChanged(nameof(RoomCode));
    }

    partial void OnIsHostChanged(bool value) => OnPropertyChanged(nameof(CanStartGame));
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanStartGame));

    private async Task InitAsync()
    {
        var user = await _auth.GetCurrentUserAsync();
        _currentUid = user?.Uid;

        Room = await _roomService.GetRoomAsync(RoomId);
        if (Room == null) return;

        if (string.IsNullOrWhiteSpace(GameId))
            GameId = Room.GameId;

        IsHost = Room.OwnerId == _currentUid;
        RefreshPlayers();
        if (Room.Status == GameConstants.RoomPlaying)
        {
            await NavigateToGameAsync();
            return;
        }
        TryAutoStart(Room);

        _listener?.Dispose();
        _listener = _realtimeService.Listen<RoomModel>(
            $"rooms/{RoomId}",
            updated =>
            {
                if (updated == null) return;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    Room = updated;
                    RefreshPlayers();
                    if (updated.Status == GameConstants.RoomPlaying)
                        _ = NavigateToGameAsync();
                    else
                        TryAutoStart(updated);
                });
            });

        StartPollingFallback();
    }

    private void RefreshPlayers()
    {
        if (Room == null) return;
        PlayerNames = Room.Participants.Select(p => $"{p.Avatar} {p.Username}").ToList();
        int current = Room.Participants.Count;
        int max = Room.MaxPlayers;
        StatusMessage = Room.Status == GameConstants.RoomPlaying || current >= max
            ? "Sala completa. Iniciando partida..."
            : $"{current}/{max} jugadores conectados...";
    }

    [RelayCommand]
    private async Task StartGameAsync()
    {
        if (!CanStartGame)
        {
            StatusMessage = "Espera a que la sala esté completa.";
            return;
        }

        IsBusy = true;
        try
        {
            await _roomService.StartMatchAsync(RoomId);
            await NavigateToGameAsync();
        }
        finally { IsBusy = false; }
    }

    private void TryAutoStart(RoomModel room)
    {
        if (_isStarting || _isNavigating) return;
        if (room.Status != GameConstants.RoomWaiting) return;
        if (room.Participants.Count < room.MaxPlayers) return;

        _isStarting = true;
        IsBusy = true;
        StatusMessage = "Sala completa. Iniciando partida...";
        _ = Task.Run(async () =>
        {
            try
            {
                await _roomService.StartMatchAsync(RoomId);
            }
            finally
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    IsBusy = false;
                    _isStarting = false;
                });
            }
        });
    }

    private void StartPollingFallback()
    {
        _pollCts?.Cancel();
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested && !_isNavigating)
            {
                try
                {
                    await Task.Delay(750, token);
                    var updated = await _roomService.GetRoomAsync(RoomId);
                    if (updated == null) continue;

                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        Room = updated;
                        RefreshPlayers();
                        if (updated.Status == GameConstants.RoomPlaying)
                            _ = NavigateToGameAsync();
                        else
                            TryAutoStart(updated);
                    });
                }
                catch (OperationCanceledException) { return; }
                catch { }
            }
        }, token);
    }

    private async Task NavigateToGameAsync()
    {
        if (_isNavigating) return;
        _isNavigating = true;

        var room = Room ?? await _roomService.GetRoomAsync(RoomId);
        if (room != null)
        {
            Room = room;
            if (string.IsNullOrWhiteSpace(GameId))
                GameId = room.GameId;
        }

        var playerNumber = OnlineGameRoleHelper.ResolvePlayerNumber(room, _currentUid);
        var role = Uri.EscapeDataString(OnlineGameRoleHelper.RoleFor(GameId, playerNumber));
        var route = OnlineGameRoleHelper.RouteForGame(GameId);
        var tournamentQuery = string.IsNullOrWhiteSpace(TournamentId)
            ? string.Empty
            : $"&tournamentId={Uri.EscapeDataString(TournamentId)}";

        var ownerName = room?.Participants.FirstOrDefault(p => p.Uid == room.OwnerId)?.Username
                        ?? "Jugador 1";
        var guestName = room?.Participants.FirstOrDefault(p => p.Uid != room.OwnerId)?.Username
                        ?? "Jugador 2";
        var playerQuery =
            $"&player1={Uri.EscapeDataString(ownerName)}&player2={Uri.EscapeDataString(guestName)}";

        Dispose();
        await Shell.Current.GoToAsync(
            $"{route}?gameId={GameId}&mode={GameConstants.ModeOnline}&roomId={RoomId}&playerNumber={playerNumber}&role={role}{playerQuery}{tournamentQuery}");
    }

    [RelayCommand]
    private async Task LeaveRoomAsync()
    {
        if (_currentUid == null) return;
        await _roomService.LeaveRoomAsync(RoomId, _currentUid);
        await Shell.Current.GoToAsync("../..");
    }

    public void Dispose()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
        _listener?.Dispose();
        _listener = null;
    }
}
