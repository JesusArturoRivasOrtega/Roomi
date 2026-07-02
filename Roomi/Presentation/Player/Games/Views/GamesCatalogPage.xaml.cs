using Roomi.Presentation.Player.Games.ViewModels;

namespace Roomi.Presentation.Player.Games.Views;

public partial class GamesCatalogPage : ContentPage
{
    private readonly GamesCatalogViewModel _vm;

    public GamesCatalogPage(GamesCatalogViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await _vm.LoadGamesAsync(forceRefresh: true); } catch { }
    }
}
