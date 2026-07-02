namespace Roomi.Presentation.Games.Memorama;

public partial class MemoramaPage : ContentPage
{
    private readonly MemoramaViewModel _vm;

    public MemoramaPage(MemoramaViewModel vm)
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
        _vm.ResumeTimer();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.OnDisappearing();
    }
}
