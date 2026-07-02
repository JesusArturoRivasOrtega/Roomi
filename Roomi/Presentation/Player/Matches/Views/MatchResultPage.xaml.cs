using Roomi.Presentation.Player.Matches.ViewModels;

namespace Roomi.Presentation.Player.Matches.Views;

public partial class MatchResultPage : ContentPage
{
    public MatchResultPage(MatchResultViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
