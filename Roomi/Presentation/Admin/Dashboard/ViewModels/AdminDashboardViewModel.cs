using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Services;

namespace Roomi.Presentation.Admin.Dashboard.ViewModels;

public partial class AdminDashboardViewModel : ObservableObject
{
    private readonly FirestoreUserService _userService;
    private readonly FirestoreGameService _gameService;
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreTournamentService _tournamentService;
    private readonly IAuthService _auth;

    [ObservableProperty] private int totalUsers;
    [ObservableProperty] private int totalGames;
    [ObservableProperty] private int totalMatches;
    [ObservableProperty] private int totalTournaments;
    [ObservableProperty] private int activeUsers;
    [ObservableProperty] private int blockedUsers;
    [ObservableProperty] private int activeTournaments;
    [ObservableProperty] private int activeGames;
    [ObservableProperty] private bool isLoading = true;
    [ObservableProperty] private string lastUpdated = string.Empty;
    [ObservableProperty] private List<GameStatBar> topGames = [];
    [ObservableProperty] private List<AdminQuickStat> quickStats = [];
    private bool _hasLoaded;

    public AdminDashboardViewModel(FirestoreUserService userService, FirestoreGameService gameService,
        FirestoreMatchService matchService, FirestoreTournamentService tournamentService,
        IAuthService auth)
    {
        _userService = userService;
        _gameService = gameService;
        _matchService = matchService;
        _tournamentService = tournamentService;
        _auth = auth;
    }

    public async Task LoadDataAsync(bool forceRefresh = false)
    {
        if (IsLoading && _hasLoaded) return;
        if (_hasLoaded && !forceRefresh) return;

        IsLoading = true;
        try
        {
            var usersTask = _userService.GetAllUsersAsync();
            var gamesTask = _gameService.GetAllGamesAsync();
            var matchesTask = _matchService.GetAllMatchesAsync();
            var tournamentsTask = _tournamentService.GetAllTournamentsAsync();
            await Task.WhenAll(usersTask, gamesTask, matchesTask, tournamentsTask);

            var users = usersTask.Result;
            var games = gamesTask.Result;
            var matches = matchesTask.Result;
            var tournaments = tournamentsTask.Result;

            TotalUsers = users.Count;
            ActiveUsers = users.Count(u => u.Status == GameConstants.UserActive);
            BlockedUsers = users.Count(u => u.Status == "blocked");
            TotalGames = games.Count;
            ActiveGames = games.Count(g => g.IsActive);
            TotalMatches = matches.Count;
            TotalTournaments = tournaments.Count;
            ActiveTournaments = tournaments.Count(t => t.Status == GameConstants.TournamentActive);

            // Top games by match count
            var matchesByGame = matches
                .GroupBy(m => m.GameName ?? m.GameId)
                .Select(g => (Name: g.Key, Count: g.Count()))
                .OrderByDescending(x => x.Count)
                .Take(6)
                .ToList();

            int maxCount = matchesByGame.Count > 0 ? matchesByGame.Max(x => x.Count) : 1;
            TopGames = matchesByGame.Select((x, i) => new GameStatBar
            {
                Name = x.Name,
                Count = x.Count,
                BarWidth = (double)x.Count / Math.Max(1, maxCount),
                Color = i switch
                {
                    0 => "#A855F7",
                    1 => "#38BDF8",
                    2 => "#34D399",
                    3 => "#FB923C",
                    4 => "#F472B6",
                    _ => "#64748B"
                }
            }).ToList();

            QuickStats = [
                new AdminQuickStat { IconImage = "admin_icon_users.png", Label = "Usuarios activos", Value = ActiveUsers.ToString(), Color = "#22C55E" },
                new AdminQuickStat { IconImage = "admin_icon_panel.png", Label = "Bloqueados", Value = BlockedUsers.ToString(), Color = "#EF4444" },
                new AdminQuickStat { IconImage = "admin_icon_games.png", Label = "Juegos activos", Value = ActiveGames.ToString(), Color = "#A855F7" },
                new AdminQuickStat { IconImage = "admin_icon_tournaments.png", Label = "Torneos activos", Value = ActiveTournaments.ToString(), Color = "#F59E0B" },
            ];

            LastUpdated = $"Actualizado: {DateTime.Now:HH:mm}";
            _hasLoaded = true;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task Refresh() => await LoadDataAsync(true);

    [RelayCommand]
    private async Task GoToUsers() =>
        await Shell.Current.GoToAsync(AppRoutes.UsersCrud);

    [RelayCommand]
    private async Task GoToGames() =>
        await Shell.Current.GoToAsync(AppRoutes.GamesCrud);

    [RelayCommand]
    private async Task GoToTournaments() =>
        await Shell.Current.GoToAsync(AppRoutes.TournamentsCrud);

    [RelayCommand]
    private async Task GoToMatches() =>
        await Shell.Current.GoToAsync(AppRoutes.MatchesCrud);

    [RelayCommand]
    private async Task GoToReports() =>
        await Shell.Current.GoToAsync(AppRoutes.Reports);

    [RelayCommand]
    private async Task Logout()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Cerrar sesión", "¿Seguro que quieres salir del panel admin?", "Sí", "Cancelar");
        if (!confirm) return;

        await _auth.LogoutAsync();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAuthArea();
        await Shell.Current.GoToAsync(AppRoutes.Welcome);
    }
}

public class GameStatBar
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
    public double BarWidth { get; set; }  // 0.0–1.0 ratio
    public double BarWidthPx => Math.Max(8, BarWidth * 260);
    public string Color { get; set; } = "#A855F7";
    public string CountLabel => Count == 1 ? "1 partida" : $"{Count} partidas";
}

public class AdminQuickStat
{
    public string Icon { get; set; } = string.Empty;
    public string IconImage { get; set; } = "admin_icon_panel.png";
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Color { get; set; } = "#A855F7";
}
