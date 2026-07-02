namespace Roomi.Presentation.Games.Sudoku;

public partial class SudokuPage : ContentPage
{
    private readonly SudokuViewModel _viewModel;

    public SudokuPage(SudokuViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await _viewModel.InitializeOnlineAsync();
        _viewModel.EnsureStarted();
        _viewModel.ResumeTimer();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.OnDisappearing();
    }
}
