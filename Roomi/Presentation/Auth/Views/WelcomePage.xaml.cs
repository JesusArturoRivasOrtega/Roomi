using Roomi.Core.Constants;
using Roomi.Core.Services;

namespace Roomi.Presentation.Auth.Views;

public partial class WelcomePage : ContentPage
{
    private readonly IAuthService _auth;
    private readonly ILocalStorageService _storage;
    private CancellationTokenSource? _animCts;

    public WelcomePage(IAuthService auth, ILocalStorageService storage)
    {
        InitializeComponent();
        _auth = auth;
        _storage = storage;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAuthArea();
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

    private async void OnLoginClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync(AppRoutes.Login);

    private async void OnRegisterClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync(AppRoutes.Register);

    private async void OnGuestClicked(object sender, EventArgs e)
    {
        _storage.Set("is_guest", true);
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowPlayerArea();
        await Shell.Current.GoToAsync(AppRoutes.Home);
    }
}
