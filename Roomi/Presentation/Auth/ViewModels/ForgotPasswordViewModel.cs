using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Helpers;
using Roomi.Core.Services;

namespace Roomi.Presentation.Auth.ViewModels;

public partial class ForgotPasswordViewModel : ObservableObject
{
    private readonly IAuthService _auth;

    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private bool isLoading = false;
    [ObservableProperty] private string? emailError;
    [ObservableProperty] private bool emailSent = false;
    [ObservableProperty] private string? generalError;

    public ForgotPasswordViewModel(IAuthService auth) => _auth = auth;

    [RelayCommand]
    private async Task SendResetEmailAsync()
    {
        EmailError = ValidationHelper.GetEmailError(Email.Trim());
        if (EmailError != null) return;

        IsLoading = true;
        GeneralError = null;
        try
        {
            var (success, error) = await _auth.ForgotPasswordAsync(Email.Trim());
            if (success) EmailSent = true;
            else GeneralError = error;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task GoBack() => await Shell.Current.GoToAsync("..");
}
