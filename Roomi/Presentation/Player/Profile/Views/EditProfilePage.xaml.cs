using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Core.Services;
using Roomi.Data.Models;
using Roomi.Data.Services;

namespace Roomi.Presentation.Player.Profile.Views;

public partial class EditProfilePage : ContentPage
{
    private const int MaxProfilePhotoBytes = 650 * 1024;

    private readonly IAuthService _auth;
    private readonly FirestoreUserService _userService;
    private UserModel? _currentUser;
    private string _selectedAvatar = GameConstants.DefaultAvatarId;
    private string _profilePhotoBase64 = string.Empty;

    public EditProfilePage(IAuthService auth, FirestoreUserService userService)
    {
        InitializeComponent();
        _auth = auth;
        _userService = userService;
        AvatarPicker.ItemsSource = GameConstants.AvatarOptions.ToList();
        LoadCurrentUser();
    }

    private async void LoadCurrentUser()
    {
        _currentUser = await _auth.GetCurrentUserAsync();
        if (_currentUser == null) return;

        _selectedAvatar = string.IsNullOrWhiteSpace(_currentUser.Avatar)
            ? GameConstants.DefaultAvatarId
            : _currentUser.Avatar;
        _profilePhotoBase64 = _currentUser.ProfilePhotoBase64 ?? string.Empty;

        AvatarLabel.Text = _selectedAvatar;
        UsernameEntry.Text = _currentUser.Username;
        EmailEntry.Text = _currentUser.Email;
        AvatarPicker.SelectedItem = GameConstants.GetAvatarOption(_selectedAvatar);
        RefreshAvatarPreview();
    }

    private async void OnPickPhotoClicked(object sender, EventArgs e)
    {
        try
        {
            var result = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions
            {
                Title = "Selecciona una foto de perfil"
            });

            if (result == null) return;

            await using var input = await result.OpenReadAsync();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;

            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                if (output.Length + read > MaxProfilePhotoBytes)
                {
                    await DisplayAlertAsync(
                        "Foto muy grande",
                        "Elige una imagen menor a 650 KB para guardarla en Firestore como base64.",
                        "OK");
                    return;
                }

                output.Write(buffer, 0, read);
            }

            _profilePhotoBase64 = Convert.ToBase64String(output.ToArray());
            RefreshAvatarPreview();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Error", $"No se pudo cargar la foto: {ex.Message}", "OK");
        }
    }

    private void OnRemovePhotoClicked(object sender, EventArgs e)
    {
        _profilePhotoBase64 = string.Empty;
        RefreshAvatarPreview();
    }

    private void OnAvatarSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not AvatarOption avatar) return;
        _selectedAvatar = avatar.Id;
        AvatarLabel.Text = avatar.Name;
        if (string.IsNullOrWhiteSpace(_profilePhotoBase64))
            RefreshAvatarPreview();
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        if (_currentUser == null) return;

        var username = UsernameEntry.Text?.Trim() ?? string.Empty;
        var email = EmailEntry.Text?.Trim() ?? string.Empty;

        var usernameError = ValidationHelper.GetUsernameError(username);
        if (usernameError != null)
        {
            await DisplayAlertAsync("Nombre invalido", usernameError, "OK");
            return;
        }

        var emailError = ValidationHelper.GetEmailError(email);
        if (emailError != null)
        {
            await DisplayAlertAsync("Correo invalido", emailError, "OK");
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(PasswordEntry.Text))
            {
                var (ok, err) = await _auth.UpdatePasswordAsync(PasswordEntry.Text);
                if (!ok)
                {
                    await DisplayAlertAsync("Error", err ?? "No se pudo actualizar la contrasena", "OK");
                    return;
                }
            }

            if (!string.Equals(_currentUser.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                var (ok, err) = await _auth.UpdateEmailAsync(email);
                if (!ok)
                {
                    await DisplayAlertAsync("Error", err ?? "No se pudo actualizar el correo", "OK");
                    return;
                }
            }

            _currentUser.Username = username;
            _currentUser.Email = email;
            _currentUser.Avatar = _selectedAvatar;
            _currentUser.ProfilePhotoBase64 = _profilePhotoBase64;

            var saved = await _userService.UpdateUserAsync(_currentUser);
            if (!saved)
            {
                await DisplayAlertAsync("Error", "No se pudo guardar el perfil en la base de datos.", "OK");
                return;
            }

            _auth.InvalidateCachedUser();
            await DisplayAlertAsync("Listo", "Perfil actualizado correctamente.", "OK");
            await Shell.Current.GoToAsync("..");
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private async void OnCancelClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("..");

    private void RefreshAvatarPreview()
    {
        var hasPhoto = !string.IsNullOrWhiteSpace(_profilePhotoBase64);
        var avatarImage = GameConstants.GetAvatarImage(_selectedAvatar);
        ProfilePhotoImage.IsVisible = hasPhoto;
        AvatarAssetImage.IsVisible = !hasPhoto && avatarImage != null;
        AvatarLabel.IsVisible = !hasPhoto && avatarImage == null;
        AvatarLabel.Text = _selectedAvatar;

        if (!hasPhoto)
        {
            ProfilePhotoImage.Source = null;
            AvatarAssetImage.Source = avatarImage;
            return;
        }

        try
        {
            var bytes = Convert.FromBase64String(_profilePhotoBase64);
            ProfilePhotoImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
            AvatarAssetImage.Source = null;
        }
        catch
        {
            _profilePhotoBase64 = string.Empty;
            ProfilePhotoImage.Source = null;
            ProfilePhotoImage.IsVisible = false;
            AvatarAssetImage.Source = avatarImage;
            AvatarAssetImage.IsVisible = avatarImage != null;
            AvatarLabel.IsVisible = avatarImage == null;
        }
    }
}
