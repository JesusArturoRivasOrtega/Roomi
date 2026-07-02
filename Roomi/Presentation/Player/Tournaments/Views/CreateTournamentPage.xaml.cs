using Roomi.Presentation.Player.Tournaments.ViewModels;

namespace Roomi.Presentation.Player.Tournaments.Views;

[QueryProperty(nameof(TournamentId), "tournamentId")]
public partial class CreateTournamentPage : ContentPage
{
    private readonly CreateTournamentViewModel _vm;

    public string? TournamentId { get; set; }

    public CreateTournamentPage(CreateTournamentViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (!string.IsNullOrEmpty(TournamentId) && !_vm.IsEditing)
                await _vm.LoadForEditAsync(TournamentId);
            else
                await _vm.EnsureGamesLoadedAsync();
        }
        catch { }
    }
}
