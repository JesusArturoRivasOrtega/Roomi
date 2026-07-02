using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Rooms.ViewModels;

[QueryProperty(nameof(GameId), "gameId")]
[QueryProperty(nameof(GameName), "gameName")]
[QueryProperty(nameof(InitialMode), "mode")]
[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class OfflineMatchConfigViewModel : ObservableObject
{
    private readonly FirestoreGameService _gameService;

    [ObservableProperty] private string gameId = string.Empty;
    [ObservableProperty] private string gameName = string.Empty;
    [ObservableProperty] private string coverImage = "hero_arcade_atlas.png";
    [ObservableProperty] private string player1Name = "Jugador 1";
    [ObservableProperty] private string player2Name = "Jugador 2";
    [ObservableProperty] private bool vsAi = true;
    [ObservableProperty] private string selectedDifficulty = "Normal";
    [ObservableProperty] private string tournamentId = string.Empty;

    public List<string> Difficulties { get; } = ["Fácil", "Normal", "Difícil"];

    public OfflineMatchConfigViewModel(FirestoreGameService gameService)
    {
        _gameService = gameService;
    }

    private string _initialMode = GameConstants.ModeAI;
    public string InitialMode
    {
        get => _initialMode;
        set
        {
            _initialMode = value;
            VsAi = value != GameConstants.ModeLocalMultiplayer;
        }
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
            if (game == null) return;

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (string.IsNullOrWhiteSpace(GameName))
                    GameName = game.Name;
                CoverImage = string.IsNullOrWhiteSpace(game.CoverImage) ? "hero_arcade_atlas.png" : game.CoverImage;
            });
        }
        catch
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
                CoverImage = "hero_arcade_atlas.png");
        }
    }

    [RelayCommand]
    private async Task StartMatchAsync()
    {
        var key = (GameId ?? string.Empty).Replace("_", string.Empty).ToLowerInvariant();
        var route = key switch
        {
            "tictactoe" => AppRoutes.TicTacToe,
            "memorama" => AppRoutes.Memorama,
            "flappybird" => AppRoutes.FlappyBird,
            "timbiriche" => AppRoutes.Timbiriche,
            "tanks" => AppRoutes.Tanks,
            "sudoku" => AppRoutes.Sudoku,
            "chess" => AppRoutes.Chess,
            "wordsearch" => AppRoutes.WordSearch,
            "airhockey" => AppRoutes.AirHockey,
            _ => AppRoutes.TicTacToe
        };

        var mode = VsAi ? GameConstants.ModeAI : GameConstants.ModeLocalMultiplayer;
        var p1 = Uri.EscapeDataString(Player1Name);
        var p2 = Uri.EscapeDataString(VsAi ? "CPU" : Player2Name);
        var difficulty = Uri.EscapeDataString(SelectedDifficulty);
        var tournamentParam = string.IsNullOrWhiteSpace(TournamentId)
            ? string.Empty
            : $"&tournamentId={Uri.EscapeDataString(TournamentId)}";

        await Shell.Current.GoToAsync($"{route}?gameId={GameId}&mode={mode}&player1={p1}&player2={p2}&difficulty={difficulty}{tournamentParam}");
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");
}
