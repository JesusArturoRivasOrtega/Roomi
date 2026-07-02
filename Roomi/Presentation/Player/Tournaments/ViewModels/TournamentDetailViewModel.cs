using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Tournaments.ViewModels;

public partial class TournamentDetailViewModel : ObservableObject, IQueryAttributable
{
    private readonly FirestoreTournamentService _tournamentService;
    private readonly FirestoreGameService _gameService;
    private readonly IAuthService _auth;

    [ObservableProperty] private string tournamentId = string.Empty;
    [ObservableProperty] private TournamentModel? tournament;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool isHost;
    [ObservableProperty] private bool isJoined;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool loadFailed;
    [ObservableProperty] private List<GameModel> tournamentGames = new();
    [ObservableProperty] private List<TournamentParticipantModel> standings = new();
    [ObservableProperty] private List<TournamentRoundModel> rounds = new();

    public bool ShowContent      => !IsLoading && !LoadFailed;
    public bool CanPlayTournament => Tournament?.Status == GameConstants.TournamentActive && IsJoined;
    public bool CanStartTournament => IsHost &&
        Tournament?.Status != GameConstants.TournamentActive &&
        Tournament?.Status != GameConstants.TournamentFinished &&
        Tournament?.Status != GameConstants.TournamentCancelled;
    public bool CanEditTournament => IsHost &&
        Tournament?.Status != GameConstants.TournamentFinished &&
        Tournament?.Status != GameConstants.TournamentCancelled;
    public bool CanDeleteTournament => IsHost && Tournament != null;
    public bool CanJoinTournament => !IsJoined &&
        Tournament?.Status != GameConstants.TournamentFinished &&
        Tournament?.Status != GameConstants.TournamentActive &&
        Tournament?.IsFull != true;

