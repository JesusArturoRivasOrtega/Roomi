using Roomi.Presentation.Player.Tournaments.ViewModels;

namespace Roomi.Presentation.Player.Tournaments.Views;

public partial class TournamentsPage : ContentPage
{
    private readonly TournamentsViewModel _vm;

    public TournamentsPage(TournamentsViewModel vm)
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
