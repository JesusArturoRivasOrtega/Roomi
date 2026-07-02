using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Shared;

namespace Roomi.Presentation.Admin.TournamentsCrud.ViewModels;

// El CRUD de torneos del admin solo expone campos SEGUROS de editar: nombre,
// reglas/descripción, categoría, privacidad, visibilidad, máx. participantes y
// fechas. La configuración de juegos incluidos, tipo, modo, participantes y
// rondas la crea/actualiza el flujo de "Crear torneo" del jugador o se calcula
// internamente — editarlos a mano corrompe el estado del torneo.
public partial class TournamentsCrudViewModel : ObservableObject
{
    private readonly FirestoreTournamentService _tournamentService;
    private List<TournamentModel> _allTournaments = [];
    private bool _hasLoaded;

    [ObservableProperty] private List<TournamentModel> tournaments = [];
    [ObservableProperty] private TournamentModel? selectedTournament;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool isEditing;
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private string editName = string.Empty;
    [ObservableProperty] private string editRules = string.Empty;
    [ObservableProperty] private bool editIsVisible = true;
    [ObservableProperty] private int editMaxParticipants = 16;
    [ObservableProperty] private DateTime editStartDate = DateTime.Now;
    [ObservableProperty] private DateTime editEndDate = DateTime.Now.AddDays(7);
    [ObservableProperty] private LabeledOption? selectedCategory;
    [ObservableProperty] private LabeledOption? selectedPrivacy;

    public List<LabeledOption> CategoryOptions { get; } =
    [
        new() { Label = "Clásico",    Value = GameConstants.CategoryClassic },
        new() { Label = "Estrategia", Value = GameConstants.CategoryStrategy },
        new() { Label = "Mental",     Value = GameConstants.CategoryMental },
        new() { Label = "Arcade",     Value = GameConstants.CategoryArcade },
        new() { Label = "Acción",     Value = GameConstants.CategoryAction }
    ];

    public List<LabeledOption> PrivacyOptions { get; } =
    [
        new() { Label = "Público", Value = "public" },
        new() { Label = "Privado", Value = "private" }
    ];

    public TournamentsCrudViewModel(FirestoreTournamentService tournamentService)
    {
        _tournamentService = tournamentService;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private Task LoadAsync() => LoadCoreAsync(false);

    [RelayCommand]
    private Task RefreshAsync() => LoadCoreAsync(true);

    private async Task LoadCoreAsync(bool forceRefresh)
    {
        if (IsLoading && !forceRefresh) return;
        if (_hasLoaded && !forceRefresh) return;

        IsLoading = true;
        try
        {
            _allTournaments = await _tournamentService.GetAllTournamentsAsync();
            _hasLoaded = true;
            ApplyFilter();
        }
        finally { IsLoading = false; }
    }

    private void ApplyFilter()
    {
        Tournaments = string.IsNullOrWhiteSpace(SearchText)
            ? _allTournaments.ToList()
            : _allTournaments
                .Where(t => t.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
                .ToList();
    }

    [RelayCommand]
    private void Edit(TournamentModel tournament)
    {
        if (tournament == null) return;
        SelectedTournament = tournament;
        EditName = tournament.Name;
        EditRules = tournament.Rules;
        SelectedCategory = FindOption(CategoryOptions, tournament.Category, GameConstants.CategoryClassic);
        SelectedPrivacy = FindOption(PrivacyOptions, tournament.Privacy, "public");
        EditIsVisible = tournament.IsVisible;
        EditMaxParticipants = Math.Max(1, tournament.MaxParticipants);
        EditStartDate = ToLocalDate(tournament.StartDate);
        EditEndDate = ToLocalDate(tournament.EndDate ?? tournament.StartDate.AddDays(7));
        IsEditing = true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedTournament == null) return;
        if (string.IsNullOrWhiteSpace(EditName))
        {
            await Shell.Current.DisplayAlertAsync("Datos incompletos", "El nombre del torneo es obligatorio.", "OK");
            return;
        }

        SelectedTournament.Name = EditName.Trim();
        SelectedTournament.Rules = EditRules?.Trim() ?? string.Empty;
        SelectedTournament.Category = SelectedCategory?.Value ?? GameConstants.CategoryClassic;
        SelectedTournament.Privacy = SelectedPrivacy?.Value ?? "public";
        SelectedTournament.IsVisible = EditIsVisible;
        SelectedTournament.MaxParticipants = Math.Max(1, EditMaxParticipants);
        SelectedTournament.StartDate = EditStartDate.ToUniversalTime();
        SelectedTournament.EndDate = EditEndDate.ToUniversalTime();

        var ok = await _tournamentService.UpdateTournamentAsync(SelectedTournament);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se guardó", "No se pudieron aplicar los cambios.", "OK");
            return;
        }

        IsEditing = false;
        SelectedTournament = null;
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        SelectedTournament = null;
        IsEditing = false;
    }

    [RelayCommand]
    private async Task DeleteAsync(TournamentModel tournament)
    {
        if (tournament == null) return;
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar", $"¿Eliminar torneo '{tournament.Name}'?", "Eliminar", "Cancelar");
        if (!confirm) return;

        await _tournamentService.DeleteTournamentAsync(tournament.Id);
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task StartTournamentAsync(TournamentModel tournament)
    {
        if (tournament == null) return;
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Iniciar torneo", $"¿Iniciar '{tournament.Name}'?", "Sí", "No");
        if (!confirm) return;

        var ok = await _tournamentService.StartTournamentAsync(tournament.Id);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync(
                "No se pudo iniciar",
                "Revisa que tenga jugadores suficientes y una configuración válida.",
                "OK");
            return;
        }

        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task PauseTournamentAsync(TournamentModel tournament)
    {
        if (tournament == null) return;
        await _tournamentService.SetStatusAsync(tournament.Id, GameConstants.TournamentDraft);
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task FinishTournamentAsync(TournamentModel tournament)
    {
        if (tournament == null) return;
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Finalizar torneo", $"¿Marcar '{tournament.Name}' como finalizado?", "Sí", "No");
        if (!confirm) return;

        await _tournamentService.SetStatusAsync(tournament.Id, GameConstants.TournamentFinished);
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task ToggleVisibilityAsync(TournamentModel tournament)
    {
        if (tournament == null) return;
        await _tournamentService.SetVisibilityAsync(tournament.Id, !tournament.IsVisible);
        await LoadCoreAsync(true);
    }

    private static LabeledOption FindOption(List<LabeledOption> options, string? value, string fallback)
    {
        var match = options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
        return match ?? options.First(o => string.Equals(o.Value, fallback, StringComparison.OrdinalIgnoreCase));
    }

    private static DateTime ToLocalDate(DateTime value)
    {
        if (value == default) return DateTime.Now;
        return value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
    }
}
