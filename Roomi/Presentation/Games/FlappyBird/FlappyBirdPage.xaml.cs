using Roomi.Presentation.Games.FlappyBird;

namespace Roomi.Presentation.Games.FlappyBird;

public partial class FlappyBirdPage : ContentPage
{
    private readonly FlappyBirdViewModel _vm;

    public FlappyBirdPage(FlappyBirdViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await _vm.InitializeOnlineAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.StopGame();
    }
}
