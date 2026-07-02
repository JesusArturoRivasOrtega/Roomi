using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Tournaments.ViewModels;

public partial class TournamentsViewModel : ObservableObject
{
    private readonly FirestoreTournamentService _tournamentService;

    [ObservableProperty] private List<TournamentModel> activeTournaments = new();
    [ObservableProperty] private List<TournamentModel> pastTournaments = new();
    [ObservableProperty] private bool isLoading = false;

    public bool IsActiveTournamentsEmpty => !IsLoading && ActiveTournaments.Count == 0;
    public bool HasActiveTournaments => !IsActiveTournamentsEmpty;

    partial void OnActiveTournamentsChanged(List<TournamentModel> value) =>
        OnPropertyChanged(nameof(IsActiveTournamentsEmpty));
    partial void OnIsLoadingChanged(bool value) =>
        OnPropertyChanged(nameof(IsActiveTournamentsEmpty));

    public TournamentsViewModel(FirestoreTournamentService tournamentService)
    {
        _tournamentService = tournamentService;
    }

    private bool _loading;
    public async Task LoadDataAsync()
    {
        if (_loading) return;
        _loading = true;
        IsLoading = true;
        try
        {
            var all = await _tournamentService.GetAllTournamentsAsync();
            // Filtrar torneos ocultos por admin: los jugadores NO los ven.
            var visible = all.Where(t => t.IsVisible).ToList();

            // Incluir "draft" y "active" en la sección de torneos activos/disponibles
            ActiveTournaments = visible
                .Where(t => t.Status == GameConstants.TournamentActive || t.Status == GameConstants.TournamentDraft)
                .OrderByDescending(t => t.IsActive)  // activos primero
                .ThenByDescending(t => t.UpdatedAt)
                .ToList();
            PastTournaments = visible.Where(t => t.IsFinished).OrderByDescending(t => t.UpdatedAt).Take(10).ToList();
        }
        finally { IsLoading = false; _loading = false; }
    }

    [RelayCommand]
    private Task Refresh() => LoadDataAsync();

    [RelayCommand]
    private async Task CreateTournament() =>
        await Shell.Current.GoToAsync(AppRoutes.CreateTournament);

    [RelayCommand]
    private async Task OpenTournament(TournamentModel tournament) =>
        await Shell.Current.GoToAsync($"{AppRoutes.TournamentDetail}?tournamentId={tournament.Id}");
}
