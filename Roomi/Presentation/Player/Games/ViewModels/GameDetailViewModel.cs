using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Games.ViewModels;

[QueryProperty(nameof(GameId), "gameId")]
public partial class GameDetailViewModel : ObservableObject
{
    private readonly FirestoreGameService _gameService;
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreRankingService _rankingService;

    [ObservableProperty] private string gameId = string.Empty;
    [ObservableProperty] private GameModel? game;
    [ObservableProperty] private List<MatchModel> recentMatches = new();
    [ObservableProperty] private List<RankingUserModel> topPlayers = new();
    [ObservableProperty] private bool isLoading = true;
    [ObservableProperty] private bool isFavorite = false;

    public bool CanCreateOnline => Game?.SupportsOnline == true;

    public GameDetailViewModel(FirestoreGameService gameService,
        FirestoreMatchService matchService, FirestoreRankingService rankingService)
    {
        _gameService = gameService;
        _matchService = matchService;
        _rankingService = rankingService;
    }

    partial void OnGameIdChanged(string value)
    {
        if (!string.IsNullOrEmpty(value))
            _ = LoadDataAsync();
    }

    partial void OnGameChanged(GameModel? value)
    {
        OnPropertyChanged(nameof(CanCreateOnline));
    }

    public async Task LoadDataAsync()
    {
        IsLoading = true;
        try
        {
            Game = await _gameService.GetGameByIdAsync(GameId);
            if (Game == null) return;

            var ranking = await _rankingService.GetGameRankingAsync(GameId);
            TopPlayers = ranking?.Users.Take(5).ToList() ?? new();

            var matches = await _matchService.GetGameMatchesAsync(GameId);
            RecentMatches = matches.Take(5).ToList();
        }
        catch
        {
            Game = null;
            TopPlayers = [];
            RecentMatches = [];
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task Refresh() => LoadDataAsync();

    [RelayCommand]
    private async Task PlayNow()
    {
        if (Game == null) return;
        var name = Uri.EscapeDataString(Game?.Name ?? string.Empty);
        await Shell.Current.GoToAsync($"{AppRoutes.ModeSelection}?gameId={GameId}&gameName={name}");
    }

    [RelayCommand]
    private async Task CreateMatch()
    {
        if (Game?.SupportsOnline != true) return;
        var name = Uri.EscapeDataString(Game?.Name ?? string.Empty);
        await Shell.Current.GoToAsync($"{AppRoutes.OnlineMatchConfig}?gameId={GameId}&gameName={name}");
    }

    [RelayCommand]
    private void ToggleFavorite() => IsFavorite = !IsFavorite;

    [RelayCommand]
    private async Task GoBack() => await Shell.Current.GoToAsync("..");
}
