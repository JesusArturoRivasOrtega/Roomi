namespace Roomi.Presentation.Games.WordSearch;

public partial class WordSearchPage : ContentPage
{
    private const int BoardSize = 10;
    private readonly WordSearchViewModel _viewModel;
    private bool _isDragging;
    private bool _eventsAttached;

    public WordSearchPage(WordSearchViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        AttachEvents();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AttachEvents();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await _viewModel.InitializeOnlineAsync();
        _viewModel.EnsureStarted();
        _viewModel.ResumeTimer();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_isDragging)
            _viewModel.EndSelection();
        _isDragging = false;
        DetachEvents();
        _viewModel.OnDisappearing();
    }

    private void AttachEvents()
    {
        if (_eventsAttached) return;

        WordInputLayer.StartInteraction += OnWordStartInteraction;
        WordInputLayer.DragInteraction += OnWordDragInteraction;
        WordInputLayer.EndInteraction += OnWordEndInteraction;
        WordInputLayer.CancelInteraction += OnWordCancelInteraction;
        _eventsAttached = true;
    }

    private void DetachEvents()
    {
        if (!_eventsAttached) return;

        WordInputLayer.StartInteraction -= OnWordStartInteraction;
        WordInputLayer.DragInteraction -= OnWordDragInteraction;
        WordInputLayer.EndInteraction -= OnWordEndInteraction;
        WordInputLayer.CancelInteraction -= OnWordCancelInteraction;
        _eventsAttached = false;
    }

    private void OnWordStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0) return;

        int index = CellIndexFromPoint(e.Touches[0]);
        if (index < 0) return;

        _isDragging = true;
        _viewModel.BeginSelection(index);
    }

    private void OnWordDragInteraction(object? sender, TouchEventArgs e)
    {
        if (!_isDragging || e.Touches.Length == 0) return;

        int index = CellIndexFromPoint(e.Touches[0]);
        if (index >= 0)
            _viewModel.DragSelection(index);
    }

    private void OnWordEndInteraction(object? sender, TouchEventArgs e)
    {
        if (!_isDragging) return;

        _isDragging = false;
        _viewModel.EndSelection();
    }

    private void OnWordCancelInteraction(object? sender, EventArgs e)
    {
        if (!_isDragging) return;

        _isDragging = false;
        _viewModel.EndSelection();
    }

    private int CellIndexFromPoint(PointF point)
    {
        double width = WordInputLayer.Width > 0 ? WordInputLayer.Width : 340;
        double height = WordInputLayer.Height > 0 ? WordInputLayer.Height : 340;
        double cellWidth = width / BoardSize;
        double cellHeight = height / BoardSize;

        int col = (int)(point.X / cellWidth);
        int row = (int)(point.Y / cellHeight);
        if (row < 0 || row >= BoardSize || col < 0 || col >= BoardSize)
            return -1;

        return row * BoardSize + col;
    }
}