    public TournamentDetailViewModel(
        FirestoreTournamentService tournamentService,
        FirestoreGameService gameService,
        IAuthService auth)
    {
        _tournamentService = tournamentService;
        _gameService = gameService;
        _auth = auth;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("tournamentId", out var val))
            TournamentId = val?.ToString() ?? string.Empty;
    }

    partial void OnTournamentIdChanged(string value)
    {
        if (!string.IsNullOrEmpty(value))
            _ = LoadAsync();
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowContent));
    partial void OnLoadFailedChanged(bool value) => OnPropertyChanged(nameof(ShowContent));

    partial void OnTournamentChanged(TournamentModel? value)
    {
        OnPropertyChanged(nameof(CanPlayTournament));
        OnPropertyChanged(nameof(CanStartTournament));
        OnPropertyChanged(nameof(CanEditTournament));
        OnPropertyChanged(nameof(CanDeleteTournament));
        OnPropertyChanged(nameof(CanJoinTournament));
    }

    partial void OnIsJoinedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPlayTournament));
        OnPropertyChanged(nameof(CanJoinTournament));
    }

    partial void OnIsHostChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartTournament));
        OnPropertyChanged(nameof(CanEditTournament));
        OnPropertyChanged(nameof(CanDeleteTournament));
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (string.IsNullOrEmpty(TournamentId)) return;
        LoadFailed = false;
        IsLoading = true;
        try
        {
            Tournament = await _tournamentService.GetTournamentAsync(TournamentId);
            if (Tournament == null)
            {
                LoadFailed = true;
                return;
            }

            var user = await _auth.GetCurrentUserAsync();
            if (user == null) return;

            IsHost   = Tournament.CreatedBy == user.Uid;
            IsJoined = Tournament.Participants.Any(p => p.Uid == user.Uid);

            Standings = Tournament.Participants
                .OrderByDescending(p => p.Points)
                .ThenByDescending(p => p.Score)
                .ThenByDescending(p => p.Wins)
                .ThenBy(p => p.Losses)
                .ToList();
            Rounds = Tournament.Rounds
                .OrderBy(r => r.RoundNumber)
                .ToList();

            var allGames = await _gameService.GetAllGamesAsync();
            var gameIds = Tournament.GamesIncluded.Count > 0
                ? Tournament.GamesIncluded
                : [Tournament.PrimaryGameId];
            TournamentGames = gameIds
                .Select(id => allGames.FirstOrDefault(g => g.Id == id || g.Slug == id))
                .Where(g => g != null)
                .Select(g => g!)
                .ToList();
        }
        catch
        {
            LoadFailed = true;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task JoinAsync()
    {
        var user = await _auth.GetCurrentUserAsync();
        if (user == null || Tournament == null) return;

        IsBusy = true;
        try
        {
            var participant = new TournamentParticipantModel
            {
                Uid = user.Uid,
                Username = user.Username,
                Avatar = user.Avatar
            };

            var ok = await _tournamentService.JoinTournamentAsync(TournamentId, participant);
            if (ok)
            {
                IsJoined = true;
                Tournament.Participants.Add(participant);
                Standings = Tournament.Participants
                    .OrderByDescending(p => p.Points)
                    .ThenByDescending(p => p.Score)
                    .ThenByDescending(p => p.Wins)
                    .ThenBy(p => p.Losses)
                    .ToList();
                await Shell.Current.DisplayAlertAsync("¡Listo!", "Te has unido al torneo.", "OK");
            }
            else
            {
                await Shell.Current.DisplayAlertAsync(
                    "Error",
                    "No se pudo unir al torneo. Verifica tu conexión.",
                    "OK");
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (!IsHost) return;

        IsBusy = true;
        try
        {
            var user = await _auth.GetCurrentUserAsync();
            if (user != null && Tournament?.Participants.Any(p => p.Uid == user.Uid) == false)
            {
                await _tournamentService.JoinTournamentAsync(TournamentId, new TournamentParticipantModel
                {
                    Uid = user.Uid,
                    Username = user.Username,
                    Avatar = user.Avatar
                });
            }

            var ok = await _tournamentService.StartTournamentAsync(TournamentId);
            if (!ok)
            {
                await Shell.Current.DisplayAlertAsync(
                    "No se pudo iniciar",
                    "El torneo necesita jugadores suficientes y reglas válidas.",
                    "OK");
                return;
            }

            await Shell.Current.DisplayAlertAsync("Torneo iniciado", "El torneo ha comenzado.", "OK");
            await LoadAsync();
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task EditAsync()
    {
        if (!CanEditTournament || Tournament == null) return;
        await Shell.Current.GoToAsync($"{AppRoutes.CreateTournament}?tournamentId={Uri.EscapeDataString(TournamentId)}");
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!CanDeleteTournament || Tournament == null) return;

        var confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar torneo",
            $"¿Seguro que quieres eliminar '{Tournament.Name}'? Esta acción no se puede deshacer.",
            "Eliminar",
            "Cancelar");
        if (!confirm) return;

        IsBusy = true;
        try
        {
            var ok = await _tournamentService.DeleteTournamentAsync(TournamentId);
            if (!ok)
            {
                await Shell.Current.DisplayAlertAsync(
                    "No se pudo eliminar",
                    "Verifica tu conexión e intenta de nuevo.",
                    "OK");
                return;
            }

            await Shell.Current.DisplayAlertAsync("Torneo eliminado", "El torneo fue eliminado.", "OK");
            await Shell.Current.GoToAsync("..");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PlayTournamentGame(GameModel? game)
    {
        if (game == null || Tournament == null) return;

        if (!CanPlayTournament)
        {
            await Shell.Current.DisplayAlertAsync(
                "Torneo no disponible",
                "Únete al torneo y espera a que esté activo para jugar partidas puntuables.",
                "OK");
            return;
        }

        var selectedMode = await SelectPlayableModeAsync(game);
        if (selectedMode == null) return;

        var name = Uri.EscapeDataString(game.Name);
        var tournamentIdParam = Uri.EscapeDataString(TournamentId);

        if (selectedMode == GameConstants.ModeOnline)
        {
            await Shell.Current.GoToAsync(
                $"{AppRoutes.OnlineMatchConfig}?gameId={game.Id}&gameName={name}&tournamentId={tournamentIdParam}");
            return;
        }

        await Shell.Current.GoToAsync(
            $"{AppRoutes.OfflineMatchConfig}?gameId={game.Id}&gameName={name}&mode={selectedMode}&tournamentId={tournamentIdParam}");
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");

    private async Task<string?> SelectPlayableModeAsync(GameModel game)
    {
        if (Tournament?.GameMode == "solo_score" || game.MaxPlayers == 1)
            return GameConstants.ModeAI;

        var options = new List<string>();
        if (game.SupportsAI && Tournament?.AllowAI == true)
            options.Add("Contra IA");
        if (game.MaxPlayers >= 2 && Tournament?.AllowHumans == true)
            options.Add("Vs jugador local");
        if (game.SupportsOnline && Tournament?.AllowHumans == true)
            options.Add("En línea");

        if (options.Count == 0)
        {
            await Shell.Current.DisplayAlertAsync(
                "Sin modo disponible",
                "El torneo no permite modos jugables para este juego.",
                "OK");
            return null;
        }

        if (options.Count == 1)
            return ToMode(options[0]);

        var choice = await Shell.Current.DisplayActionSheetAsync(
            "Elige modo puntuable",
            "Cancelar",
            null,
            options.ToArray());

        return choice == "Cancelar" ? null : ToMode(choice);
    }

    private static string ToMode(string label) => label switch
    {
        "Contra IA" => GameConstants.ModeAI,
        "En línea" => GameConstants.ModeOnline,
        _ => GameConstants.ModeLocalMultiplayer
    };
}
