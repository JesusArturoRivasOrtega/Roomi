using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Roomi.Core.Constants;
using Roomi.Core.Services;

namespace Roomi.Presentation.Auth.ViewModels;

public partial class OnboardingViewModel : ObservableObject
{
    private readonly ILocalStorageService _storage;

    [ObservableProperty]
    private int currentIndex = 0;

    public List<OnboardingItem> Items { get; } = new()
    {
        new("🎮", "Juega minijuegos clásicos y modernos",
            "Gato, Timbiriche, Memorama, Flappy Bird, Tanques y más"),
        new("🌐", "Compite online o juega offline",
            "Crea salas, únete con código o juega sin internet"),
        new("🏆", "Crea campeonatos y reta a tus amigos",
            "Organiza torneos, compite por puntos y sube al ranking"),
        new("📊", "Guarda progreso, estadísticas y victorias",
            "Historial completo, logros desbloqueables y ranking global")
    };

    public int TotalItems => Items.Count;
    public bool IsLastPage => CurrentIndex == TotalItems - 1;
    public OnboardingItem CurrentItem => Items[CurrentIndex];

    public OnboardingViewModel(ILocalStorageService storage) => _storage = storage;

    [RelayCommand]
    private void Next()
    {
        if (!IsLastPage)
        {
            CurrentIndex++;
            OnPropertyChanged(nameof(IsLastPage));
            OnPropertyChanged(nameof(CurrentItem));
        }
    }

    [RelayCommand]
    private async Task Skip() => await FinishOnboarding();

    [RelayCommand]
    private async Task Start() => await FinishOnboarding();

    private async Task FinishOnboarding()
    {
        _storage.Set("saw_onboarding", true);
        if (Shell.Current is global::Roomi.AppShell appShell)
            appShell.ShowAuthArea();
        await Shell.Current.GoToAsync(AppRoutes.Welcome);
    }
}

public record OnboardingItem(string Icon, string Title, string Description);
