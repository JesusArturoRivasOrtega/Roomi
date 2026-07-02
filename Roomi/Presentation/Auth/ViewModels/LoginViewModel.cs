using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;

namespace Roomi.Presentation.Auth.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _auth;

    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private bool isLoading = false;
    [ObservableProperty] private string? emailError;
    [ObservableProperty] private string? passwordError;
    [ObservableProperty] private string? generalError;
    [ObservableProperty] private bool isPasswordVisible = false;

    public LoginViewModel(IAuthService auth) => _auth = auth;

    [RelayCommand]
    private async Task LoginAsync()
    {
        if (!Validate()) return;

        IsLoading = true;
        GeneralError = null;
        try
        {
            var (success, error, user) = await _auth.LoginAsync(Email.Trim(), Password);
            if (!success)
            {
                GeneralError = error;
                return;
            }
            if (user!.IsAdmin)
            {
                // Triple-fuerza: ShowAdminArea ANTES y DESPUÉS de navegar, para
                // garantizar que la barra y las pantallas de admin se muestren.
                if (Shell.Current is global::Roomi.AppShell appShell)
                    appShell.ShowAdminArea();
                await Shell.Current.GoToAsync(AppRoutes.AdminDashboard);
                if (Shell.Current is global::Roomi.AppShell appShell2)
                    appShell2.ShowAdminArea();
            }
            else
            {
                if (Shell.Current is global::Roomi.AppShell appShell)
                    appShell.ShowPlayerArea();
                await Shell.Current.GoToAsync(AppRoutes.Home);
            }
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task GoToRegister() =>
        await Shell.Current.GoToAsync(AppRoutes.Register);

    [RelayCommand]
    private async Task GoToForgotPassword() =>
        await Shell.Current.GoToAsync(AppRoutes.ForgotPassword);

    [RelayCommand]
    private void TogglePasswordVisibility() =>
        IsPasswordVisible = !IsPasswordVisible;

    private bool Validate()
    {
        EmailError = ValidationHelper.GetEmailError(Email.Trim());
        PasswordError = ValidationHelper.GetPasswordError(Password);
        return EmailError == null && PasswordError == null;
    }

    partial void OnEmailChanged(string value) { if (EmailError != null) EmailError = null; }
    partial void OnPasswordChanged(string value) { if (PasswordError != null) PasswordError = null; }
}
