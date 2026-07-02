using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;

namespace Roomi.Presentation.Player.Settings.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly ILocalStorageService _storage;

    [ObservableProperty] private bool soundEnabled = true;
    [ObservableProperty] private bool vibrationEnabled = true;
    [ObservableProperty] private bool notificationsEnabled = true;
    [ObservableProperty] private string selectedLanguage = "Español";
    [ObservableProperty] private string appVersion = "1.0.0";

    public List<string> Languages { get; } = ["Español", "English"];

    public SettingsViewModel(IAuthService auth, ILocalStorageService storage)
    {
        _auth = auth;
        _storage = storage;
        LoadSettings();
    }

    private void LoadSettings()
    {
        SoundEnabled = _storage.Get<bool?>("settings_sound") ?? true;
        VibrationEnabled = _storage.Get<bool?>("settings_vibration") ?? true;
        NotificationsEnabled = _storage.Get<bool?>("settings_notifications") ?? true;
        SelectedLanguage = _storage.Get<string>("settings_language") ?? "Español";
    }

    partial void OnSoundEnabledChanged(bool value)
        => _storage.Set("settings_sound", value);

    partial void OnVibrationEnabledChanged(bool value)
        => _storage.Set("settings_vibration", value);

    partial void OnNotificationsEnabledChanged(bool value)
        => _storage.Set("settings_notifications", value);

    partial void OnSelectedLanguageChanged(string value)
        => _storage.Set("settings_language", value);

    [RelayCommand]
    private async Task LogoutAsync()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Cerrar sesión", "¿Deseas cerrar sesión?", "Sí", "No");
        if (!confirm) return;

        await _auth.LogoutAsync();
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAuthArea();
        await Shell.Current.GoToAsync(AppRoutes.Welcome);
    }

    [RelayCommand]
    private async Task DeleteAccountAsync()
    {
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar cuenta",
            "Esta acción es irreversible. ¿Deseas continuar?",
            "Eliminar", "Cancelar");
        if (!confirm) return;

        await Shell.Current.DisplayAlertAsync("Info",
            "Contacta a soporte para eliminar tu cuenta.", "OK");
    }
}
