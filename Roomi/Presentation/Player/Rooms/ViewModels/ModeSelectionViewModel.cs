using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Rooms.ViewModels;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(GameName), "gameName")]
public partial class ModeSelectionViewModel : ObservableObject
{
    private readonly FirestoreGameService _gameService;

    [ObservableProperty] private string gameId = string.Empty;
    [ObservableProperty] private string gameName = string.Empty;
    [ObservableProperty] private string coverImage = "hero_arcade_atlas.png";
    [ObservableProperty] private bool canPlayOnline = true;
    [ObservableProperty] private bool canPlayAi = true;
    [ObservableProperty] private string gameSummary = "Prepara una partida local, contra IA o en linea.";

    public ModeSelectionViewModel(FirestoreGameService gameService)
    {
        _gameService = gameService;
    }

    partial void OnGameIdChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            _ = LoadGameAsync();
    }

    private async Task LoadGameAsync()
    {
        try
        {
            var game = await _gameService.GetGameByIdAsync(GameId);
            if (game == null)
            {
                // No se pudo obtener metadata del juego. Para los juegos que sabemos
                // que SIEMPRE deben soportar online (Gato, Ajedrez, Air Hockey, Tanques,
                // Timbiriche) dejamos los botones visibles para no bloquear al jugador
                // por un fallo transitorio.
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    CanPlayOnline = OnlineGameRoleHelper.IsRequiredOnlineGame(GameId);
                });
                return;
            }

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (string.IsNullOrWhiteSpace(GameName))
                    GameName = game.Name;
                CoverImage = string.IsNullOrWhiteSpace(game.CoverImage) ? "hero_arcade_atlas.png" : game.CoverImage;
                // Forzar online para los juegos que tienen flujo multijugador implementado
                // aunque la metadata de Firestore venga vieja con SupportsOnline=false.
                CanPlayOnline = game.SupportsOnline || OnlineGameRoleHelper.IsRequiredOnlineGame(GameId);
                CanPlayAi = game.SupportsAI || game.MinPlayers == 1;
                GameSummary = game.Description;
            });
        }
        catch
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                // Mantener visible el botón online para juegos que lo soportan por defecto.
                CanPlayOnline = OnlineGameRoleHelper.IsRequiredOnlineGame(GameId);
                CanPlayAi = true;
            });
        }
    }

    [RelayCommand]
    private async Task SelectOfflineAsync()
    {
        await Shell.Current.GoToAsync(
            $"{AppRoutes.OfflineMatchConfig}?gameId={GameId}&gameName={Uri.EscapeDataString(GameName)}&mode={GameConstants.ModeAI}");
    }

    [RelayCommand]
    private async Task SelectLocalAsync()
    {
        await Shell.Current.GoToAsync(
            $"{AppRoutes.OfflineMatchConfig}?gameId={GameId}&gameName={Uri.EscapeDataString(GameName)}&mode={GameConstants.ModeLocalMultiplayer}");
    }

    [RelayCommand]
    private async Task SelectOnlineAsync()
    {
        await Shell.Current.GoToAsync(
            $"{AppRoutes.OnlineMatchConfig}?gameId={GameId}&gameName={Uri.EscapeDataString(GameName)}");
    }

    [RelayCommand]
    private async Task SelectFlappyAsync()
    {
        await Shell.Current.GoToAsync(
            $"{AppRoutes.FlappyBird}?gameId={GameId}");
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");
}
