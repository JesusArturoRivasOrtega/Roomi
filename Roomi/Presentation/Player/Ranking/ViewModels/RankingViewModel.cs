using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Ranking.ViewModels;

public partial class RankingViewModel : ObservableObject
{
    private readonly FirestoreRankingService _rankingService;
    private readonly FirestoreGameService _gameService;

    [ObservableProperty] private List<RankingUserModel> rankingUsers = new();
    [ObservableProperty] private List<GameModel> games = new();
    [ObservableProperty] private string selectedFilter = "Global";
    [ObservableProperty] private string? selectedGameId;
    [ObservableProperty] private bool isLoading = true;

    public RankingUserModel? FirstPlace => RankingUsers.Count > 0 ? RankingUsers[0] : null;
    public RankingUserModel? SecondPlace => RankingUsers.Count > 1 ? RankingUsers[1] : null;
    public RankingUserModel? ThirdPlace => RankingUsers.Count > 2 ? RankingUsers[2] : null;
    public bool HasFirst => FirstPlace != null;
    public bool HasSecond => SecondPlace != null;
    public bool HasThird => ThirdPlace != null;

    partial void OnRankingUsersChanged(List<RankingUserModel> value)
    {
        OnPropertyChanged(nameof(FirstPlace));
        OnPropertyChanged(nameof(SecondPlace));
        OnPropertyChanged(nameof(ThirdPlace));
        OnPropertyChanged(nameof(HasFirst));
        OnPropertyChanged(nameof(HasSecond));
        OnPropertyChanged(nameof(HasThird));
    }

    public List<string> Filters { get; } = new()
        { "Global", "Semanal", "Por juego" };

    public RankingViewModel(FirestoreRankingService rankingService, FirestoreGameService gameService)
    {
        _rankingService = rankingService;
        _gameService = gameService;
    }

    public async Task LoadDataAsync()
    {
        IsLoading = true;
        try
        {
            Games = await _gameService.GetActiveGamesAsync();
            await LoadRanking();
        }
        finally { IsLoading = false; }
    }

    private async Task LoadRanking()
    {
        RankingModel? ranking = SelectedFilter switch
        {
            "Semanal" => await _rankingService.GetWeeklyRankingAsync(),
            "Por juego" => SelectedGameId != null
                ? await _rankingService.GetGameRankingAsync(SelectedGameId)
                : await _rankingService.GetGlobalRankingAsync(),
            _ => await _rankingService.GetGlobalRankingAsync()
        };
        RankingUsers = ranking?.Users ?? new();
    }

    [RelayCommand]
    private Task Refresh() => LoadDataAsync();

    [RelayCommand]
    private async Task SelectFilter(string filter)
    {
        SelectedFilter = filter;
        await LoadRanking();
    }

    [RelayCommand]
    private async Task SelectGame(string gameId)
    {
        SelectedGameId = gameId;
        SelectedFilter = "Por juego";
        await LoadRanking();
    }
}
