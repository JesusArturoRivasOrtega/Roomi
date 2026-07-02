using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Tournaments.ViewModels;

public partial class SelectableGame : ObservableObject
{
    public GameModel Game { get; }

    [ObservableProperty] private bool isSelected;

    public SelectableGame(GameModel game) => Game = game;

    public string CategoryLabel => Game.CategoryLabel;
    public string ModesLabel => Game.ModesText;
    public string PlayersLabel => Game.PlayersText;
}

public partial class TournamentCategoryFilter : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;

    [ObservableProperty] private bool isSelected;
}

// Etiqueta visible al usuario (español) + valor interno persistido en Firestore.
public class TournamentOption
{
    public string Value { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public override string ToString() => Label;
}

public partial class CreateTournamentViewModel : ObservableObject
{
    private readonly FirestoreTournamentService _tournamentService;
    private readonly FirestoreGameService _gameService;
    private readonly IAuthService _auth;
    private readonly List<SelectableGame> _allSelectableGames = [];

    [ObservableProperty] private string name = string.Empty;
    [ObservableProperty] private string rules = string.Empty;
    [ObservableProperty] private DateTime startDate = DateTime.Now.AddDays(1);
    [ObservableProperty] private DateTime endDate = DateTime.Now.AddDays(8);
    [ObservableProperty] private ObservableCollection<SelectableGame> selectableGames = [];
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private TournamentOption selectedPrivacyOption;
    [ObservableProperty] private string selectedCategory = "all";
    [ObservableProperty] private TournamentOption selectedTournamentTypeOption;
    [ObservableProperty] private TournamentOption selectedGameModeOption;

    public string SelectedPrivacy => SelectedPrivacyOption?.Value ?? "public";
    public string SelectedTournamentType => SelectedTournamentTypeOption?.Value ?? "single_elimination";
    public string SelectedGameMode => SelectedGameModeOption?.Value ?? GameConstants.ModeLocalMultiplayer;
    [ObservableProperty] private int maxParticipants = 16;
    [ObservableProperty] private int maxAttempts = 1;
    [ObservableProperty] private int timeLimitSeconds = 300;
    [ObservableProperty] private int turnTimeLimitSeconds = 30;
    [ObservableProperty] private bool allowAI = true;
    [ObservableProperty] private bool allowHumans = true;

    private string? _editingId;

    public bool IsEditing => _editingId != null;
    public string PageTitle => IsEditing ? "Editar torneo" : "Nuevo torneo";
    public string SubmitButtonText => IsEditing ? "Guardar cambios" : "Crear torneo";

    public List<TournamentOption> PrivacyOptions { get; } =
    [
        new() { Value = "public",  Label = "Público" },
        new() { Value = "private", Label = "Privado" }
    ];
    public List<TournamentOption> TournamentTypeOptions { get; } =
    [
        new() { Value = "single_elimination", Label = "Eliminación directa" },
        new() { Value = "best_of_three",      Label = "Mejor de tres" },
        new() { Value = "score_ranking",      Label = "Ranking por puntaje" },
        new() { Value = "league",             Label = "Liga" }
    ];
    public List<TournamentOption> GameModeOptions { get; } =
    [
        new() { Value = GameConstants.ModeLocalMultiplayer, Label = "Multijugador local" },
        new() { Value = GameConstants.ModeAI,               Label = "Contra IA" },
        new() { Value = "mixed",                            Label = "Mixto" },
        new() { Value = "solo_score",                       Label = "Puntaje individual" }
    ];
    public List<TournamentCategoryFilter> CategoryFilters { get; } =
    [
        new() { Name = "Todos", Slug = "all", IsSelected = true },
        new() { Name = "Clásico", Slug = GameConstants.CategoryClassic },
        new() { Name = "Estrategia", Slug = GameConstants.CategoryStrategy },
        new() { Name = "Mental", Slug = GameConstants.CategoryMental },
        new() { Name = "Arcade", Slug = GameConstants.CategoryArcade },
        new() { Name = "Acción", Slug = GameConstants.CategoryAction }
    ];

    public string SelectedGamesLabel
    {
        get
        {
            var selected = _allSelectableGames.Where(g => g.IsSelected).Select(g => g.Game.Name).ToList();
            return selected.Count == 0 ? "Ningún juego seleccionado" : string.Join(", ", selected);
        }
    }

