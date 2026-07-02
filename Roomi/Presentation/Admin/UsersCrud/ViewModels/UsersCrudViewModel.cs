using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Helpers;
using Roomi.Data.Models;
using Roomi.Data.Services;
using Roomi.Presentation.Shared;

namespace Roomi.Presentation.Admin.UsersCrud.ViewModels;

public partial class UsersCrudViewModel : ObservableObject
{
    private readonly FirestoreUserService _userService;
    private List<UserModel> _allUsers = new();
    private bool _hasLoaded;

    [ObservableProperty] private List<UserModel> users = new();
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private bool isLoading = true;
    [ObservableProperty] private UserModel? selectedUser;
    [ObservableProperty] private bool showDetail = false;
    [ObservableProperty] private string editUsername = string.Empty;
    [ObservableProperty] private string editEmail = string.Empty;
    [ObservableProperty] private string editAvatar = GameConstants.DefaultAvatarId;
    [ObservableProperty] private string editProfilePhotoBase64 = string.Empty;
    [ObservableProperty] private AvatarOption? selectedAvatarOption;
    [ObservableProperty] private string editRole = FirebaseConstants.RolePlayer;
    [ObservableProperty] private string editStatus = GameConstants.UserActive;
    [ObservableProperty] private LabeledOption? selectedRoleOption;
    [ObservableProperty] private LabeledOption? selectedStatusOption;
    [ObservableProperty] private int editLevel = 1;
    [ObservableProperty] private int editXp;
    [ObservableProperty] private int editTotalMatches;
    [ObservableProperty] private int editWins;
    [ObservableProperty] private int editLosses;
    [ObservableProperty] private int editDraws;
    [ObservableProperty] private int editTournamentsWon;

    public List<AvatarOption> AvatarOptions { get; } = GameConstants.AvatarOptions.ToList();
    public List<LabeledOption> RoleOptions { get; } =
    [
        new() { Label = "Jugador", Value = FirebaseConstants.RolePlayer },
        new() { Label = "Admin", Value = FirebaseConstants.RoleAdmin },
        new() { Label = "Invitado", Value = FirebaseConstants.RoleGuest }
    ];

    public List<LabeledOption> StatusOptions { get; } =
    [
        new() { Label = "Activo", Value = GameConstants.UserActive },
        new() { Label = "Bloqueado", Value = GameConstants.UserBlocked }
    ];
    public string EditRoleDisplay => DisplayTextHelper.UserRole(EditRole);
    public string EditStatusDisplay => DisplayTextHelper.UserStatus(EditStatus);

    // Para que la UI muestre la imagen del avatar elegido / el texto fallback
    // / la foto base64 con visibilidad reactiva.
    public bool HasProfilePhoto => !string.IsNullOrWhiteSpace(EditProfilePhotoBase64);
    public string? AvatarPreviewImage => GameConstants.GetAvatarImage(EditAvatar);
    public bool ShowAvatarImage => !HasProfilePhoto && AvatarPreviewImage != null;
    public bool ShowAvatarText => !HasProfilePhoto && AvatarPreviewImage == null;

    partial void OnEditProfilePhotoBase64Changed(string value)
    {
        OnPropertyChanged(nameof(HasProfilePhoto));
        OnPropertyChanged(nameof(ShowAvatarImage));
        OnPropertyChanged(nameof(ShowAvatarText));
    }

    partial void OnEditAvatarChanged(string value)
    {
        OnPropertyChanged(nameof(AvatarPreviewImage));
        OnPropertyChanged(nameof(ShowAvatarImage));
        OnPropertyChanged(nameof(ShowAvatarText));
    }

    partial void OnEditRoleChanged(string value) =>
        OnPropertyChanged(nameof(EditRoleDisplay));

    partial void OnEditStatusChanged(string value) =>
        OnPropertyChanged(nameof(EditStatusDisplay));

    partial void OnSelectedAvatarOptionChanged(AvatarOption? value)
    {
        if (value != null) EditAvatar = value.Id;
    }

    partial void OnSelectedRoleOptionChanged(LabeledOption? value)
    {
        if (value != null) EditRole = value.Value;
    }

    partial void OnSelectedStatusOptionChanged(LabeledOption? value)
    {
        if (value != null) EditStatus = value.Value;
    }

    public UsersCrudViewModel(FirestoreUserService userService)
    {
        _userService = userService;
    }

