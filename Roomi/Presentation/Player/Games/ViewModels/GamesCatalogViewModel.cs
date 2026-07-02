using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Games.ViewModels;

public partial class CategoryItem : ObservableObject
{
    public string Name { get; init; } = "";
    public string Slug { get; init; } = "";
    [ObservableProperty] private bool isSelected;
}

public partial class GamesCatalogViewModel : ObservableObject
{
    private readonly FirestoreGameService _gameService;
    private List<GameModel> _allGames = new();
    private CancellationTokenSource? _searchCts;
    private bool _loaded;

    [ObservableProperty] private List<GameModel> games = new();
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private string selectedCategory = "Todos";
    [ObservableProperty] private bool isLoading = false;
    [ObservableProperty] private bool isEmpty = false;

    public List<CategoryItem> CategoryItems { get; } = new()
    {
        new CategoryItem { Name = "Todos",      Slug = "Todos",    IsSelected = true },
        new CategoryItem { Name = "Clásico",    Slug = "classic" },
        new CategoryItem { Name = "Estrategia", Slug = "strategy" },
        new CategoryItem { Name = "Mental",     Slug = "mental" },
        new CategoryItem { Name = "Arcade",     Slug = "arcade" },
        new CategoryItem { Name = "Acción",     Slug = "action" },
    };

    public GamesCatalogViewModel(FirestoreGameService gameService)
    {
        _gameService = gameService;
    }

    public async Task LoadGamesAsync(bool forceRefresh = false)
    {
        if (_loaded && !forceRefresh) return;
        IsLoading = true;
        try
        {
            _allGames = await _gameService.GetActiveGamesAsync();
            _loaded = true;
            ApplyFilter();
        }
        finally { IsLoading = false; }
    }

    partial void OnSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var cts = _searchCts;
        _ = Task.Delay(250, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
                MainThread.BeginInvokeOnMainThread(ApplyFilter);
        });
    }

    private void ApplyFilter()
    {
        var filtered = _allGames.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
            filtered = filtered.Where(g =>
                g.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

        if (SelectedCategory != "Todos")
            filtered = filtered.Where(g => g.Category == SelectedCategory);

        Games = filtered.ToList();
        IsEmpty = Games.Count == 0 && !IsLoading;
    }

    [RelayCommand]
    private Task Refresh() => LoadGamesAsync(forceRefresh: true);

    [RelayCommand]
    private async Task OpenGame(GameModel game) =>
        await Shell.Current.GoToAsync($"{AppRoutes.GameDetail}?gameId={game.Id}");

    [RelayCommand]
    private void SelectCategory(string slug)
    {
        SelectedCategory = slug;
        foreach (var item in CategoryItems)
            item.IsSelected = item.Slug == slug;
        ApplyFilter();
    }
}