    public bool HasSelectedGames => _allSelectableGames.Any(g => g.IsSelected);
    public SelectableGame? SelectedGame => _allSelectableGames.FirstOrDefault(g => g.IsSelected);

    public CreateTournamentViewModel(
        FirestoreTournamentService tournamentService,
        FirestoreGameService gameService,
        IAuthService auth)
    {
        _tournamentService = tournamentService;
        _gameService = gameService;
        _auth = auth;
        selectedPrivacyOption = PrivacyOptions[0];
        selectedTournamentTypeOption = TournamentTypeOptions[0];
        selectedGameModeOption = GameModeOptions[0];
    }

    private TournamentOption FindOption(List<TournamentOption> options, string value) =>
        options.FirstOrDefault(o => o.Value == value) ?? options[0];

    private void SetTournamentTypeValue(string value) =>
        SelectedTournamentTypeOption = FindOption(TournamentTypeOptions, value);

    private void SetGameModeValue(string value) =>
        SelectedGameModeOption = FindOption(GameModeOptions, value);

    [RelayCommand]
    private async Task LoadGamesAsync()
    {
        var games = await _gameService.GetAllGamesAsync();
        _allSelectableGames.Clear();
        _allSelectableGames.AddRange(games
            .Where(g => g.IsActive)
            .OrderBy(g => g.Category)
            .ThenBy(g => g.Name)
            .Select(g => new SelectableGame(g)));
        ApplyGameFilter();
    }

    public Task EnsureGamesLoadedAsync() =>
        _allSelectableGames.Count == 0 ? LoadGamesAsync() : Task.CompletedTask;

    public async Task LoadForEditAsync(string tournamentId)
    {
        _editingId = tournamentId;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(SubmitButtonText));

        await EnsureGamesLoadedAsync();
        var tournament = await _tournamentService.GetTournamentAsync(tournamentId);
        if (tournament == null) return;

        Name = tournament.Name;
        Rules = tournament.Rules;
        StartDate = tournament.StartDate;
        EndDate = tournament.EndDate ?? tournament.StartDate.AddDays(7);
        SelectedPrivacyOption = FindOption(PrivacyOptions,
            string.IsNullOrEmpty(tournament.Privacy) ? "public" : tournament.Privacy);
        SetTournamentTypeValue(string.IsNullOrWhiteSpace(tournament.Type) ? "single_elimination" : tournament.Type);
        SetGameModeValue(string.IsNullOrWhiteSpace(tournament.GameMode)
            ? GameConstants.ModeLocalMultiplayer
            : tournament.GameMode);
        MaxParticipants = tournament.MaxParticipants <= 0 ? 16 : tournament.MaxParticipants;
        MaxAttempts = tournament.MaxAttempts <= 0 ? 1 : tournament.MaxAttempts;
        TimeLimitSeconds = tournament.TimeLimitSeconds <= 0 ? 300 : tournament.TimeLimitSeconds;
        TurnTimeLimitSeconds = tournament.TurnTimeLimitSeconds < 0 ? 0 : tournament.TurnTimeLimitSeconds;
        AllowAI = tournament.AllowAI;
        AllowHumans = tournament.AllowHumans;

        foreach (var game in _allSelectableGames)
            game.IsSelected = tournament.GamesIncluded.Contains(game.Game.Id) ||
                              game.Game.Id == tournament.PrimaryGameId;

        ApplyGameFilter();
        NotifySelectedGameChanged();
    }

    [RelayCommand]
    private void ToggleGame(SelectableGame? item)
    {
        if (item == null) return;

        item.IsSelected = !item.IsSelected;
        ApplyDefaultsForSelectedGames();
        NotifySelectedGameChanged();
    }