    public async Task LoadUsersAsync(bool forceRefresh = false)
    {
        if (IsLoading && _hasLoaded) return;
        if (_hasLoaded && !forceRefresh) return;

        IsLoading = true;
        try
        {
            _allUsers = await _userService.GetAllUsersAsync();
            ApplyFilter();
            _hasLoaded = true;
        }
        finally { IsLoading = false; }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
            Users = _allUsers.ToList();
        else
            Users = _allUsers.Where(u =>
                u.Username.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Contains(SearchText, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    [RelayCommand]
    private void SelectUser(UserModel user)
    {
        SelectedUser = user;
        LoadEditor(user);
        ShowDetail = true;
    }

    [RelayCommand]
    private Task Refresh() => LoadUsersAsync(true);

    [RelayCommand]
    private async Task SaveUserAsync()
    {
        if (SelectedUser == null) return;
        if (string.IsNullOrWhiteSpace(EditUsername) || string.IsNullOrWhiteSpace(EditEmail))
        {
            await Shell.Current.DisplayAlertAsync("Datos incompletos", "Nombre y email son obligatorios.", "OK");
            return;
        }

        SelectedUser.Username = EditUsername.Trim();
        SelectedUser.Email = EditEmail.Trim();
        SelectedUser.Avatar = string.IsNullOrWhiteSpace(EditAvatar)
            ? GameConstants.DefaultAvatarId
            : EditAvatar.Trim();
        SelectedUser.ProfilePhotoBase64 = EditProfilePhotoBase64 ?? string.Empty;
        SelectedUser.Role = string.IsNullOrWhiteSpace(EditRole)
            ? FirebaseConstants.RolePlayer
            : EditRole.Trim().ToLowerInvariant();
        SelectedUser.IsAdminFlag = SelectedUser.Role == FirebaseConstants.RoleAdmin;
        SelectedUser.Status = string.IsNullOrWhiteSpace(EditStatus)
            ? GameConstants.UserActive
            : EditStatus.Trim().ToLowerInvariant();
        SelectedUser.Level = Math.Max(1, EditLevel);
        SelectedUser.Xp = Math.Max(0, EditXp);
        SelectedUser.Wins = Math.Max(0, EditWins);
        SelectedUser.Losses = Math.Max(0, EditLosses);
        SelectedUser.Draws = Math.Max(0, EditDraws);
        SelectedUser.TotalMatches = Math.Max(EditTotalMatches, SelectedUser.Wins + SelectedUser.Losses + SelectedUser.Draws);
        SelectedUser.TournamentsWon = Math.Max(0, EditTournamentsWon);

        var ok = await _userService.UpdateUserAsync(SelectedUser);
        if (!ok)
        {
            await Shell.Current.DisplayAlertAsync("No se guardó", "No se pudieron aplicar los cambios.", "OK");
            return;
        }

        await LoadUsersAsync(true);
        var refreshed = _allUsers.FirstOrDefault(u => u.Uid == SelectedUser.Uid);
        if (refreshed != null)
        {
            SelectedUser = refreshed;
            LoadEditor(refreshed);
        }
        await Shell.Current.DisplayAlertAsync("Listo", "Usuario actualizado.", "OK");
    }

    [RelayCommand]
    private async Task SetStatus(string status)
    {
        if (SelectedUser == null) return;
        await _userService.SetUserStatusAsync(SelectedUser.Uid, status);
        SelectedUser.Status = status;
        EditStatus = status;
        SelectedStatusOption = FindOption(StatusOptions, status, GameConstants.UserActive);
        await LoadUsersAsync(true);
    }

    [RelayCommand]
    private async Task SetRole(string role)
    {
        if (SelectedUser == null) return;
        var uid = SelectedUser.Uid;
        await _userService.SetUserRoleAsync(uid, role);
        await LoadUsersAsync(true);
        // Refresca SelectedUser con los datos actualizados de Firestore
        SelectedUser = _allUsers.FirstOrDefault(u => u.Uid == uid) ?? SelectedUser;
        if (SelectedUser != null)
            LoadEditor(SelectedUser);
    }

    [RelayCommand]
    private async Task DeleteUser()
    {
        if (SelectedUser == null) return;
        bool confirm = await Shell.Current.DisplayAlertAsync(
            "Eliminar usuario", $"¿Eliminar a {SelectedUser.Username}?", "Eliminar", "Cancelar");
        if (!confirm) return;
        await _userService.DeleteUserAsync(SelectedUser.Uid);
        ShowDetail = false;
        await LoadUsersAsync(true);
    }

    [RelayCommand]
    private void CloseDetail() => ShowDetail = false;

    [RelayCommand]
    private async Task PickProfilePhotoAsync()
    {
        var result = await ImagePickerHelper.PickPhotoAsBase64Async(
            "Selecciona la foto de perfil");
        if (result.Cancelled) return;
        if (result.Error != null)
        {
            await Shell.Current.DisplayAlertAsync("Foto", result.Error, "OK");
            return;
        }
        EditProfilePhotoBase64 = result.Base64 ?? string.Empty;
    }

    [RelayCommand]
    private void RemoveProfilePhoto()
    {
        EditProfilePhotoBase64 = string.Empty;
    }

    private void LoadEditor(UserModel user)
    {
        EditUsername = user.Username;
        EditEmail = user.Email;
        EditAvatar = string.IsNullOrWhiteSpace(user.Avatar) ? GameConstants.DefaultAvatarId : user.Avatar;
        EditProfilePhotoBase64 = user.ProfilePhotoBase64 ?? string.Empty;
        SelectedAvatarOption = GameConstants.GetAvatarOption(EditAvatar);
        EditRole = string.IsNullOrWhiteSpace(user.Role) ? FirebaseConstants.RolePlayer : user.Role.Trim().ToLowerInvariant();
        EditStatus = string.IsNullOrWhiteSpace(user.Status) ? GameConstants.UserActive : user.Status.Trim().ToLowerInvariant();
        SelectedRoleOption = FindOption(RoleOptions, EditRole, FirebaseConstants.RolePlayer);
        SelectedStatusOption = FindOption(StatusOptions, EditStatus, GameConstants.UserActive);
        EditLevel = Math.Max(1, user.Level);
        EditXp = Math.Max(0, user.Xp);
        EditTotalMatches = Math.Max(0, user.TotalMatches);
        EditWins = Math.Max(0, user.Wins);
        EditLosses = Math.Max(0, user.Losses);
        EditDraws = Math.Max(0, user.Draws);
        EditTournamentsWon = Math.Max(0, user.TournamentsWon);
    }

    private static LabeledOption FindOption(List<LabeledOption> options, string? value, string fallback)
    {
        var match = options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
        return match ?? options.First(o => string.Equals(o.Value, fallback, StringComparison.OrdinalIgnoreCase));
    }
}
