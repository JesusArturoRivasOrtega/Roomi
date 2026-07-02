namespace Roomi.Presentation.Games.Chess;

public partial class ChessPage : ContentPage
{
    private readonly ChessViewModel _viewModel;

    public ChessPage(ChessViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Dispose();
    }
}
