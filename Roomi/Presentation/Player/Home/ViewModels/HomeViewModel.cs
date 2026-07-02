using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Home.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly FirestoreGameService _gameService;
    private readonly FirestoreTournamentService _tournamentService;
    private readonly FirestoreRankingService _rankingService;
    private readonly IConnectivityService _connectivity;
    private bool _loaded;

    [ObservableProperty] private UserModel currentUser = new() { Avatar = GameConstants.DefaultAvatarId, Username = "Jugador", Level = 1 };
    [ObservableProperty] private List<GameModel> featuredGames = new();
    [ObservableProperty] private List<TournamentModel> activeTournaments = new();
    [ObservableProperty] private List<RankingUserModel> weeklyTop = new();
    [ObservableProperty] private bool isLoading = true;
    [ObservableProperty] private bool isOffline = false;
    [ObservableProperty] private string greeting = "¡Hola, Jugador!";

    public string WinRate => $"{ScoreHelper.WinRate(CurrentUser.Wins, CurrentUser.TotalMatches)}%";
    public string RankTitle => ScoreHelper.GetRankTitle(CurrentUser.Level);

    public bool IsFeaturedGamesEmpty => !IsLoading && FeaturedGames.Count == 0;
    public bool IsTournamentsEmpty => !IsLoading && ActiveTournaments.Count == 0;

    partial void OnFeaturedGamesChanged(List<GameModel> value)
    {
        OnPropertyChanged(nameof(IsFeaturedGamesEmpty));
    }
    partial void OnActiveTournamentsChanged(List<TournamentModel> value)
    {
        OnPropertyChanged(nameof(IsTournamentsEmpty));
    }
    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFeaturedGamesEmpty));
        OnPropertyChanged(nameof(IsTournamentsEmpty));
    }

    public HomeViewModel(IAuthService auth, FirestoreGameService gameService,
        FirestoreTournamentService tournamentService, FirestoreRankingService rankingService,
        IConnectivityService connectivity)
    {
        _auth = auth;
        _gameService = gameService;
        _tournamentService = tournamentService;
        _rankingService = rankingService;
        _connectivity = connectivity;
        IsOffline = !connectivity.IsConnected;
        connectivity.ConnectivityChanged += (_, online) => IsOffline = !online;
    }

    public async Task LoadDataAsync(bool forceRefresh = false)
    {
        if (_loaded && !forceRefresh) return;
        IsLoading = true;
        try
        {
            var userTask = _auth.GetCurrentUserAsync();
            var gamesTask = _gameService.GetActiveGamesAsync();
            var tourTask = _connectivity.IsConnected
                ? _tournamentService.GetActiveTournamentsAsync()
                : Task.FromResult(new List<TournamentModel>());
            var rankTask = _connectivity.IsConnected
                ? _rankingService.GetWeeklyRankingAsync()
                : Task.FromResult<RankingModel?>(null);

            await Task.WhenAll(userTask, gamesTask, tourTask, rankTask);

            var fetched = userTask.Result;
            if (fetched != null)
            {
                CurrentUser = fetched;
                var hour = DateTime.Now.Hour;
                var time = hour < 12 ? "Buenos días" : hour < 18 ? "Buenas tardes" : "Buenas noches";
                Greeting = $"{time}, {CurrentUser.Username}! 👋";
            }

            FeaturedGames = gamesTask.Result.Take(3).ToList();
            ActiveTournaments = tourTask.Result.Take(3).ToList();
            WeeklyTop = rankTask.Result?.Users.Take(3).ToList() ?? new();
            _loaded = true;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task Refresh() => LoadDataAsync(forceRefresh: true);

    [RelayCommand]
    private async Task QuickMatch()
    {
        var games = FeaturedGames.Count > 0 ? FeaturedGames : await _gameService.GetActiveGamesAsync();
        var game = games.FirstOrDefault(g => g.Id == GameConstants.SlugTicTacToe) ?? games.FirstOrDefault();

        if (game == null)
        {
            await Shell.Current.GoToAsync(AppRoutes.GamesCatalog);
            return;
        }

        await Shell.Current.GoToAsync($"{AppRoutes.ModeSelection}?gameId={game.Id}&gameName={Uri.EscapeDataString(game.Name)}");
    }

    [RelayCommand]
    private async Task CreateTournament() =>
        await Shell.Current.GoToAsync(AppRoutes.CreateTournament);

    [RelayCommand]
    private async Task OpenGameDetail(GameModel game) =>
        await Shell.Current.GoToAsync($"{AppRoutes.GameDetail}?gameId={game.Id}");

    [RelayCommand]
    private async Task OpenTournament(TournamentModel tournament) =>
        await Shell.Current.GoToAsync($"{AppRoutes.TournamentDetail}?tournamentId={tournament.Id}");

    [RelayCommand]
    private async Task ViewAllGames() =>
        await Shell.Current.GoToAsync(AppRoutes.GamesCatalog);

    [RelayCommand]
    private async Task ViewAllTournaments() =>
        await Shell.Current.GoToAsync(AppRoutes.Tournaments);

    [RelayCommand]
    private async Task ViewRanking() =>
        await Shell.Current.GoToAsync(AppRoutes.Ranking);

    [RelayCommand]
    private async Task Notifications() =>
        await Shell.Current.GoToAsync(AppRoutes.Notifications);
}
