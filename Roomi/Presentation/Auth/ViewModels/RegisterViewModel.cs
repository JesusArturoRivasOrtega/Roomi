using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;

namespace Roomi.Presentation.Auth.ViewModels;

public partial class RegisterViewModel : ObservableObject
{
    private readonly IAuthService _auth;

    [ObservableProperty] private string username = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private string confirmPassword = string.Empty;
    [ObservableProperty] private string selectedAvatar = GameConstants.DefaultAvatarId;
    [ObservableProperty] private AvatarOption selectedAvatarOption = GameConstants.AvatarOptions[0];
    [ObservableProperty] private bool isLoading = false;
    [ObservableProperty] private string? usernameError;
    [ObservableProperty] private string? emailError;
    [ObservableProperty] private string? passwordError;
    [ObservableProperty] private string? confirmPasswordError;
    [ObservableProperty] private string? generalError;

    public List<AvatarOption> AvatarOptions { get; } = GameConstants.AvatarOptions.ToList();
    public List<string> Avatars { get; } = GameConstants.Avatars.ToList();

    public RegisterViewModel(IAuthService auth)
    {
        _auth = auth;
        SelectedAvatarOption = GameConstants.AvatarOptions[0];
        SelectedAvatar = SelectedAvatarOption.Id;
    }

    partial void OnSelectedAvatarOptionChanged(AvatarOption value)
    {
        if (value != null)
            SelectedAvatar = value.Id;
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        if (!Validate()) return;

        IsLoading = true;
        GeneralError = null;
        try
        {
            var (success, error, _) = await _auth.RegisterAsync(
                Email.Trim(), Password, Username.Trim(), SelectedAvatar);

            if (!success) { GeneralError = error; return; }

            if (Shell.Current is global::Roomi.AppShell appShell)
                appShell.ShowPlayerArea();
            await Shell.Current.GoToAsync(AppRoutes.Home);
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task GoToLogin() =>
        await Shell.Current.GoToAsync(AppRoutes.Login);

    [RelayCommand]
    private void SelectAvatar(AvatarOption avatar)
    {
        SelectedAvatarOption = avatar;
        SelectedAvatar = avatar.Id;
    }

    private bool Validate()
    {
        UsernameError = ValidationHelper.GetUsernameError(Username.Trim());
        EmailError = ValidationHelper.GetEmailError(Email.Trim());
        PasswordError = ValidationHelper.GetPasswordError(Password);
        ConfirmPasswordError = !ValidationHelper.PasswordsMatch(Password, ConfirmPassword)
            ? "Las contraseñas no coinciden" : null;
        return UsernameError == null && EmailError == null &&
               PasswordError == null && ConfirmPasswordError == null;
    }
}
