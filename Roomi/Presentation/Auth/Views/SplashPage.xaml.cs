using Roomi.Presentation.Auth.ViewModels;

namespace Roomi.Presentation.Auth.Views;

public partial class SplashPage : ContentPage
{
    private readonly SplashViewModel _vm;

    public SplashPage(SplashViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await _vm.InitializeAsync(); } catch { }
    }
}
