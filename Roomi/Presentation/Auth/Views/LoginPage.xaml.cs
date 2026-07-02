using Roomi.Presentation.Auth.ViewModels;

namespace Roomi.Presentation.Auth.Views;

public partial class LoginPage : ContentPage
{
    private CancellationTokenSource? _animCts;

    public LoginPage(LoginViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _animCts = new CancellationTokenSource();
        _ = PulseLogoAsync(_animCts.Token);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _animCts?.Cancel();
    }

    private async Task PulseLogoAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await LogoBorder.ScaleToAsync(1.08, 700, Easing.SinInOut);
            await LogoBorder.ScaleToAsync(1.0, 700, Easing.SinInOut);
        }
    }
}