    [RelayCommand]
    private void SelectCategory(string slug)
    {
        SelectedCategory = slug;
        foreach (var category in CategoryFilters)
            category.IsSelected = category.Slug == slug;
        ApplyGameFilter();
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var chosen = _allSelectableGames.Where(g => g.IsSelected).ToList();
        if (string.IsNullOrWhiteSpace(Name) || chosen.Count == 0)
        {
            await Shell.Current.DisplayAlertAsync("Error",
                "Completa el nombre y selecciona al menos un juego.", "OK");
            return;
        }

        if (EndDate.Date < StartDate.Date)
        {
            await Shell.Current.DisplayAlertAsync("Error",
                "La fecha de fin no puede ser anterior a la fecha de inicio.", "OK");
            return;
        }

        var selectedGames = chosen.Select(g => g.Game).ToList();

        IsBusy = true;
        try
        {
            var user = await _auth.GetCurrentUserAsync();
            if (user == null)
            {
            await Shell.Current.DisplayAlertAsync(
                    "Sesión expirada",
                    "No se encontró tu sesión. Cierra sesión e inicia nuevamente.",
                    "OK");
                return;
            }

            if (IsEditing)
            {
                var existing = await _tournamentService.GetTournamentAsync(_editingId!);
                if (existing == null)
                {
                    await Shell.Current.DisplayAlertAsync("Error", "El torneo ya no existe.", "OK");
                    return;
                }

                ApplyForm(existing, selectedGames);
                var ok = await _tournamentService.UpdateTournamentAsync(existing);
                if (!ok)
                {
                    await Shell.Current.DisplayAlertAsync("Error", "No se pudo guardar.", "OK");
                    return;
                }

                await Shell.Current.GoToAsync("..");
                return;
            }

            var tournament = new TournamentModel
            {
                Id = Guid.NewGuid().ToString("N"),
                CreatedBy = user.Uid,
                Participants =
                [
                    new()
                    {
                        Uid = user.Uid,
                        Username = user.Username,
                        Avatar = user.Avatar,
                        Seed = 1,
                        JoinedAt = DateTime.UtcNow
                    }
                ],
                Status = GameConstants.TournamentDraft,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            ApplyForm(tournament, selectedGames);

            var created = await _tournamentService.CreateTournamentAsync(tournament);
            if (created == null)
            {
                await Shell.Current.DisplayAlertAsync(
                    "Error",
                    "No se pudo crear el torneo. Verifica tu conexión y las reglas de Firebase.",
                    "OK");
                return;
            }

            await Shell.Current.GoToAsync("..");
            await Shell.Current.GoToAsync(
                $"{AppRoutes.TournamentDetail}?tournamentId={created.Id}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task GoBackAsync() => Shell.Current.GoToAsync("..");

    partial void OnStartDateChanged(DateTime value)
    {
        if (EndDate.Date < value.Date)
            EndDate = value.Date.AddDays(7);
    }

    private void ApplyForm(TournamentModel tournament, List<GameModel> games)
    {
        var selectedGames = games
            .Where(g => !string.IsNullOrWhiteSpace(g.Id))
            .GroupBy(g => g.Id)
            .Select(g => g.First())
            .ToList();
        var primaryGame = selectedGames[0];
        var hasSoloScoreGames = selectedGames.Any(IsSoloScoreGame);
        var hasOneVsOneGames = selectedGames.Any(g => !IsSoloScoreGame(g));
        var isMixedGameSet = hasSoloScoreGames && hasOneVsOneGames;

        tournament.Name = Name.Trim();
        tournament.Rules = Rules.Trim();
        tournament.PrimaryGameId = primaryGame.Id;
        tournament.PrimaryGameName = primaryGame.Name;
        tournament.Category = ResolveTournamentCategory(selectedGames);
        tournament.GamesIncluded = selectedGames.Select(g => g.Id).ToList();
        tournament.GameNames = selectedGames.ToDictionary(g => g.Id, g => g.Name);
        tournament.Type = hasSoloScoreGames && !hasOneVsOneGames || isMixedGameSet
            ? "score_ranking"
            : SelectedTournamentType;
        tournament.GameMode = hasSoloScoreGames && !hasOneVsOneGames
            ? "solo_score"
            : isMixedGameSet
                ? "mixed"
                : SelectedGameMode == "solo_score"
                    ? GameConstants.ModeLocalMultiplayer
                    : SelectedGameMode;
        tournament.MaxParticipants = Math.Max(hasOneVsOneGames ? 2 : 1, MaxParticipants);
        tournament.MaxAttempts = Math.Max(1, MaxAttempts);
        tournament.TimeLimitSeconds = Math.Max(0, TimeLimitSeconds);
        tournament.TurnTimeLimitSeconds = Math.Max(0, TurnTimeLimitSeconds);
        tournament.AllowAI = AllowAI && selectedGames.Any(g => g.SupportsAI);
        tournament.AllowHumans = AllowHumans;
        tournament.StartDate = StartDate;
        tournament.EndDate = EndDate.Date;
        tournament.Privacy = SelectedPrivacy;
    }

    private void ApplyGameFilter()
    {
        var filtered = SelectedCategory == "all"
            ? _allSelectableGames
            : _allSelectableGames.Where(g => g.Game.Category == SelectedCategory).ToList();

        SelectableGames = new ObservableCollection<SelectableGame>(filtered);
    }

    private void ApplyDefaultsForSelectedGames()
    {
        var selectedGames = _allSelectableGames.Where(g => g.IsSelected).Select(g => g.Game).ToList();
        if (selectedGames.Count == 0)
            return;

        var soloGames = selectedGames.Where(IsSoloScoreGame).ToList();
        var versusGames = selectedGames.Where(g => !IsSoloScoreGame(g)).ToList();
        var allSoloScore = soloGames.Count == selectedGames.Count;
        var allOneVsOne = versusGames.Count == selectedGames.Count;

        if (allSoloScore)
        {
            SetTournamentTypeValue("score_ranking");
            SetGameModeValue("solo_score");
            MaxParticipants = Math.Max(MaxParticipants, 32);
            MaxAttempts = Math.Max(MaxAttempts, selectedGames.Any(g => NormalizeGameKey(g) == GameConstants.SlugFlappyBird) ? 3 : 2);
            AllowAI = false;
            AllowHumans = true;
            TimeLimitSeconds = selectedGames.Max(DefaultTimeLimitForGame);
            TurnTimeLimitSeconds = 0;
            return;
        }

        if (!allOneVsOne)
        {
            SetTournamentTypeValue("score_ranking");
            SetGameModeValue("mixed");
            MaxParticipants = Math.Max(MaxParticipants, 16);
            MaxAttempts = Math.Max(MaxAttempts, 1);
            AllowAI = selectedGames.Any(g => g.SupportsAI);
            AllowHumans = true;
            TimeLimitSeconds = Math.Max(300, selectedGames.Max(DefaultTimeLimitForGame));
            TurnTimeLimitSeconds = 30;
            return;
        }

        if (SelectedTournamentType == "score_ranking")
            SetTournamentTypeValue("single_elimination");

        SetGameModeValue(selectedGames.Any(g => g.SupportsAI)
            ? GameConstants.ModeAI
            : GameConstants.ModeLocalMultiplayer);
        MaxParticipants = Math.Clamp(MaxParticipants <= 0 ? 16 : MaxParticipants, 2, 64);
        MaxAttempts = 1;
        AllowAI = selectedGames.Any(g => g.SupportsAI);
        AllowHumans = true;
        TimeLimitSeconds = 300;
        TurnTimeLimitSeconds = selectedGames.Any(g => NormalizeGameKey(g) == GameConstants.SlugTicTacToe)
            ? 20
            : selectedGames.Any(g => NormalizeGameKey(g) == GameConstants.SlugTimbiriche)
                ? 25
                : 30;
    }

    private void NotifySelectedGameChanged()
    {
        OnPropertyChanged(nameof(SelectedGamesLabel));
        OnPropertyChanged(nameof(HasSelectedGames));
        OnPropertyChanged(nameof(SelectedGame));
    }

    private static bool IsSoloScoreGame(GameModel game)
    {
        var key = NormalizeGameKey(game);
        return key is GameConstants.SlugFlappyBird or
            GameConstants.SlugMemorama or
            GameConstants.SlugWordSearch or
            GameConstants.SlugSudoku ||
            game.MaxPlayers == 1;
    }

    private static int DefaultTimeLimitForGame(GameModel game)
    {
        return NormalizeGameKey(game) switch
        {
            GameConstants.SlugSudoku => 1800,
            GameConstants.SlugMemorama => 600,
            GameConstants.SlugWordSearch => 600,
            GameConstants.SlugFlappyBird => 180,
            _ => 300
        };
    }

    private static string NormalizeGameKey(GameModel game) =>
        (string.IsNullOrWhiteSpace(game.Id) ? game.Slug : game.Id)
        .Replace("-", "_")
        .ToLowerInvariant();

    private static string ResolveTournamentCategory(List<GameModel> games)
    {
        var categories = games
            .Select(g => g.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct()
            .ToList();

        return categories.Count == 1 ? categories[0] : "multi";
    }
}
