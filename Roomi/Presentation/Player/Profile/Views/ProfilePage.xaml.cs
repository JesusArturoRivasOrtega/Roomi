using Roomi.Presentation.Player.Profile.ViewModels;

namespace Roomi.Presentation.Player.Profile.Views;

public partial class ProfilePage : ContentPage
{
    private readonly ProfileViewModel _vm;

    public ProfilePage(ProfileViewModel vm)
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
