using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;
using Roomi.Data.Services;

namespace Roomi.Presentation.Auth.ViewModels;

public partial class SplashViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly FirestoreGameService _gameService;
    private readonly ILocalStorageService _storage;

    public SplashViewModel(IAuthService auth, FirestoreGameService gameService, ILocalStorageService storage)
    {
        _auth = auth;
        _gameService = gameService;
        _storage = storage;
    }

    public async Task InitializeAsync()
    {
        // Seed in background without blocking navigation
        _ = Task.Run(async () => { try { await _gameService.SeedInitialGamesAsync(); } catch { } });

        try
        {
            bool sawOnboarding = _storage.Get<bool>("saw_onboarding");

            if (!sawOnboarding)
            {
                if (Shell.Current is global::Roomi.AppShell appShell)
                    appShell.ShowAuthArea();
                await Shell.Current.GoToAsync($"//{AppRoutes.Onboarding}");
                return;
            }

            if (_auth.IsAuthenticated)
            {
                // Siempre refrescar el token al iniciar la app para evitar expiración (tokens duran 1 hora)
                try { await _auth.RefreshTokenAsync(); } catch { }

                // Forzar re-fetch para no perder un IsAdmin actualizado en Firestore.
                _auth.InvalidateCachedUser();
                var user = await _auth.GetCurrentUserAsync();
                if (user != null)
                {
                    if (user.IsAdmin)
                    {
                        if (Shell.Current is global::Roomi.AppShell appShell)
                            appShell.ShowAdminArea();
                        await Shell.Current.GoToAsync(AppRoutes.AdminDashboard);
                    }
                    else
                    {
                        if (Shell.Current is global::Roomi.AppShell appShell)
                            appShell.ShowPlayerArea();
                        await Shell.Current.GoToAsync(AppRoutes.Home);
                    }
                    return;
                }
            }

            if (Shell.Current is global::Roomi.AppShell welcomeShell)
                welcomeShell.ShowAuthArea();
            await Shell.Current.GoToAsync(AppRoutes.Welcome);
        }
        catch
        {
            if (Shell.Current is global::Roomi.AppShell appShell)
                appShell.ShowAuthArea();
            await Shell.Current.GoToAsync(AppRoutes.Welcome);
        }
    }
}
