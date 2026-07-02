using Roomi.Presentation.Player.Ranking.ViewModels;

namespace Roomi.Presentation.Player.Ranking.Views;

public partial class RankingPage : ContentPage
{
    private readonly RankingViewModel _vm;

    public RankingPage(RankingViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await _vm.LoadDataAsync(); } catch { }
    }
}
