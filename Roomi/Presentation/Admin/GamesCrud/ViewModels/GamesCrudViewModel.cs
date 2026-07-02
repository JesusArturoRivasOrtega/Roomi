using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Shared;

namespace Roomi.Presentation.Admin.GamesCrud.ViewModels;

// El CRUD admin solo expone campos cosméticos: nombre, descripción, categoría,
// dificultad, imagenes, color e icono corto. Min/Max jugadores y los modos
// (online/offline/IA) no se exponen porque dependen de la implementación C# de
// cada juego; cambiarlos desde admin causaría crash al arrancar partidas.
public partial class GamesCrudViewModel : ObservableObject
{
    private readonly FirestoreGameService _gameService;
    private bool _hasLoaded;

    [ObservableProperty] private List<GameModel> games = [];
    [ObservableProperty] private GameModel? selectedGame;
    [ObservableProperty] private bool isEditing;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string editName = string.Empty;
    [ObservableProperty] private string editDescription = string.Empty;
    [ObservableProperty] private bool editIsActive = true;
    [ObservableProperty] private string editCoverImage = string.Empty;
    [ObservableProperty] private string editIconImage = string.Empty;
    [ObservableProperty] private string editCoverImageBase64 = string.Empty;
    [ObservableProperty] private string editIconImageBase64 = string.Empty;
    [ObservableProperty] private string editCoverColor = "#7C3AED";
    [ObservableProperty] private string editIcon = "GX";
    [ObservableProperty] private LabeledOption? selectedCategory;
    [ObservableProperty] private LabeledOption? selectedDifficulty;

    // Flags reactivos para la visibilidad de las distintas Image stacks en el
    // editor (foto custom vs asset built-in vs fallback).
    public bool HasCustomCover => !string.IsNullOrWhiteSpace(EditCoverImageBase64);
    public bool ShowDefaultCover => !HasCustomCover;
    public bool HasCustomIcon => !string.IsNullOrWhiteSpace(EditIconImageBase64);
    public bool ShowDefaultIcon => !HasCustomIcon;

    partial void OnEditCoverImageBase64Changed(string value)
    {
        OnPropertyChanged(nameof(HasCustomCover));
        OnPropertyChanged(nameof(ShowDefaultCover));
    }

    partial void OnEditIconImageBase64Changed(string value)
    {
        OnPropertyChanged(nameof(HasCustomIcon));
        OnPropertyChanged(nameof(ShowDefaultIcon));
    }

    public List<LabeledOption> CategoryOptions { get; } =
    [
        new() { Label = "Clásico",    Value = GameConstants.CategoryClassic },
        new() { Label = "Estrategia", Value = GameConstants.CategoryStrategy },
        new() { Label = "Mental",     Value = GameConstants.CategoryMental },
        new() { Label = "Arcade",     Value = GameConstants.CategoryArcade },
        new() { Label = "Acción",     Value = GameConstants.CategoryAction }
    ];

    public List<LabeledOption> DifficultyOptions { get; } =
    [
        new() { Label = "Fácil",  Value = GameConstants.DifficultyEasy },
        new() { Label = "Medio",  Value = GameConstants.DifficultyMedium },
        new() { Label = "Difícil",Value = GameConstants.DifficultyHard }
    ];

    public GamesCrudViewModel(FirestoreGameService gameService)
    {
        _gameService = gameService;
    }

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
            try { await _gameService.SeedInitialGamesAsync(); } catch { }
            Games = await _gameService.GetAllGamesAsync();
            _hasLoaded = true;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private void SelectGame(GameModel game)
    {
        if (game == null) return;
        SelectedGame = game;
        EditName = game.Name;
        EditDescription = game.Description ?? string.Empty;
        SelectedCategory = FindOption(CategoryOptions, game.Category, GameConstants.CategoryClassic);
        SelectedDifficulty = FindOption(DifficultyOptions, game.Difficulty, GameConstants.DifficultyEasy);
        EditIsActive = game.IsActive;
        EditCoverImage = game.CoverImage;
        EditIconImage = game.IconImage;
        EditCoverImageBase64 = game.CoverImageBase64 ?? string.Empty;
        EditIconImageBase64 = game.IconImageBase64 ?? string.Empty;
        EditCoverColor = string.IsNullOrWhiteSpace(game.CoverColor) ? "#7C3AED" : game.CoverColor;
        EditIcon = game.Icon;
        IsEditing = true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedGame == null) return;
        if (string.IsNullOrWhiteSpace(EditName))
        {
            await Shell.Current.DisplayAlertAsync("Datos incompletos", "El nombre del juego es obligatorio.", "OK");
            return;
        }

