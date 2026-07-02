using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Data.Services;

namespace Roomi.Presentation.Admin.Reports.ViewModels;

public partial class ReportsViewModel : ObservableObject
{
    private readonly FirestoreUserService _userService;
    private readonly FirestoreMatchService _matchService;
    private readonly FirestoreTournamentService _tournamentService;

    [ObservableProperty] private int totalUsers;
    [ObservableProperty] private int totalMatches;
    [ObservableProperty] private int totalTournaments;
    [ObservableProperty] private int activeRooms;
    [ObservableProperty] private double avgMatchesPerUser;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private List<PlayerRankRow> topPlayers = [];
    [ObservableProperty] private List<GameActivityRow> gameActivity = [];
    private bool _hasLoaded;

    public ReportsViewModel(
        FirestoreUserService userService,
        FirestoreMatchService matchService,
        FirestoreTournamentService tournamentService)
    {
        _userService = userService;
        _matchService = matchService;
        _tournamentService = tournamentService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        await LoadCoreAsync(false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadCoreAsync(true);
    }

    private async Task LoadCoreAsync(bool forceRefresh)
    {
        if (IsLoading) return;
        if (_hasLoaded && !forceRefresh) return;

        IsLoading = true;
        try
        {
            var usersTask = _userService.GetAllUsersAsync();
            var matchesTask = _matchService.GetAllMatchesAsync();
            var tournamentsTask = _tournamentService.GetAllTournamentsAsync();
            await Task.WhenAll(usersTask, matchesTask, tournamentsTask);

            var users = usersTask.Result;
            var matches = matchesTask.Result;
            var tournaments = tournamentsTask.Result;

            TotalUsers = users.Count;
            TotalMatches = matches.Count;
            TotalTournaments = tournaments.Count;
            AvgMatchesPerUser = users.Count > 0
                ? Math.Round((double)matches.Count / users.Count, 1)
                : 0;

            // Top 10 players by XP
            TopPlayers = users
                .OrderByDescending(u => u.Xp)
                .Take(10)
                .Select((u, i) => new PlayerRankRow
                {
                    Position = i + 1,
                    Name = u.Username,
                    Avatar = string.IsNullOrWhiteSpace(u.Avatar) ? "avatar_controller" : u.Avatar,
                    Xp = u.Xp,
                    Level = u.Level,
                    Wins = u.Wins,
                    Medal = $"#{i + 1}",
                    MedalColor = i switch { 0 => "#F59E0B", 1 => "#94A3B8", 2 => "#CD7C54", _ => "#475569" }
                })
                .ToList();

            // Game activity
            var byGame = matches
                .GroupBy(m => m.GameName ?? m.GameId)
                .Select(g => (Name: g.Key, Count: g.Count(),
                    Wins: g.Count(m => m.Players?.Any(p => p.Result == "win") ?? false)))
                .OrderByDescending(x => x.Count)
                .Take(8)
                .ToList();

            int maxCount = byGame.Count > 0 ? byGame.Max(x => x.Count) : 1;
            GameActivity = byGame.Select((x, i) => new GameActivityRow
            {
                Name = x.Name,
                Matches = x.Count,
                BarWidthPx = Math.Max(8, (double)x.Count / maxCount * 240),
                Color = i % 2 == 0 ? "#7C3AED" : "#0EA5E9"
            }).ToList();
            _hasLoaded = true;
        }
        finally { IsLoading = false; }
    }
}

public class PlayerRankRow
{
    public int Position { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Avatar { get; set; } = "avatar_controller";
    public int Xp { get; set; }
    public int Level { get; set; }
    public int Wins { get; set; }
    public string Medal { get; set; } = string.Empty;
    public string MedalColor { get; set; } = "#475569";
    public string XpLabel => $"{Xp:N0} XP";
    public string StatsLabel => $"Nv.{Level} · {Wins} victorias";
}

public class GameActivityRow
{
    public string Name { get; set; } = string.Empty;
    public int Matches { get; set; }
    public double BarWidthPx { get; set; }
    public string Color { get; set; } = "#7C3AED";
    public string MatchesLabel => Matches == 1 ? "1 partida" : $"{Matches} partidas";
}
