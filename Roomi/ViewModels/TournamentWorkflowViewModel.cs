using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Services;
using Roomi.Enums;
using Roomi.Models;
using Roomi.Services.Tournaments;

namespace Roomi.ViewModels;

public partial class TournamentWorkflowViewModel : ObservableObject
{
    private readonly ITournamentService _tournamentService;
    private readonly IMatchService _matchService;
    private readonly IRankingService _rankingService;
    private readonly IAuthService _authService;

    [ObservableProperty] private ObservableCollection<Tournament> availableTournaments = [];
    [ObservableProperty] private ObservableCollection<TournamentMatch> matches = [];
    [ObservableProperty] private ObservableCollection<RankingEntry> ranking = [];
    [ObservableProperty] private Tournament? selectedTournament;
    [ObservableProperty] private TournamentMatch? selectedMatch;
    [ObservableProperty] private string tournamentName = "Torneo Gato Roomi";
    [ObservableProperty] private int score;
    [ObservableProperty] private int timeUsed;
    [ObservableProperty] private int errors;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusMessage = string.Empty;

    public TournamentWorkflowViewModel(
        ITournamentService tournamentService,
        IMatchService matchService,
        IRankingService rankingService,
        IAuthService authService)
    {
        _tournamentService = tournamentService;
        _matchService = matchService;
        _rankingService = rankingService;
        _authService = authService;
    }

    [RelayCommand]
    private async Task LoadAvailableTournamentsAsync()
    {
        IsBusy = true;
        try
        {
            var tournaments = await _tournamentService.GetAvailableTournamentsAsync();
            AvailableTournaments = new ObservableCollection<Tournament>(tournaments);
            StatusMessage = $"Torneos disponibles: {tournaments.Count}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreateTournamentAsync()
    {
        var user = await _authService.GetCurrentUserAsync();
        if (user == null)
        {
            StatusMessage = "Inicia sesion para crear torneos.";
            return;
        }

        IsBusy = true;
        try
        {
            var tournament = await _tournamentService.CreateTournamentAsync(new Tournament
            {
                Name = TournamentName,
                Description = "Mejor de 3 con tiempo por turno.",
                CreatorUserId = user.Uid,
                GameType = GameType.Gato,
                TournamentType = TournamentType.BestOfThree,
                GameMode = GameMode.Mixed,
                MaxPlayers = 16,
                Rules = new GameRuleSet
                {
                    BestOf = 3,
                    TurnTimeLimitSeconds = 20,
                    AllowAI = true,
                    AllowHumans = true
                }
            });

            SelectedTournament = tournament;
            StatusMessage = $"Torneo creado: {tournament.Name}";
            await LoadTournamentMatchesAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task JoinTournamentAsync(Tournament? tournament)
    {
        tournament ??= SelectedTournament;
        var user = await _authService.GetCurrentUserAsync();
        if (tournament == null || user == null) return;

        var joined = await _tournamentService.JoinTournamentAsync(tournament.Id, new TournamentPlayer
        {
            Id = user.Uid,
            UserId = user.Uid,
            DisplayName = user.Username,
            Avatar = user.Avatar
        });

        StatusMessage = joined ? "Te uniste al torneo." : "No se pudo unir al torneo.";
    }

    [RelayCommand]
    private async Task StartTournamentAsync()
    {
        if (SelectedTournament == null) return;

        var started = await _tournamentService.StartTournamentAsync(SelectedTournament.Id);
        StatusMessage = started ? "Torneo iniciado." : "No se pudo iniciar el torneo.";

        if (started)
        {
            await LoadTournamentMatchesAsync();
        }
    }

    [RelayCommand]
    private async Task LoadTournamentMatchesAsync()
    {
        if (SelectedTournament == null) return;

        var loadedMatches = await _matchService.GetMatchesByTournamentAsync(SelectedTournament.Id);
        Matches = new ObservableCollection<TournamentMatch>(loadedMatches);
        SelectedMatch = Matches.FirstOrDefault();
    }

    [RelayCommand]
    private async Task SubmitResultAsync()
    {
        var user = await _authService.GetCurrentUserAsync();
        if (user == null || SelectedTournament == null || SelectedMatch == null) return;

        var match = await _matchService.SubmitResultAsync(new TournamentResult
        {
            TournamentId = SelectedTournament.Id,
            MatchId = SelectedMatch.Id,
            GameType = SelectedTournament.GameType,
            PlayerId = user.Uid,
            OpponentId = SelectedMatch.Player1Id == user.Uid ? SelectedMatch.Player2Id : SelectedMatch.Player1Id,
            ResultStatus = PlayerResultStatus.Completed,
            Score = Score,
            TimeUsed = TimeUsed,
            Errors = Errors,
            Attempts = 1,
            Metadata =
            {
                ["final"] = "true",
                ["source"] = "TournamentWorkflowViewModel"
            }
        });

        StatusMessage = match == null
            ? "Resultado rechazado por validacion."
            : $"Resultado guardado. Estado: {match.Status}";

        await LoadRankingAsync();
    }

    [RelayCommand]
    private async Task LoadRankingAsync()
    {
        if (SelectedTournament == null) return;

        var entries = await _rankingService.GetRankingAsync(SelectedTournament.Id);
        Ranking = new ObservableCollection<RankingEntry>(entries);
    }
}
