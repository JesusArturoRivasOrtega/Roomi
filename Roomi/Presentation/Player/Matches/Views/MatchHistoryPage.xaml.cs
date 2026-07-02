using Roomi.Presentation.Player.Matches.ViewModels;

namespace Roomi.Presentation.Player.Matches.Views;

public partial class MatchHistoryPage : ContentPage
{
    public MatchHistoryPage(MatchHistoryViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