        IsLoading = true;
        try
        {
            // Solo persistimos los campos cosméticos. El resto (slug, jugadores,
            // modos) lo dejamos como estaba; son contratos con el código del juego.
            await _gameService.EnsureGameInFirestoreAsync(SelectedGame.Id);
            SelectedGame.Name = EditName.Trim();
            SelectedGame.Description = EditDescription?.Trim() ?? string.Empty;
            SelectedGame.Category = SelectedCategory?.Value ?? GameConstants.CategoryClassic;
            SelectedGame.Difficulty = SelectedDifficulty?.Value ?? GameConstants.DifficultyEasy;
            SelectedGame.IsActive = EditIsActive;
            SelectedGame.CoverImage = (EditCoverImage ?? string.Empty).Trim();
            SelectedGame.IconImage = string.IsNullOrWhiteSpace(EditIconImage)
                ? SelectedGame.CoverImage
                : EditIconImage.Trim();
            SelectedGame.CoverImageBase64 = EditCoverImageBase64 ?? string.Empty;
            SelectedGame.IconImageBase64 = EditIconImageBase64 ?? string.Empty;
            SelectedGame.CoverColor = string.IsNullOrWhiteSpace(EditCoverColor) ? "#7C3AED" : EditCoverColor.Trim();
            SelectedGame.Icon = string.IsNullOrWhiteSpace(EditIcon) ? "GX" : EditIcon.Trim();

            var ok = await _gameService.UpdateGameAsync(SelectedGame);
            if (!ok)
            {
                await Shell.Current.DisplayAlertAsync(
                    "No se guardó",
                    "No se pudieron aplicar los cambios. Revisa tu conexión o inicia sesión como admin de nuevo.",
                    "OK");
                return;
            }

            IsEditing = false;
            SelectedGame = null;
            await LoadCoreAsync(true);
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task ToggleActiveAsync(GameModel game)
    {
        if (game == null) return;
        await _gameService.EnsureGameInFirestoreAsync(game.Id);
        game.IsActive = !game.IsActive;
        var ok = await _gameService.UpdateGameAsync(game);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se guardó",
                "No se pudo cambiar el estado. Revisa conexión o sesión admin.", "OK");
        }
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task DeleteAsync(GameModel game)
    {
        if (game == null) return;
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar juego", $"Eliminar '{game.Name}'?", "Eliminar", "Cancelar");
        if (!confirm) return;

        var ok = await _gameService.DeleteGameAsync(game.Id);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se eliminó",
                "No se pudo eliminar el juego. Revisa conexión o sesión admin.", "OK");
            return;
        }
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private async Task ResetToDefaultsAsync(GameModel game)
    {
        if (game == null) return;
        if (!_gameService.IsBuiltInGame(game.Id))
        {
            await Shell.Current.DisplayAlertAsync(
                "No disponible",
                "Solo se pueden restaurar los juegos predeterminados de la app.", "OK");
            return;
        }

        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Restablecer",
            $"¿Volver '{game.Name}' a los valores predeterminados (título, descripción, imagen, color)?",
            "Restablecer", "Cancelar");
        if (!confirm) return;

        var ok = await _gameService.ResetGameToDefaultsAsync(game.Id);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se restableció",
                "No se pudo restablecer el juego. Revisa conexión o sesión admin.", "OK");
            return;
        }
        await LoadCoreAsync(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        SelectedGame = null;
        IsEditing = false;
    }

    [RelayCommand]
    private async Task PickCoverImageAsync()
    {
        var result = await ImagePickerHelper.PickPhotoAsBase64Async(
            "Selecciona la imagen del juego");
        if (result.Cancelled) return;
        if (result.Error != null)
        {
            await Shell.Current.DisplayAlertAsync("Imagen", result.Error, "OK");
            return;
        }
        EditCoverImageBase64 = result.Base64 ?? string.Empty;
    }

    [RelayCommand]
    private void RemoveCoverImage()
    {
        EditCoverImageBase64 = string.Empty;
    }

    [RelayCommand]
    private async Task PickIconImageAsync()
    {
        var result = await ImagePickerHelper.PickPhotoAsBase64Async(
            "Selecciona el icono del juego");
        if (result.Cancelled) return;
        if (result.Error != null)
        {
            await Shell.Current.DisplayAlertAsync("Imagen", result.Error, "OK");
            return;
        }
        EditIconImageBase64 = result.Base64 ?? string.Empty;
    }

    [RelayCommand]
    private void RemoveIconImage()
    {
        EditIconImageBase64 = string.Empty;
    }

    private static LabeledOption FindOption(List<LabeledOption> options, string? value, string fallback)
    {
        var match = options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
        return match ?? options.First(o => string.Equals(o.Value, fallback, StringComparison.OrdinalIgnoreCase));
    }
}
