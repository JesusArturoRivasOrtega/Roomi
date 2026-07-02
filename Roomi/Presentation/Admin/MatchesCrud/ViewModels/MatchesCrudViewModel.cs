using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Admin.MatchesCrud.ViewModels;

public partial class MatchesCrudViewModel : ObservableObject
{
    private readonly FirestoreMatchService _matchService;
    private bool _hasLoaded;

    [ObservableProperty] private List<MatchModel> matches = [];
    [ObservableProperty] private MatchModel? selectedMatch;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool isEditing;
    [ObservableProperty] private string filterGameId = string.Empty;
    [ObservableProperty] private string editGameId = string.Empty;
    [ObservableProperty] private string editGameName = string.Empty;
    [ObservableProperty] private string editMode = "offline";
    [ObservableProperty] private string editStatus = "finished";
    [ObservableProperty] private string editTournamentId = string.Empty;
    [ObservableProperty] private string editWinnerId = string.Empty;
    [ObservableProperty] private int editDurationSeconds;
    [ObservableProperty] private DateTime editFinishedAt = DateTime.Now;
    [ObservableProperty] private string editPlayer1Uid = string.Empty;
    [ObservableProperty] private string editPlayer1Name = string.Empty;
    [ObservableProperty] private string editPlayer1Result = "loss";
    [ObservableProperty] private int editPlayer1Score;
    [ObservableProperty] private string editPlayer2Uid = string.Empty;
    [ObservableProperty] private string editPlayer2Name = string.Empty;
    [ObservableProperty] private string editPlayer2Result = "loss";
    [ObservableProperty] private int editPlayer2Score;

    public MatchesCrudViewModel(FirestoreMatchService matchService)
    {
        _matchService = matchService;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        await LoadCoreAsync(false);
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadCoreAsync(true);

    private async Task LoadCoreAsync(bool forceRefresh)
    {
        if (IsLoading) return;
        if (_hasLoaded && !forceRefresh) return;

        IsLoading = true;
        try
        {
            Matches = await _matchService.GetAllMatchesAsync();
            _hasLoaded = true;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private void SelectMatch(MatchModel match)
    {
        SelectedMatch = match;
        EditGameId = match.GameId;
        EditGameName = match.GameName;
        EditMode = match.Mode;
        EditStatus = match.Status;
        EditTournamentId = match.TournamentId ?? string.Empty;
        EditWinnerId = match.WinnerId ?? string.Empty;
        EditDurationSeconds = Math.Max(0, match.DurationSeconds);
        EditFinishedAt = match.PlayedAt == default ? DateTime.Now : match.PlayedAt.ToLocalTime();

        var player1 = match.Players.ElementAtOrDefault(0);
        EditPlayer1Uid = player1?.Uid ?? string.Empty;
        EditPlayer1Name = player1?.Username ?? string.Empty;
        EditPlayer1Result = string.IsNullOrWhiteSpace(player1?.Result) ? "loss" : player1.Result;
        EditPlayer1Score = Math.Max(0, player1?.Score ?? 0);

        var player2 = match.Players.ElementAtOrDefault(1);
        EditPlayer2Uid = player2?.Uid ?? string.Empty;
        EditPlayer2Name = player2?.Username ?? string.Empty;
        EditPlayer2Result = string.IsNullOrWhiteSpace(player2?.Result) ? "loss" : player2.Result;
        EditPlayer2Score = Math.Max(0, player2?.Score ?? 0);
        IsEditing = true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedMatch == null) return;
        if (string.IsNullOrWhiteSpace(EditGameId) || string.IsNullOrWhiteSpace(EditGameName))
        {
            await Shell.Current.DisplayAlertAsync("Datos incompletos", "Juego e identificador son obligatorios.", "OK");
            return;
        }

        SelectedMatch.GameId = EditGameId.Trim();
        SelectedMatch.GameName = EditGameName.Trim();
        SelectedMatch.Mode = string.IsNullOrWhiteSpace(EditMode) ? "offline" : EditMode.Trim();
        SelectedMatch.Status = string.IsNullOrWhiteSpace(EditStatus) ? "finished" : EditStatus.Trim();
        SelectedMatch.TournamentId = string.IsNullOrWhiteSpace(EditTournamentId) ? null : EditTournamentId.Trim();
        SelectedMatch.WinnerId = string.IsNullOrWhiteSpace(EditWinnerId) ? null : EditWinnerId.Trim();
        SelectedMatch.DurationSeconds = Math.Max(0, EditDurationSeconds);
        SelectedMatch.FinishedAt = EditFinishedAt == default ? DateTime.UtcNow : EditFinishedAt.ToUniversalTime();

        SelectedMatch.Players = BuildPlayers();
        var ok = await _matchService.UpdateMatchAsync(SelectedMatch);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se guardó", "No se pudieron aplicar los cambios.", "OK");
            return;
        }

        IsEditing = false;
        SelectedMatch = null;
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task DeleteAsync(MatchModel m)
    {
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar", "¿Eliminar esta partida?", "Sí", "No");
        if (!confirm) return;
        await _matchService.DeleteMatchAsync(m.Id);
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        SelectedMatch = null;
        IsEditing = false;
    }

    private List<MatchPlayerModel> BuildPlayers()
    {
        var players = new List<MatchPlayerModel>();

        if (!string.IsNullOrWhiteSpace(EditPlayer1Uid) || !string.IsNullOrWhiteSpace(EditPlayer1Name))
        {
            players.Add(new MatchPlayerModel
            {
                Uid = EditPlayer1Uid.Trim(),
                Username = string.IsNullOrWhiteSpace(EditPlayer1Name) ? "Jugador 1" : EditPlayer1Name.Trim(),
                Result = NormalizeResult(EditPlayer1Result),
                Score = Math.Max(0, EditPlayer1Score)
            });
        }

        if (!string.IsNullOrWhiteSpace(EditPlayer2Uid) || !string.IsNullOrWhiteSpace(EditPlayer2Name))
        {
            players.Add(new MatchPlayerModel
            {
                Uid = EditPlayer2Uid.Trim(),
                Username = string.IsNullOrWhiteSpace(EditPlayer2Name) ? "Jugador 2" : EditPlayer2Name.Trim(),
                Result = NormalizeResult(EditPlayer2Result),
                Score = Math.Max(0, EditPlayer2Score)
            });
        }

        return players;
    }

    private static string NormalizeResult(string value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            "win" or "victoria" or "ganó" or "gano" => "win",
            "draw" or "empate" => "draw",
            "loss" or "derrota" or "perdió" or "perdio" => "loss",
            _ => "loss"
        };
    }
}
